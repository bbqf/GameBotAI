using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Games;
using GameBot.Domain.Installs;
using GameBot.Domain.Logging;
using GameBot.Service.Services.GameInstall;
using GameBot.UnitTests.ApkPure;
using GameBot.UnitTests.GameInstall;
using GameBot.UnitTests.Packages;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

#pragma warning disable CA2007, CA2000, CA1849, CA1861

namespace GameBot.IntegrationTests.GameInstall;

/// <summary>
/// Feature 230, US2: "Install without Google" through the API with the real job service, the real APKPure runner, and the
/// real certificate check. The device and the download service are fakes.
/// </summary>
public sealed class ApkPureInstallIntegrationTests : IDisposable {
  private const string Pkg = "com.global.ztmslg";
  private readonly FakeLocator _locator = new();
  private readonly FakeShellFactory _shells = new();
  private readonly FakeGames _games = new();
  private readonly FakeApkPureHandler _http = new();
  private readonly WebApplicationFactory<Program> _factory;
  private readonly HttpClient _client;
  private readonly string _root;
  private readonly string? _prevToken = Environment.GetEnvironmentVariable("GAMEBOT_AUTH_TOKEN");
  private readonly string? _prevAdb = Environment.GetEnvironmentVariable("GAMEBOT_USE_ADB");
  private readonly string? _prevPort = Environment.GetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT");

  public ApkPureInstallIntegrationTests() {
    _root = TestEnvironment.PrepareCleanDataDir();
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", "true");
    _games.Add(new GameArtifact { Id = "pns", Name = "Puzzles & Survival", PackageName = Pkg });
    _http.Answer = ApkPureTestAnswers.Answer(("APK", ApkPureTestAnswers.Address()));
    _http.File = TestPackageBuilder.Apk(new TestPackage());
    _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.ConfigureServices(services => {
      services.RemoveAll<GameInstallOptions>();
      services.AddSingleton(new GameInstallOptions { StorageRoot = _root, IsSupported = true });
      services.RemoveAll<IInstallEmulatorLocator>();
      services.AddSingleton<IInstallEmulatorLocator>(_locator);
      services.RemoveAll<IDeviceInstallShellFactory>();
      services.AddSingleton<IDeviceInstallShellFactory>(_shells);
      services.RemoveAll<IGameRepository>();
      services.AddSingleton<IGameRepository>(_games);
      services.AddSingleton<IInstallSourceRunner>(sp => new ApkPureInstaller(
        new FakeHttpClientFactory(_http), sp.GetRequiredService<PackageVerifyAndInstall>(), sp.GetRequiredService<ITrustedGameCertificateStore>()));
    }));
    _client = _factory.CreateClient();
    _client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");
  }

  public void Dispose() {
    _client.Dispose();
    _factory.Dispose();
    _http.Dispose();
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", _prevToken);
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", _prevAdb);
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", _prevPort);
  }

  private void Trust(string sha256) =>
    _factory.Services.GetRequiredService<ITrustedGameCertificateStore>().ReplaceForGamepack("pns", [new TrustedGameCertificate {
      PackageName = Pkg, Sha256 = sha256, GamepackName = "pns", GamepackVersion = "1.0", Origin = TrustedCertificateOrigins.Catalog
    }]);

  private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
    JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

  private async Task<string> StartAsync() {
    var response = await _client.PostAsJsonAsync("/api/installs", new { gameId = "pns", instanceIndexes = new[] { 0 }, sourceType = "apkPure" });
    response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    return (await JsonAsync(response)).GetProperty("jobs")[0].GetProperty("id").GetString()!;
  }

  private async Task<JsonElement> WaitForJobAsync(string id, Func<JsonElement, bool> done) {
    for (var i = 0; i < 400; i++) {
      var job = await JsonAsync(await _client.GetAsync(new Uri($"/api/installs/{id}", UriKind.Relative)));
      if (done(job)) return job;
      await Task.Delay(25);
    }
    throw new TimeoutException("The job did not reach the expected state.");
  }

  private static Func<JsonElement, bool> InState(string state) => j => j.GetProperty("state").GetString() == state;

  private string TempRoot => Path.Combine(_root, "installs", "tmp");

  [Fact]
  public async Task TheCorrectFingerprintInstallsWithNoWarning() {
    Trust(TestPackageBuilder.DefaultSha256);

    var id = await StartAsync();
    var job = await WaitForJobAsync(id, InState("installed"));

    job.GetProperty("certificateCheck").GetProperty("result").GetString().Should().Be("agrees");
    (job.TryGetProperty("riskAcceptance", out var risk) && risk.ValueKind != JsonValueKind.Null).Should().BeFalse();
    _shells["emulator-5554"].Installs.Should().ContainSingle();
  }

  [Fact]
  public async Task ADifferentFingerprintWaitsAndAcceptRiskInstallsWithALogEntry() {
    var other = TestPackageBuilder.Sha256Of(TestPackageBuilder.OtherCertificate);
    Trust(other);

    var id = await StartAsync();
    var waiting = await WaitForJobAsync(id, InState("awaitingRiskDecision"));
    waiting.GetProperty("certificateCheck").GetProperty("result").GetString().Should().Be("differentFingerprint");
    _shells["emulator-5554"].Installs.Should().BeEmpty();

    var refused = await _client.PostAsJsonAsync($"/api/installs/{id}/accept-risk", new { acceptRisk = false });
    refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    var accepted = await _client.PostAsJsonAsync($"/api/installs/{id}/accept-risk", new { acceptRisk = true });
    accepted.StatusCode.Should().Be(HttpStatusCode.Accepted);

    var job = await WaitForJobAsync(id, InState("installed"));
    job.GetProperty("riskAcceptance").GetProperty("fileSha256").GetString().Should().Be(TestPackageBuilder.DefaultSha256);
    var entry = await WaitForLogAsync("install-" + id);
    entry.Message.Should().Contain(TestPackageBuilder.DefaultSha256).And.Contain(other);
  }

  [Fact]
  public async Task CancelInTheWarningGivesCancelledAndNoTemporaryFiles() {
    Trust(TestPackageBuilder.Sha256Of(TestPackageBuilder.OtherCertificate));

    var id = await StartAsync();
    await WaitForJobAsync(id, InState("awaitingRiskDecision"));
    Directory.EnumerateFileSystemEntries(TempRoot).Should().NotBeEmpty();
    (await _client.PostAsync(new Uri($"/api/installs/{id}/cancel", UriKind.Relative), null)).StatusCode.Should().Be(HttpStatusCode.Accepted);

    await WaitForJobAsync(id, InState("cancelled"));
    for (var i = 0; i < 100 && Directory.EnumerateFileSystemEntries(TempRoot).Any(); i++) await Task.Delay(25);
    Directory.EnumerateFileSystemEntries(TempRoot).Should().BeEmpty();
    _shells["emulator-5554"].Installs.Should().BeEmpty();
  }

  [Fact]
  public async Task TheTrustedCertificatesListIsReadOnly() {
    Trust(TestPackageBuilder.DefaultSha256);

    var body = await JsonAsync(await _client.GetAsync(new Uri("/api/installs/trusted-certificates?packageName=" + Pkg, UriKind.Relative)));

    body.GetProperty("items")[0].GetProperty("sha256").GetString().Should().Be(TestPackageBuilder.DefaultSha256);
    (await _client.PostAsJsonAsync("/api/installs/trusted-certificates", new { })).StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
  }

  private async Task<StandardLogEntry> WaitForLogAsync(string id) {
    var log = _factory.Services.GetRequiredService<IStandardLogRepository>();
    for (var i = 0; i < 200; i++) {
      if (await log.GetAsync(id) is { } entry && entry.EndedAtUtc is not null && entry.Message?.Contains("risk accepted", StringComparison.Ordinal) == true) return entry;
      await Task.Delay(25);
    }
    throw new TimeoutException("No log entry.");
  }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Games;
using GameBot.Domain.Installs;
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
/// Feature 230, US3 (Advanced): the package folder and the saved sources through the API, with the real runners and the
/// real certificate check. The device and the site are fakes.
/// </summary>
public sealed class AdvancedInstallIntegrationTests : IDisposable {
  private const string Pkg = "com.global.ztmslg";
  private readonly FakeLocator _locator = new();
  private readonly FakeShellFactory _shells = new();
  private readonly FakeGames _games = new();
  private readonly FakeSiteHandler _site = new();
  private readonly WebApplicationFactory<Program> _factory;
  private readonly HttpClient _client;
  private readonly string _root;
  private readonly string? _prevToken = Environment.GetEnvironmentVariable("GAMEBOT_AUTH_TOKEN");
  private readonly string? _prevAdb = Environment.GetEnvironmentVariable("GAMEBOT_USE_ADB");
  private readonly string? _prevPort = Environment.GetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT");

  public AdvancedInstallIntegrationTests() {
    _root = TestEnvironment.PrepareCleanDataDir();
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", "true");
    _games.Add(new GameArtifact { Id = "pns", Name = "Puzzles & Survival", PackageName = Pkg });
    _site.File = TestPackageBuilder.Apk(new TestPackage());
    _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.ConfigureServices(services => {
      services.RemoveAll<GameInstallOptions>();
      services.AddSingleton(new GameInstallOptions { StorageRoot = _root, IsSupported = true });
      services.RemoveAll<IInstallEmulatorLocator>();
      services.AddSingleton<IInstallEmulatorLocator>(_locator);
      services.RemoveAll<IDeviceInstallShellFactory>();
      services.AddSingleton<IDeviceInstallShellFactory>(_shells);
      services.RemoveAll<IGameRepository>();
      services.AddSingleton<IGameRepository>(_games);
      services.RemoveAll<PackageFolderService>();
      services.AddSingleton(new PackageFolderService(_root, null));
      services.AddSingleton<IInstallSourceRunner>(sp => new SavedSourceInstaller(
        new FakeHttpClientFactory(_site), sp.GetRequiredService<IInstallSourceRepository>(), sp.GetRequiredService<PackageVerifyAndInstall>()));
    }));
    _client = _factory.CreateClient();
    _client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");
  }

  public void Dispose() {
    _client.Dispose();
    _factory.Dispose();
    _site.Dispose();
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", _prevToken);
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", _prevAdb);
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", _prevPort);
  }

  private void Trust() =>
    _factory.Services.GetRequiredService<ITrustedGameCertificateStore>().ReplaceForGamepack("pns", [new TrustedGameCertificate {
      PackageName = Pkg, Sha256 = TestPackageBuilder.DefaultSha256, GamepackName = "pns", Origin = TrustedCertificateOrigins.Catalog
    }]);

  private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
    JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

  private async Task<JsonElement> WaitForJobAsync(string id, string state) {
    for (var i = 0; i < 400; i++) {
      var job = await JsonAsync(await _client.GetAsync(new Uri($"/api/installs/{id}", UriKind.Relative)));
      if (job.GetProperty("state").GetString() == state) return job;
      await Task.Delay(25);
    }
    throw new TimeoutException("The job did not reach " + state + ".");
  }

  [Fact]
  public async Task AFileOfThePackageFolderIsListedAndInstalled() {
    Trust();
    var folder = _factory.Services.GetRequiredService<PackageFolderService>().Folder;
    Directory.CreateDirectory(folder);
    File.WriteAllBytes(Path.Combine(folder, "pns.apk"), TestPackageBuilder.Apk(new TestPackage()));

    var list = await JsonAsync(await _client.GetAsync(new Uri("/api/installs/package-files", UriKind.Relative)));
    list.GetProperty("folder").GetString().Should().Be(folder);
    var file = list.GetProperty("files")[0];
    file.GetProperty("fileName").GetString().Should().Be("pns.apk");
    file.GetProperty("packageName").GetString().Should().Be(Pkg);

    var start = await _client.PostAsJsonAsync("/api/installs", new { gameId = "pns", instanceIndexes = new[] { 0 }, sourceType = "local", fileNames = new[] { "pns.apk" } });
    start.StatusCode.Should().Be(HttpStatusCode.Accepted);
    var id = (await JsonAsync(start)).GetProperty("jobs")[0].GetProperty("id").GetString()!;

    var job = await WaitForJobAsync(id, "installed");
    job.GetProperty("certificateCheck").GetProperty("sourceLabel").GetString().Should().Be("Package folder: pns.apk");
    _shells["emulator-5554"].Installs.Should().ContainSingle();
  }

  [Fact]
  public async Task ANameOutsideTheFolderIsRefused() {
    var start = await _client.PostAsJsonAsync("/api/installs", new { gameId = "pns", instanceIndexes = new[] { 0 }, sourceType = "local", fileNames = new[] { @"..\secret.apk" } });

    start.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    (await JsonAsync(start)).GetProperty("title").GetString().Should().Be("file_outside_folder");
  }

  [Fact]
  public async Task ASavedSourceGoesFromCreationToInstalled() {
    var created = await _client.PostAsJsonAsync("/api/installs/sources", new {
      name = "Mirror", downloadUrl = "https://files.example.org/pns.apk", packageName = Pkg, certificateSha256 = TestPackageBuilder.DefaultSha256
    });
    created.StatusCode.Should().Be(HttpStatusCode.Created);
    var sourceId = (await JsonAsync(created)).GetProperty("id").GetString()!;

    var start = await _client.PostAsJsonAsync("/api/installs", new { gameId = "pns", instanceIndexes = new[] { 0 }, sourceType = "savedSource", savedSourceId = sourceId });
    start.StatusCode.Should().Be(HttpStatusCode.Accepted);
    var id = (await JsonAsync(start)).GetProperty("jobs")[0].GetProperty("id").GetString()!;

    var job = await WaitForJobAsync(id, "installed");
    job.GetProperty("certificateCheck").GetProperty("result").GetString().Should().Be("agrees");
    _site.Requests.Should().Equal(new Uri("https://files.example.org/pns.apk"));
  }
}

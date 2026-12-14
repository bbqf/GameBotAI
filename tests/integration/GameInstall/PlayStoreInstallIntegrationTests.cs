using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Games;
using GameBot.Service.Services.GameInstall;
using GameBot.UnitTests.GameInstall;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

#pragma warning disable CA2007, CA2000, CA1849, CA1861

namespace GameBot.IntegrationTests.GameInstall;

/// <summary>
/// Feature 230, US1: the Google Play install through the API with the real job service and the real Play Store runner,
/// and a fake device. The polls are short so that the tests run fast.
/// </summary>
public sealed class PlayStoreInstallIntegrationTests : IDisposable {
  private readonly FakeLocator _locator = new();
  private readonly FakeShellFactory _shells = new();
  private readonly FakeGames _games = new();
  private readonly WebApplicationFactory<Program> _factory;
  private readonly HttpClient _client;
  private readonly string? _prevToken = Environment.GetEnvironmentVariable("GAMEBOT_AUTH_TOKEN");
  private readonly string? _prevAdb = Environment.GetEnvironmentVariable("GAMEBOT_USE_ADB");
  private readonly string? _prevPort = Environment.GetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT");

  public PlayStoreInstallIntegrationTests() {
    var root = TestEnvironment.PrepareCleanDataDir();
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", "true");
    _games.Add(new GameArtifact { Id = "game-1", Name = "Puzzles", PackageName = "com.example.game" });
    var runner = new PlayStoreInstaller {
      SignInPoll = TimeSpan.FromMilliseconds(20),
      ScreenPoll = TimeSpan.FromMilliseconds(20),
      SignInLimit = TimeSpan.FromSeconds(20),
      UnknownLimit = TimeSpan.FromSeconds(5)
    };
    _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.ConfigureServices(services => {
      services.RemoveAll<GameInstallOptions>();
      services.AddSingleton(new GameInstallOptions { StorageRoot = root, IsSupported = true });
      services.RemoveAll<IInstallEmulatorLocator>();
      services.AddSingleton<IInstallEmulatorLocator>(_locator);
      services.RemoveAll<IDeviceInstallShellFactory>();
      services.AddSingleton<IDeviceInstallShellFactory>(_shells);
      services.RemoveAll<IGameRepository>();
      services.AddSingleton<IGameRepository>(_games);
      services.AddSingleton<IInstallSourceRunner>(runner);
    }));
    _client = _factory.CreateClient();
    _client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");
  }

  public void Dispose() {
    _client.Dispose();
    _factory.Dispose();
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", _prevToken);
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", _prevAdb);
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", _prevPort);
  }

  private static string Dump(string name) {
    var dir = AppContext.BaseDirectory;
    while (!string.IsNullOrEmpty(dir) && !Directory.Exists(Path.Combine(dir, "TestAssets"))) dir = Path.GetDirectoryName(dir);
    return File.ReadAllText(Path.Combine(dir!, "TestAssets", "playstore", name));
  }

  private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
    JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

  private async Task<JsonElement> StartAsync(params int[] indexes) {
    var response = await _client.PostAsJsonAsync("/api/installs", new { gameId = "game-1", instanceIndexes = indexes, sourceType = "googlePlay" });
    response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    return await JsonAsync(response);
  }

  private async Task<JsonElement> JobAsync(string id) =>
    await JsonAsync(await _client.GetAsync(new Uri($"/api/installs/{id}", UriKind.Relative)));

  private async Task<JsonElement> WaitForJobAsync(string id, Func<JsonElement, bool> done) {
    for (var i = 0; i < 400; i++) {
      var job = await JobAsync(id);
      if (done(job)) return job;
      await Task.Delay(25);
    }
    throw new TimeoutException("The job did not reach the expected state.");
  }

  private static bool Ended(JsonElement job) =>
    job.GetProperty("state").GetString() is "installed" or "alreadyCurrent" or "failed" or "cancelled" or "timedOut" or "interrupted";

  private static void InstallOnTap(FakeShell shell) => shell.AfterTap = s => s.Package = new InstalledPackageInfo("7.0.159", 70159, null);

  [Fact]
  public async Task TheFullFlowWaitsForTheSignInAndEndsInstalled() {
    var shell = _shells["emulator-5554"];
    shell.Account = false;
    shell.ScreenDump = Dump("install-page.xml");
    InstallOnTap(shell);

    var body = await StartAsync(0);
    var id = body.GetProperty("jobs")[0].GetProperty("id").GetString()!;

    var waiting = await WaitForJobAsync(id, j => j.GetProperty("state").GetString() == "waitingForSignIn");
    waiting.GetProperty("signInDeadlineUtc").ValueKind.Should().Be(JsonValueKind.String);
    var screen = await _client.GetAsync(new Uri($"/api/installs/{id}/screen", UriKind.Relative));
    screen.StatusCode.Should().Be(HttpStatusCode.OK);
    screen.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
    screen.Headers.CacheControl!.NoStore.Should().BeTrue();
    shell.Taps.Should().BeEmpty();

    shell.Account = true;
    var end = await WaitForJobAsync(id, Ended);

    end.GetProperty("state").GetString().Should().Be("installed");
    end.GetProperty("installedVersionName").GetString().Should().Be("7.0.159");
    shell.Taps.Should().ContainSingle();

    var after = await _client.GetAsync(new Uri($"/api/installs/{id}/screen", UriKind.Relative));
    after.StatusCode.Should().Be(HttpStatusCode.Conflict);
    JsonDocument.Parse(await after.Content.ReadAsStringAsync()).RootElement.GetProperty("title").GetString().Should().Be("install_not_active");

    var status = await JsonAsync(await _client.GetAsync(new Uri("/api/installs/status?gameId=game-1&instanceIndex=0", UriKind.Relative)));
    status.GetProperty("installSource").GetString().Should().Be("googlePlay");
  }

  [Fact]
  public async Task AnInstalledGameWithOpenGivesAlreadyCurrent() {
    var shell = _shells["emulator-5554"];
    shell.Package = new InstalledPackageInfo("7.0.159", 70159, null);
    shell.ScreenDump = Dump("open-page.xml");

    var body = await StartAsync(0);
    var end = await WaitForJobAsync(body.GetProperty("jobs")[0].GetProperty("id").GetString()!, Ended);

    end.GetProperty("state").GetString().Should().Be("alreadyCurrent");
    shell.Taps.Should().BeEmpty();
  }

  [Fact]
  public async Task ARunOnTwoInstancesAsksForTheSignInOneAfterAnother() {
    var first = _shells["emulator-5554"];
    var second = _shells["emulator-5556"];
    foreach (var shell in new[] { first, second }) {
      shell.Account = false;
      shell.ScreenDump = Dump("install-page.xml");
      InstallOnTap(shell);
    }

    var body = await StartAsync(0, 1);
    var ids = body.GetProperty("jobs").EnumerateArray().Select(j => j.GetProperty("id").GetString()!).ToList();

    await WaitForJobAsync(ids[0], j => j.GetProperty("state").GetString() == "waitingForSignIn");
    (await JobAsync(ids[1])).GetProperty("state").GetString().Should().Be("queued");
    first.Account = true;

    await WaitForJobAsync(ids[1], j => j.GetProperty("state").GetString() == "waitingForSignIn");
    (await JobAsync(ids[0])).GetProperty("state").GetString().Should().Be("installed");
    second.Account = true;

    var end = await WaitForJobAsync(ids[1], Ended);
    end.GetProperty("state").GetString().Should().Be("installed");
    var run = await JsonAsync(await _client.GetAsync(new Uri($"/api/installs/runs/{body.GetProperty("run").GetProperty("id").GetString()}", UriKind.Relative)));
    for (var i = 0; i < 100 && run.GetProperty("run").GetProperty("state").GetString() == "running"; i++) {
      await Task.Delay(25);
      run = await JsonAsync(await _client.GetAsync(new Uri($"/api/installs/runs/{body.GetProperty("run").GetProperty("id").GetString()}", UriKind.Relative)));
    }
    run.GetProperty("run").GetProperty("summary").GetProperty("installed").GetInt32().Should().Be(2);
  }
}

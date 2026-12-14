using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GameBot.ContractTests.Gamepacks;
using GameBot.Domain.Games;
using GameBot.Domain.Installs;
using GameBot.Service.Services.GameInstall;
using GameBot.UnitTests.GameInstall;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

#pragma warning disable CA2007, CA2000, CA1849, CA1861

namespace GameBot.ContractTests;

/// <summary>Feature 230, contracts/game-install-api.md: the base endpoints of the game install.</summary>
public sealed class GameInstallContractTests : IDisposable {
  private readonly FakeLocator _locator = new();
  private readonly FakeShellFactory _shells = new();
  private readonly FakeGames _games = new();
  private readonly FakeRunner _runner = new();
  private readonly FakeRunner _apkRunner = new(InstallSourceTypes.ApkPure);
  private readonly GamepackContractHost _host;
  private TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

  public GameInstallContractTests() {
    _games.Add(new GameArtifact { Id = "game-1", Name = "Puzzles", PackageName = "com.example.game" });
    _games.Add(new GameArtifact { Id = "game-nopkg", Name = "No package" });
    _host = NewHost(supported: true);
  }

  private GamepackContractHost NewHost(bool supported) => new(configure: (services, root) => {
    services.RemoveAll<GameInstallOptions>();
    services.AddSingleton(new GameInstallOptions { StorageRoot = root, IsSupported = supported });
    services.RemoveAll<IInstallEmulatorLocator>();
    services.AddSingleton<IInstallEmulatorLocator>(_locator);
    services.RemoveAll<IDeviceInstallShellFactory>();
    services.AddSingleton<IDeviceInstallShellFactory>(_shells);
    services.RemoveAll<IGameRepository>();
    services.AddSingleton<IGameRepository>(_games);
    services.AddSingleton<IInstallSourceRunner>(_runner);
    services.AddSingleton<IInstallSourceRunner>(_apkRunner);
  });

  public void Dispose() {
    _gate.TrySetResult();
    _host.Dispose();
  }

  private HttpClient Client => _host.Client;

  private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
    JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

  private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string title) {
    response.StatusCode.Should().Be(status);
    response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    var body = await JsonAsync(response);
    body.GetProperty("title").GetString().Should().Be(title);
    body.GetProperty("detail").GetString().Should().NotBeNullOrWhiteSpace();
    body.GetProperty("fixSteps").ValueKind.Should().Be(JsonValueKind.Array);
    body.GetProperty("actions").ValueKind.Should().Be(JsonValueKind.Array);
  }

  private Task<HttpResponseMessage> StartAsync(object body) => Client.PostAsJsonAsync("/api/installs", body);

  private async Task<JsonElement> StartRunAsync(params int[] indexes) {
    var response = await StartAsync(new { gameId = "game-1", instanceIndexes = indexes, sourceType = "googlePlay" });
    response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    return await JsonAsync(response);
  }

  private async Task WaitForRunEndAsync(string runId) {
    for (var i = 0; i < 200; i++) {
      var run = await JsonAsync(await Client.GetAsync(new Uri($"/api/installs/runs/{runId}", UriKind.Relative)));
      if (run.GetProperty("run").GetProperty("state").GetString() != "running") return;
      await Task.Delay(25);
    }
    throw new TimeoutException("The run did not end.");
  }

  [Fact]
  public async Task PostGivesAcceptedWithTheRunTheJobsAndTheLocation() {
    _runner.Behavior = async (ctx, ct) => {
      await _gate.Task.WaitAsync(ct);
      ctx.Succeed(InstallStates.Installed, "1", 1);
    };

    var response = await StartAsync(new { gameId = "game-1", instanceIndexes = new[] { 0, 1 }, sourceType = "googlePlay" });

    response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    var body = await JsonAsync(response);
    var runId = body.GetProperty("run").GetProperty("id").GetString()!;
    response.Headers.Location!.ToString().Should().Be($"/api/installs/runs/{runId}");
    var jobs = body.GetProperty("jobs").EnumerateArray().ToList();
    jobs.Should().HaveCount(2);
    jobs.Should().OnlyContain(j => j.GetProperty("state").GetString() == "queued");
    jobs[0].GetProperty("deviceSerial").GetString().Should().Be("emulator-5554");
    jobs[0].GetProperty("sourceType").GetString().Should().Be("googlePlay");
    body.GetProperty("run").GetProperty("jobIds").GetArrayLength().Should().Be(2);

    var second = await StartAsync(new { gameId = "game-1", instanceIndexes = new[] { 1 }, sourceType = "googlePlay" });
    await AssertProblemAsync(second, HttpStatusCode.Conflict, "install_in_progress");
    (await JsonAsync(second)).GetProperty("runId").GetString().Should().Be(runId);

    _gate.SetResult();
    await WaitForRunEndAsync(runId);
  }

  [Fact]
  public async Task BadRequestsGiveTheErrorsOfTheContract() {
    await AssertProblemAsync(await StartAsync(new { gameId = "game-1", sourceType = "googlePlay" }), HttpStatusCode.BadRequest, "validation_error");
    await AssertProblemAsync(await StartAsync(new { gameId = "game-1", instanceIndexes = new[] { 0 }, deviceSerials = new[] { "emulator-5554" }, sourceType = "googlePlay" }), HttpStatusCode.BadRequest, "validation_error");
    await AssertProblemAsync(await StartAsync(new { gameId = "nope", instanceIndexes = new[] { 0 }, sourceType = "googlePlay" }), HttpStatusCode.NotFound, "game_not_found");
    await AssertProblemAsync(await StartAsync(new { gameId = "game-nopkg", instanceIndexes = new[] { 0 }, sourceType = "googlePlay" }), HttpStatusCode.Conflict, "game_package_missing");
    await AssertProblemAsync(await StartAsync(new { gameId = "game-1", instanceIndexes = new[] { 9 }, sourceType = "googlePlay" }), HttpStatusCode.NotFound, "emulator_instance_not_found");
    _shells["emulator-5600"].State = "offline";
    await AssertProblemAsync(await StartAsync(new { gameId = "game-1", deviceSerials = new[] { "emulator-5600" }, sourceType = "googlePlay" }), HttpStatusCode.Conflict, "emulator_not_available");
  }

  [Fact]
  public async Task RunEndpointsGiveTheRunCancelItAndRefuseAnEndedRun() {
    var started = new TaskCompletionSource();
    _runner.Behavior = async (_, ct) => {
      started.TrySetResult();
      await Task.Delay(Timeout.Infinite, ct);
    };
    var runId = (await StartRunAsync(0, 1)).GetProperty("run").GetProperty("id").GetString()!;
    await started.Task;

    var get = await Client.GetAsync(new Uri($"/api/installs/runs/{runId}", UriKind.Relative));
    get.StatusCode.Should().Be(HttpStatusCode.OK);
    (await JsonAsync(get)).GetProperty("jobs").GetArrayLength().Should().Be(2);

    var cancel = await Client.PostAsync(new Uri($"/api/installs/runs/{runId}/cancel", UriKind.Relative), null);
    cancel.StatusCode.Should().Be(HttpStatusCode.Accepted);
    await WaitForRunEndAsync(runId);

    await AssertProblemAsync(await Client.PostAsync(new Uri($"/api/installs/runs/{runId}/cancel", UriKind.Relative), null), HttpStatusCode.Conflict, "install_run_not_active");
    await AssertProblemAsync(await Client.GetAsync(new Uri("/api/installs/runs/none", UriKind.Relative)), HttpStatusCode.NotFound, "install_run_not_found");
    await AssertProblemAsync(await Client.PostAsync(new Uri("/api/installs/runs/none/cancel", UriKind.Relative), null), HttpStatusCode.NotFound, "install_run_not_found");
  }

  [Fact]
  public async Task JobEndpointsListGetAndCancel() {
    var body = await StartRunAsync(0);
    var runId = body.GetProperty("run").GetProperty("id").GetString()!;
    var jobId = body.GetProperty("jobs")[0].GetProperty("id").GetString()!;
    await WaitForRunEndAsync(runId);

    var list = await Client.GetAsync(new Uri($"/api/installs?limit=5&runId={runId}", UriKind.Relative));
    list.StatusCode.Should().Be(HttpStatusCode.OK);
    (await JsonAsync(list)).GetProperty("items")[0].GetProperty("id").GetString().Should().Be(jobId);

    var get = await Client.GetAsync(new Uri($"/api/installs/{jobId}", UriKind.Relative));
    get.StatusCode.Should().Be(HttpStatusCode.OK);
    var job = await JsonAsync(get);
    job.GetProperty("state").GetString().Should().Be("installed");
    job.GetProperty("installedVersionName").GetString().Should().Be("7.0.159");

    await AssertProblemAsync(await Client.PostAsync(new Uri($"/api/installs/{jobId}/cancel", UriKind.Relative), null), HttpStatusCode.Conflict, "install_not_active");
    await AssertProblemAsync(await Client.GetAsync(new Uri("/api/installs/none", UriKind.Relative)), HttpStatusCode.NotFound, "install_not_found");
    await AssertProblemAsync(await Client.PostAsync(new Uri("/api/installs/none/cancel", UriKind.Relative), null), HttpStatusCode.NotFound, "install_not_found");
    await AssertProblemAsync(await Client.GetAsync(new Uri("/api/installs?limit=0", UriKind.Relative)), HttpStatusCode.BadRequest, "validation_error");
  }

  [Fact]
  public async Task EmulatorsGivesTheListOfTheContract() {
    _locator.Items[1] = _locator.Items[1] with { State = EmulatorInstanceStates.Stopped };

    var response = await Client.GetAsync(new Uri("/api/installs/emulators", UriKind.Relative));

    response.StatusCode.Should().Be(HttpStatusCode.OK);
    var body = await JsonAsync(response);
    body.GetProperty("ldPlayerFound").GetBoolean().Should().BeTrue();
    var second = body.GetProperty("items")[1];
    second.GetProperty("index").GetInt32().Should().Be(1);
    second.GetProperty("name").GetString().Should().Be("Exo");
    second.GetProperty("state").GetString().Should().Be("stopped");
    second.GetProperty("deviceSerial").GetString().Should().Be("emulator-5556");
    second.GetProperty("busyBy").ValueKind.Should().Be(JsonValueKind.Null);
  }

  [Fact]
  public async Task StatusGivesTheFieldsOfTheContract() {
    _shells["emulator-5554"].Package = new InstalledPackageInfo("7.0.159", 70159, null);

    var response = await Client.GetAsync(new Uri("/api/installs/status?gameId=game-1&instanceIndex=0", UriKind.Relative));

    response.StatusCode.Should().Be(HttpStatusCode.OK);
    var body = await JsonAsync(response);
    body.GetProperty("deviceState").GetString().Should().Be("device");
    body.GetProperty("installed").GetBoolean().Should().BeTrue();
    body.GetProperty("installedVersionCode").GetInt64().Should().Be(70159);
    body.GetProperty("installSource").GetString().Should().Be("unknown");
    body.GetProperty("hasPlayStore").GetBoolean().Should().BeTrue();
    body.GetProperty("hasGoogleAccount").GetBoolean().Should().BeTrue();
    body.GetProperty("hasTrustedCertificate").GetBoolean().Should().BeFalse();
    body.GetProperty("activeRunId").ValueKind.Should().Be(JsonValueKind.Null);

    await AssertProblemAsync(await Client.GetAsync(new Uri("/api/installs/status?gameId=nope&instanceIndex=0", UriKind.Relative)), HttpStatusCode.NotFound, "game_not_found");
  }

  [Fact]
  public async Task GooglePlayTakesTheTimeLimitAndRefusesAValueOutOfRange() {
    var response = await StartAsync(new { gameId = "game-1", instanceIndexes = new[] { 0 }, sourceType = "googlePlay", timeoutMinutes = 45 });
    response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    var body = await JsonAsync(response);
    body.GetProperty("jobs")[0].GetProperty("timeoutMinutes").GetInt32().Should().Be(45);
    await WaitForRunEndAsync(body.GetProperty("run").GetProperty("id").GetString()!);

    await AssertProblemAsync(await StartAsync(new { gameId = "game-1", instanceIndexes = new[] { 0 }, sourceType = "googlePlay", timeoutMinutes = 0 }), HttpStatusCode.BadRequest, "validation_error");
    await AssertProblemAsync(await StartAsync(new { gameId = "game-1", instanceIndexes = new[] { 0 }, sourceType = "googlePlay", timeoutMinutes = 181 }), HttpStatusCode.BadRequest, "validation_error");
  }

  [Fact]
  public async Task ScreenGivesAPngWhileTheJobIsActiveAnd409AfterTheEnd() {
    var started = new TaskCompletionSource();
    _runner.Behavior = async (ctx, ct) => {
      started.TrySetResult();
      await _gate.Task.WaitAsync(ct);
      ctx.Succeed(InstallStates.Installed, "1", 1);
    };
    var body = await StartRunAsync(0);
    var runId = body.GetProperty("run").GetProperty("id").GetString()!;
    var jobId = body.GetProperty("jobs")[0].GetProperty("id").GetString()!;
    await started.Task;

    var screen = await Client.GetAsync(new Uri($"/api/installs/{jobId}/screen", UriKind.Relative));
    screen.StatusCode.Should().Be(HttpStatusCode.OK);
    screen.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
    screen.Headers.CacheControl!.NoStore.Should().BeTrue();

    _shells["emulator-5554"].Screen = null;
    await AssertProblemAsync(await Client.GetAsync(new Uri($"/api/installs/{jobId}/screen", UriKind.Relative)), HttpStatusCode.ServiceUnavailable, "screen_unavailable");

    _gate.SetResult();
    await WaitForRunEndAsync(runId);
    await AssertProblemAsync(await Client.GetAsync(new Uri($"/api/installs/{jobId}/screen", UriKind.Relative)), HttpStatusCode.Conflict, "install_not_active");
    await AssertProblemAsync(await Client.GetAsync(new Uri("/api/installs/none/screen", UriKind.Relative)), HttpStatusCode.NotFound, "install_not_found");
  }

  // US2: a fake APKPure runner that waits for the risk answer, as PackageVerifyAndInstall does.
  private void UseRiskWaitRunner() {
    _apkRunner.Behavior = async (ctx, ct) => {
      var decision = await ctx.WaitForDecisionAsync(InstallStates.AwaitingRiskDecision, TimeSpan.FromMinutes(1), null, ct);
      if (decision?.Accepted == true) ctx.Succeed(InstallStates.Installed, "7.0.159", 70159);
    };
  }

  private async Task<JsonElement> WaitForJobStateAsync(string id, string state) {
    for (var i = 0; i < 200; i++) {
      var job = await JsonAsync(await Client.GetAsync(new Uri($"/api/installs/{id}", UriKind.Relative)));
      if (job.GetProperty("state").GetString() == state) return job;
      await Task.Delay(25);
    }
    throw new TimeoutException("The job did not reach " + state + ".");
  }

  [Fact]
  public async Task ApkPureStartsAndRefusesTheTimeLimit() {
    var response = await StartAsync(new { gameId = "game-1", instanceIndexes = new[] { 0 }, sourceType = "apkPure" });
    response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    var body = await JsonAsync(response);
    body.GetProperty("jobs")[0].GetProperty("sourceType").GetString().Should().Be("apkPure");
    await WaitForRunEndAsync(body.GetProperty("run").GetProperty("id").GetString()!);

    await AssertProblemAsync(await StartAsync(new { gameId = "game-1", instanceIndexes = new[] { 0 }, sourceType = "apkPure", timeoutMinutes = 30 }), HttpStatusCode.BadRequest, "validation_error");
  }

  [Fact]
  public async Task AcceptRiskFollowsTheContract() {
    UseRiskWaitRunner();
    var body = await JsonAsync(await StartAsync(new { gameId = "game-1", instanceIndexes = new[] { 0 }, sourceType = "apkPure" }));
    var id = body.GetProperty("jobs")[0].GetProperty("id").GetString()!;
    await WaitForJobStateAsync(id, "awaitingRiskDecision");

    await AssertProblemAsync(await Client.PostAsJsonAsync($"/api/installs/{id}/accept-risk", new { acceptRisk = false }), HttpStatusCode.BadRequest, "risk_acceptance_required");
    var accepted = await Client.PostAsJsonAsync($"/api/installs/{id}/accept-risk", new { acceptRisk = true });
    accepted.StatusCode.Should().Be(HttpStatusCode.Accepted);
    (await JsonAsync(accepted)).GetProperty("id").GetString().Should().Be(id);

    await WaitForJobStateAsync(id, "installed");
    await AssertProblemAsync(await Client.PostAsJsonAsync($"/api/installs/{id}/accept-risk", new { acceptRisk = true }), HttpStatusCode.Conflict, "install_not_awaiting_decision");
    await AssertProblemAsync(await Client.PostAsJsonAsync("/api/installs/none/accept-risk", new { acceptRisk = true }), HttpStatusCode.NotFound, "install_not_found");
  }

  [Fact]
  public async Task GamepackDecisionFollowsTheContract() {
    UseRiskWaitRunner();
    var body = await JsonAsync(await StartAsync(new { gameId = "game-1", instanceIndexes = new[] { 0 }, sourceType = "apkPure" }));
    var id = body.GetProperty("jobs")[0].GetProperty("id").GetString()!;
    await WaitForJobStateAsync(id, "awaitingRiskDecision");

    await AssertProblemAsync(await Client.PostAsJsonAsync($"/api/installs/{id}/gamepack-decision", new { }), HttpStatusCode.BadRequest, "validation_error");
    await AssertProblemAsync(await Client.PostAsJsonAsync($"/api/installs/{id}/gamepack-decision", new { getGamepack = true }), HttpStatusCode.Conflict, "install_not_awaiting_decision");
    await AssertProblemAsync(await Client.PostAsJsonAsync("/api/installs/none/gamepack-decision", new { getGamepack = true }), HttpStatusCode.NotFound, "install_not_found");
    (await Client.PostAsync(new Uri($"/api/installs/{id}/cancel", UriKind.Relative), null)).StatusCode.Should().Be(HttpStatusCode.Accepted);
    await WaitForJobStateAsync(id, "cancelled");
  }

  [Fact]
  public async Task TrustedCertificatesGivesTheItems() {
    var response = await Client.GetAsync(new Uri("/api/installs/trusted-certificates?packageName=com.example.game", UriKind.Relative));

    response.StatusCode.Should().Be(HttpStatusCode.OK);
    (await JsonAsync(response)).GetProperty("items").ValueKind.Should().Be(JsonValueKind.Array);
  }

  [Fact]
  public async Task AHostWithNoAdbGivesNotSupported() {
    using var host = NewHost(supported: false);

    var post = await host.Client.PostAsJsonAsync("/api/installs", new { gameId = "game-1", instanceIndexes = new[] { 0 }, sourceType = "googlePlay" });
    await AssertProblemAsync(post, HttpStatusCode.NotImplemented, "not_supported");
    await AssertProblemAsync(await host.Client.GetAsync(new Uri("/api/installs/emulators", UriKind.Relative)), HttpStatusCode.NotImplemented, "not_supported");
    (await host.Client.GetAsync(new Uri("/api/installs", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
  }
}

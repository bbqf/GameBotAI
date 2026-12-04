using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Commands;
using GameBot.Domain.Logging;
using GameBot.Service.Services.ExecutionLog;
using GameBot.Service.Services.SequenceExecution;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

#pragma warning disable CA1861

namespace GameBot.IntegrationTests.Sequences;

/// <summary>
/// Feature 218 (issue 440): a sequence run that ends early (time limit or stop) keeps the step nodes of the
/// steps that ended before the end, in its own subtree and in the queue segment subtree. A run that ends
/// normally keeps its log with no change.
/// </summary>
[Collection("ConfigIsolation")]
public sealed class SequenceCancelledRunStepLogTests : IDisposable {
  private const string OneByOnePngBase64 = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO2n5u4AAAAASUVORK5CYII=";

  private readonly string? _prevUseAdb;
  private readonly string? _prevDynamicPort;
  private readonly string? _prevAuthToken;
  private readonly string? _prevScreenImage;
  private readonly string _dataDir;

  public SequenceCancelledRunStepLogTests() {
    _prevUseAdb = Environment.GetEnvironmentVariable("GAMEBOT_USE_ADB");
    _prevDynamicPort = Environment.GetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT");
    _prevAuthToken = Environment.GetEnvironmentVariable("GAMEBOT_AUTH_TOKEN");
    _prevScreenImage = Environment.GetEnvironmentVariable("GAMEBOT_TEST_SCREEN_IMAGE_B64");
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", "true");
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    Environment.SetEnvironmentVariable("GAMEBOT_TEST_SCREEN_IMAGE_B64", OneByOnePngBase64);
    _dataDir = TestEnvironment.PrepareCleanDataDir();
  }

  public void Dispose() {
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", _prevUseAdb);
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", _prevDynamicPort);
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", _prevAuthToken);
    Environment.SetEnvironmentVariable("GAMEBOT_TEST_SCREEN_IMAGE_B64", _prevScreenImage);
    GC.SuppressFinalize(this);
  }

  // ── fixtures ──────────────────────────────────────────────────────────

  private static HttpClient CreateClient(WebApplicationFactory<Program> app) {
    var client = app.CreateClient();
    client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");
    return client;
  }

  // A wait with no target is a plain delay: with TimeoutMs 0 it ends at once, with a long time it outlives the limit.
  private static object WaitStep(string stepId, int timeoutMs) => new {
    stepId,
    stepType = "Action",
    primitiveAction = new { type = "WaitForImage", schemaVersion = "v1", payload = new { timeoutMs } }
  };

  private static object[] QuickQuickSlow() => new[] { WaitStep("quick-1", 0), WaitStep("quick-2", 0), WaitStep("slow", 60_000) };

  private static async Task<string> CreateSequenceAsync(HttpClient client, string name, object[] steps, object[]? parameters = null) {
    var response = await client.PostAsJsonAsync(
      new Uri("/api/sequences", UriKind.Relative),
      new { name, version = 1, parameters = parameters ?? Array.Empty<object>(), steps }).ConfigureAwait(false);
    var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
    response.StatusCode.Should().Be(HttpStatusCode.Created, body);
    return JsonDocument.Parse(body).RootElement.GetProperty("id").GetString()!;
  }

  private static async Task RunWithTimeLimitAsync(
      IServiceProvider services, string sequenceId, ExecutionLogContext? parentContext, int limitMs) {
    using var timer = new CancellationTokenSource();
    using var stop = new CancellationTokenSource();
    using var firing = CancellationTokenSource.CreateLinkedTokenSource(timer.Token, stop.Token);
    timer.CancelAfter(TimeSpan.FromMilliseconds(limitMs));

    using (SequenceTimeLimitScope.Push(limitMs, timer.Token, stop.Token)) {
      var act = async () => await services.GetRequiredService<ISequenceExecutionService>()
        .ExecuteAsync(sequenceId, sessionId: null, parentContext, firing.Token).ConfigureAwait(false);
      await act.Should().ThrowAsync<OperationCanceledException>().ConfigureAwait(false);
    }
  }

  private static async Task<ExecutionLogEntry> SequenceEntryAsync(IServiceProvider services, string sequenceId) {
    var page = await services.GetRequiredService<IExecutionLogService>()
      .QueryAsync(new ExecutionLogQuery { ObjectType = "sequence", ObjectId = sequenceId, PageSize = 100 })
      .ConfigureAwait(false);
    page.Items.Should().ContainSingle();
    return page.Items[0];
  }

  private static async Task<JsonElement> SubtreeAsync(HttpClient client, string executionId) =>
    await client.GetFromJsonAsync<JsonElement>(new Uri($"/api/execution-logs/{executionId}/subtree", UriKind.Relative)).ConfigureAwait(false);

  private static List<JsonElement> Children(JsonElement node) => node.GetProperty("children").EnumerateArray().ToList();

  private static string? StepIdOf(JsonElement node) =>
    node.TryGetProperty("deepLink", out var link) && link.ValueKind == JsonValueKind.Object && link.TryGetProperty("stepId", out var id)
      ? id.GetString()
      : null;

  private static IEnumerable<JsonElement> Descendants(JsonElement node) {
    foreach (var child in Children(node)) {
      yield return child;
      foreach (var inner in Descendants(child)) {
        yield return inner;
      }
    }
  }

  private static JsonElement SequenceNode(JsonElement segmentRoot) =>
    Descendants(segmentRoot).First(n => n.GetProperty("nodeKind").GetString() == "sequence");

  // ── own subtree ───────────────────────────────────────────────────────

  [Fact]
  public async Task CancelledRunSubtreeHasStepNodesOfStepsThatEnded() {
    using var app = new WebApplicationFactory<Program>();
    using var client = CreateClient(app);
    var id = await CreateSequenceAsync(client, "cancel-steps", QuickQuickSlow()).ConfigureAwait(false);

    await RunWithTimeLimitAsync(app.Services, id, null, 500).ConfigureAwait(false);

    var entry = await SequenceEntryAsync(app.Services, id).ConfigureAwait(false);
    var root = (await SubtreeAsync(client, entry.Id).ConfigureAwait(false)).GetProperty("root");
    var stepIds = Children(root).Select(StepIdOf).ToList();
    stepIds.Should().Equal("quick-1", "quick-2");
  }

  [Fact]
  public async Task CancelledRunRootKeepsTimeLimitMessage() {
    using var app = new WebApplicationFactory<Program>();
    using var client = CreateClient(app);
    var id = await CreateSequenceAsync(client, "cancel-root", QuickQuickSlow()).ConfigureAwait(false);

    await RunWithTimeLimitAsync(app.Services, id, null, 500).ConfigureAwait(false);

    var entry = await SequenceEntryAsync(app.Services, id).ConfigureAwait(false);
    var root = (await SubtreeAsync(client, entry.Id).ConfigureAwait(false)).GetProperty("root");
    root.GetProperty("message").GetString().Should().Be(
      "Sequence 'cancel-root' exceeded its time limit of 500 ms and was cancelled before it finished.");
    root.GetProperty("status").GetString().Should().Be("failure");
    root.GetProperty("cancellationReason").GetString().Should().Be("sequence_time_limit");
    root.GetProperty("timeLimitMs").GetInt32().Should().Be(500);
  }

  [Fact]
  public async Task CancelledRunInLoopHasLoopNodeWithPasses() {
    using var app = new WebApplicationFactory<Program>();
    using var client = CreateClient(app);
    var id = await CreateSequenceAsync(client, "cancel-loop", new object[] {
      new {
        stepId = "retry-loop",
        stepType = "Loop",
        loop = new { loopType = "count", count = 1000 },
        body = new[] { WaitStep("body-wait", 50) }
      }
    }).ConfigureAwait(false);

    await RunWithTimeLimitAsync(app.Services, id, null, 500).ConfigureAwait(false);

    var entry = await SequenceEntryAsync(app.Services, id).ConfigureAwait(false);
    var root = (await SubtreeAsync(client, entry.Id).ConfigureAwait(false)).GetProperty("root");
    var children = Children(root);
    children.Should().Contain(n => StepIdOf(n) == "body-wait");
    var loop = children.Single(n => n.GetProperty("nodeKind").GetString() == "loop");
    loop.GetProperty("status").GetString().Should().Be("failure");
    var message = loop.GetProperty("message").GetString();
    message.Should().StartWith("Loop '");
    message.Should().Contain("because the run ended early.");
  }

  [Fact]
  public async Task CancelledRunWithConditionHasConditionTrace() {
    using var app = new WebApplicationFactory<Program>();
    using var client = CreateClient(app);
    var id = await CreateSequenceAsync(
      client,
      "cancel-if",
      new object[] {
        new {
          stepId = "check",
          stepType = "If",
          @if = new { condition = new { type = "parameter", name = "batch", @operator = "equals", value = 1 } },
          body = new[] { WaitStep("in-if", 0) }
        },
        WaitStep("slow", 60_000)
      },
      new object[] { new { name = "batch", type = "number", @default = "1" } }).ConfigureAwait(false);

    await RunWithTimeLimitAsync(app.Services, id, null, 500).ConfigureAwait(false);

    var entry = await SequenceEntryAsync(app.Services, id).ConfigureAwait(false);
    var root = (await SubtreeAsync(client, entry.Id).ConfigureAwait(false)).GetProperty("root");
    var ifNode = Children(root).Single(n => n.GetProperty("nodeKind").GetString() == "if" && StepIdOf(n) == "check");
    ifNode.GetProperty("conditionTrace").ValueKind.Should().Be(JsonValueKind.Object);
    ifNode.GetProperty("conditionTrace").GetProperty("finalResult").GetBoolean().Should().BeTrue();
  }

  [Fact]
  public async Task StoppedRunKeepsStepNodes() {
    using var app = new WebApplicationFactory<Program>();
    using var client = CreateClient(app);
    var id = await CreateSequenceAsync(client, "cancel-stop", QuickQuickSlow()).ConfigureAwait(false);

    using var timer = new CancellationTokenSource();
    using var stop = new CancellationTokenSource();
    using var firing = CancellationTokenSource.CreateLinkedTokenSource(timer.Token, stop.Token);
    stop.CancelAfter(TimeSpan.FromMilliseconds(500));
    var act = async () => await app.Services.GetRequiredService<ISequenceExecutionService>()
      .ExecuteAsync(id, sessionId: null, parentContext: null, firing.Token).ConfigureAwait(false);
    await act.Should().ThrowAsync<OperationCanceledException>().ConfigureAwait(false);

    var entry = await SequenceEntryAsync(app.Services, id).ConfigureAwait(false);
    var root = (await SubtreeAsync(client, entry.Id).ConfigureAwait(false)).GetProperty("root");
    Children(root).Select(StepIdOf).Should().Equal("quick-1", "quick-2");
    root.GetProperty("message").GetString().Should().Be("Sequence 'cancel-stop' was cancelled before it finished.");
    root.TryGetProperty("cancellationReason", out var reason).Should().BeTrue();
    reason.ValueKind.Should().Be(JsonValueKind.Null);
  }

  [Fact]
  public async Task StepLogBuildFailureKeepsRootClosed() {
    var sequenceId = "cancel-build-failure";
    var inner = new FileSequenceRepository(_dataDir);
    var wrapper = new FailingOnLaterReadRepository(inner, sequenceId, failFromCall: 3);
    using var baseFactory = new WebApplicationFactory<Program>();
    using var app = baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(s => {
      s.RemoveAll<ISequenceRepository>();
      s.AddSingleton<ISequenceRepository>(wrapper);
    }));
    using var client = CreateClient(app);
    var sequence = new CommandSequence { Id = sequenceId, Name = sequenceId };
    sequence.SetSteps(new[] {
      new SequenceStep { Order = 0, StepId = "quick-1", StepType = SequenceStepType.Action, WaitForImage = new WaitForImageConfig { TimeoutMs = 0 } },
      new SequenceStep { Order = 1, StepId = "slow", StepType = SequenceStepType.Action, WaitForImage = new WaitForImageConfig { TimeoutMs = 60_000 } }
    });
    await app.Services.GetRequiredService<ISequenceRepository>().CreateAsync(sequence).ConfigureAwait(false);

    await RunWithTimeLimitAsync(app.Services, sequenceId, null, 500).ConfigureAwait(false);

    var entry = await SequenceEntryAsync(app.Services, sequenceId).ConfigureAwait(false);
    entry.FinalStatus.Should().Be("failure");
    entry.Summary.Should().Contain("exceeded its time limit of 500 ms");
    entry.Details.Should().ContainSingle().Which.Kind.Should().Be("sequence");
  }

  private sealed class FailingOnLaterReadRepository : ISequenceRepository {
    private readonly ISequenceRepository _inner;
    private readonly string _failId;
    private readonly int _failFromCall;
    private int _calls;

    public FailingOnLaterReadRepository(ISequenceRepository inner, string failId, int failFromCall) {
      _inner = inner;
      _failId = failId;
      _failFromCall = failFromCall;
    }

    public Task<CommandSequence?> GetAsync(string id) {
      if (string.Equals(id, _failId, StringComparison.Ordinal) && Interlocked.Increment(ref _calls) >= _failFromCall) {
        throw new InvalidOperationException("The test repository fails this read.");
      }

      return _inner.GetAsync(id);
    }

    public Task<IReadOnlyList<CommandSequence>> ListAsync() => _inner.ListAsync();
    public Task<CommandSequence> CreateAsync(CommandSequence sequence) => _inner.CreateAsync(sequence);
    public Task<CommandSequence> UpdateAsync(CommandSequence sequence) => _inner.UpdateAsync(sequence);
    public Task<bool> DeleteAsync(string id) => _inner.DeleteAsync(id);
  }

  // ── queue segment ─────────────────────────────────────────────────────

  [Fact]
  public async Task QueueSegmentSubtreeShowsStepNodesOfCancelledRun() {
    using var app = new WebApplicationFactory<Program>();
    using var client = CreateClient(app);
    var id = await CreateSequenceAsync(client, "cancel-segment", QuickQuickSlow()).ConfigureAwait(false);
    var log = app.Services.GetRequiredService<IExecutionLogService>();
    var segmentId = await log.LogQueueStartAsync("q-218", "Queue 218").ConfigureAwait(false);
    var context = new ExecutionLogContext {
      ParentExecutionId = segmentId,
      RootExecutionId = segmentId,
      Depth = 1,
      OriginatingQueueId = "q-218"
    };

    await RunWithTimeLimitAsync(app.Services, id, context, 500).ConfigureAwait(false);

    var segmentRoot = (await SubtreeAsync(client, segmentId).ConfigureAwait(false)).GetProperty("root");
    var sequenceNode = SequenceNode(segmentRoot);
    Children(sequenceNode).Select(StepIdOf).Should().Equal("quick-1", "quick-2");

    var entry = await SequenceEntryAsync(app.Services, id).ConfigureAwait(false);
    var ownRoot = (await SubtreeAsync(client, entry.Id).ConfigureAwait(false)).GetProperty("root");
    Children(ownRoot).Select(StepIdOf).Should().Equal(Children(sequenceNode).Select(StepIdOf));
  }

  [Fact]
  public async Task QueueSegmentCommandNodesOfCancelledRunUseStepMessage() {
    using var app = new WebApplicationFactory<Program>();
    using var client = CreateClient(app);
    var commandResponse = await client.PostAsJsonAsync(new Uri("/api/commands", UriKind.Relative), new {
      name = "seg-cmd",
      triggerId = (string?)null,
      steps = new[] {
        new {
          type = "PrimitiveTap",
          order = 0,
          primitiveTap = new { detectionTarget = new { referenceImageId = "does_not_exist", confidence = 0.99, offsetX = 0, offsetY = 0 } }
        }
      }
    }).ConfigureAwait(false);
    commandResponse.EnsureSuccessStatusCode();
    var commandId = (await commandResponse.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("id").GetString();
    object CommandStep(string stepId) => new {
      stepId,
      stepType = "Action",
      primitiveAction = new { type = "command", schemaVersion = "v1", payload = new { commandId } }
    };
    var id = await CreateSequenceAsync(client, "cancel-commands", new[] { CommandStep("run-1"), CommandStep("run-2"), WaitStep("slow", 60_000) }).ConfigureAwait(false);
    var gameResponse = await client.PostAsJsonAsync(new Uri("/api/games", UriKind.Relative), new { name = "seg-game", description = "desc" }).ConfigureAwait(false);
    gameResponse.EnsureSuccessStatusCode();
    var gameId = (await gameResponse.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("id").GetString();
    var sessionResponse = await client.PostAsJsonAsync(new Uri("/api/sessions", UriKind.Relative), new { gameId }).ConfigureAwait(false);
    sessionResponse.EnsureSuccessStatusCode();
    var sessionId = (await sessionResponse.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false)).GetProperty("id").GetString();

    var log = app.Services.GetRequiredService<IExecutionLogService>();
    var segmentId = await log.LogQueueStartAsync("q-218b", "Queue 218b").ConfigureAwait(false);
    var context = new ExecutionLogContext { ParentExecutionId = segmentId, RootExecutionId = segmentId, Depth = 1, OriginatingQueueId = "q-218b" };
    using var timer = new CancellationTokenSource();
    using var stop = new CancellationTokenSource();
    using var firing = CancellationTokenSource.CreateLinkedTokenSource(timer.Token, stop.Token);
    timer.CancelAfter(TimeSpan.FromMilliseconds(1500));
    using (SequenceTimeLimitScope.Push(1500, timer.Token, stop.Token)) {
      var act = async () => await app.Services.GetRequiredService<ISequenceExecutionService>()
        .ExecuteAsync(id, sessionId, context, firing.Token).ConfigureAwait(false);
      await act.Should().ThrowAsync<OperationCanceledException>().ConfigureAwait(false);
    }

    var segmentRoot = (await SubtreeAsync(client, segmentId).ConfigureAwait(false)).GetProperty("root");
    var commandNodes = Children(SequenceNode(segmentRoot)).Where(n => StepIdOf(n) is "run-1" or "run-2").ToList();
    commandNodes.Should().HaveCount(2);
    foreach (var node in commandNodes) {
      var message = node.GetProperty("message").GetString();
      message.Should().StartWith("Step '");
      message.Should().Contain("ran command '");
      message.Should().NotContain("tracked step outcomes");
    }
  }

  // ── runs that end normally ────────────────────────────────────────────

  [Fact]
  public async Task NormalRunLogIsUnchanged() {
    using var app = new WebApplicationFactory<Program>();
    using var client = CreateClient(app);
    var id = await CreateSequenceAsync(client, "normal-run", new[] { WaitStep("quick-1", 0), WaitStep("quick-2", 0) }).ConfigureAwait(false);

    await app.Services.GetRequiredService<ISequenceExecutionService>()
      .ExecuteAsync(id, sessionId: null, parentContext: null).ConfigureAwait(false);

    var entry = await SequenceEntryAsync(app.Services, id).ConfigureAwait(false);
    entry.FinalStatus.Should().Be("success");
    entry.Summary.Should().Be("Sequence 'normal-run' success with 2 steps executed.");
    var headers = entry.Details.Where(d => d.Kind == "sequence").ToList();
    headers.Should().ContainSingle().Which.Message.Should().StartWith("Executed commands:");
    var stepItems = entry.Details.Where(d => d.Kind == "step").ToList();
    stepItems.Should().HaveCount(2);
    stepItems.Select(d => JsonSerializer.SerializeToElement(d.Attributes!["stepOrder"]).GetInt32()).Should().Equal(1, 2);

    var root = (await SubtreeAsync(client, entry.Id).ConfigureAwait(false)).GetProperty("root");
    Descendants(root).Select(n => n.TryGetProperty("message", out var m) ? m.GetString() : null)
      .Should().NotContain(m => m != null && m.Contains("because the run ended early", StringComparison.Ordinal));
  }
}

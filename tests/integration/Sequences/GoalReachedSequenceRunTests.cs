using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

#pragma warning disable CA2007, CA1861, CA2000, CA1416

namespace GameBot.IntegrationTests.Sequences;

/// <summary>
/// Feature 214: a sequence with a goal-reached step between two steps ends with the status GoalReached. The execution
/// log has the final status goalReached and the step outcome goal_reached.
/// </summary>
[Collection("ConfigIsolation")]
public sealed class GoalReachedSequenceRunTests : IDisposable {
  private readonly string? _prevUseAdb;
  private readonly string? _prevDynamicPort;
  private readonly string? _prevAuthToken;
  private readonly string? _prevDataDir;
  private readonly string? _prevStorageRoot;

  public GoalReachedSequenceRunTests() {
    _prevUseAdb = Environment.GetEnvironmentVariable("GAMEBOT_USE_ADB");
    _prevDynamicPort = Environment.GetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT");
    _prevAuthToken = Environment.GetEnvironmentVariable("GAMEBOT_AUTH_TOKEN");
    _prevDataDir = Environment.GetEnvironmentVariable("GAMEBOT_DATA_DIR");
    _prevStorageRoot = Environment.GetEnvironmentVariable("Service__Storage__Root");

    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", "true");
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    TestEnvironment.PrepareCleanDataDir();
  }

  public void Dispose() {
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", _prevUseAdb);
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", _prevDynamicPort);
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", _prevAuthToken);
    Environment.SetEnvironmentVariable("GAMEBOT_DATA_DIR", _prevDataDir);
    Environment.SetEnvironmentVariable("Service__Storage__Root", _prevStorageRoot);
    GC.SuppressFinalize(this);
  }

  private static HttpClient NewClient(WebApplicationFactory<Program> app) {
    var client = app.CreateClient();
    client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");
    return client;
  }

  private static object Notify(string id) => new {
    stepId = id,
    stepType = "Action",
    primitiveAction = new { type = "notify", schemaVersion = "1", payload = new { message = "step " + id } }
  };

  private static object Goal(string id, string message) => new {
    stepId = id,
    stepType = "Action",
    primitiveAction = new { type = "goal-reached", schemaVersion = "1", payload = new { message } }
  };

  [Fact]
  public async Task AGoalStepEndsTheRunAndTheLogShowsIt() {
    using var app = new WebApplicationFactory<Program>();
    var client = NewClient(app);
    var create = await client.PostAsJsonAsync("/api/sequences", new {
      name = "goal-" + Guid.NewGuid().ToString("N"),
      version = 1,
      steps = new[] { Notify("first"), Goal("goal", "Found quest-b"), Notify("last") }
    });
    var created = await create.Content.ReadAsStringAsync();
    create.StatusCode.Should().Be(HttpStatusCode.Created, created);
    var id = JsonDocument.Parse(created).RootElement.GetProperty("id").GetString()!;

    var run = await client.PostAsJsonAsync($"/api/sequences/{id}/execute", new { sessionId = "fake-session" });
    var body = await run.Content.ReadAsStringAsync();
    run.StatusCode.Should().Be(HttpStatusCode.OK, body);
    var result = JsonDocument.Parse(body).RootElement;

    result.GetProperty("status").GetString().Should().Be("GoalReached");
    result.GetProperty("goalMessage").GetString().Should().Be("Found quest-b");
    var steps = result.GetProperty("steps").EnumerateArray().Select(s => s.GetProperty("commandId").GetString()).ToArray();
    steps.Should().Contain("goal").And.NotContain("last");
    result.GetProperty("steps").EnumerateArray().First(s => s.GetProperty("commandId").GetString() == "goal")
      .GetProperty("actionOutcome").GetString().Should().Be("goal_reached");

    var list = await client.GetAsync(new Uri("/api/execution-logs?filterStatus=goalReached", UriKind.Relative));
    var listBody = await list.Content.ReadAsStringAsync();
    list.StatusCode.Should().Be(HttpStatusCode.OK, listBody);
    var items = JsonDocument.Parse(listBody).RootElement.GetProperty("items").EnumerateArray().ToArray();
    items.Should().NotBeEmpty();
    items.Should().Contain(i => i.GetProperty("finalStatus").GetString() == "goalReached");
  }
}

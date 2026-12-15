using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Logging;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameBot.IntegrationTests.ExecutionLogs;

/// <summary>
/// Feature 234 (T019): a stored condition trace with the wait keys <c>frameWaitMs</c> and
/// <c>frameWaitLimitMs</c> comes back from the execution log endpoint with both keys and their values.
/// </summary>
[Collection("ConfigIsolation")]
public sealed class ExecutionLogStaleFrameWaitTests {
  [Fact]
  public async Task DetailEndpointReturnsTheFrameWaitKeysOfAnOperandResult() {
    var previousAuthToken = Environment.GetEnvironmentVariable("GAMEBOT_AUTH_TOKEN");
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    TestEnvironment.PrepareCleanDataDir();

    try {
      using var app = new WebApplicationFactory<Program>();
      using var client = app.CreateClient();
      client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");

      var repository = app.Services.GetRequiredService<IExecutionLogRepository>();
      var trace = new ConditionEvaluationTrace(
        true,
        "true",
        null,
        new[] {
          new Dictionary<string, object?> {
            ["targetRef"] = "pns-gather-search",
            ["result"] = true,
            ["captureId"] = "frame-new",
            ["frameAgeMs"] = 40L,
            ["frameWaitMs"] = 1250L,
            ["frameWaitLimitMs"] = 10000L
          }
        },
        Array.Empty<Dictionary<string, object?>>());

      var entry = new ExecutionLogEntry {
        Id = "exe-234-001",
        TimestampUtc = DateTimeOffset.UtcNow,
        ExecutionType = "sequence",
        FinalStatus = "success",
        ObjectRef = new ExecutionObjectReference("sequence", "seq-234", "Stale frame wait"),
        Navigation = new ExecutionNavigationContext("/authoring/sequences/seq-234", null),
        Hierarchy = new ExecutionHierarchyContext("exe-234-001", null, 0, null),
        Summary = "Condition evaluated on a new frame.",
        StepOutcomes = new[] {
          new ExecutionStepOutcome(1, "command", "executed", null, "Condition true", "seq-234", "down-6", "Stale frame wait", "Level down", trace)
        },
        RetentionExpiresUtc = DateTimeOffset.UtcNow.AddDays(7)
      };

      await repository.AddAsync(entry).ConfigureAwait(false);

      var response = await client.GetAsync(new Uri($"/api/execution-logs/{entry.Id}", UriKind.Relative)).ConfigureAwait(false);
      response.EnsureSuccessStatusCode();

      using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
      var operand = doc.RootElement.GetProperty("stepOutcomes")[0]
        .GetProperty("conditionTrace").GetProperty("operandResults")[0];

      operand.GetProperty("captureId").GetString().Should().Be("frame-new");
      operand.GetProperty("frameWaitMs").GetInt64().Should().Be(1250);
      operand.GetProperty("frameWaitLimitMs").GetInt64().Should().Be(10000);
    }
    finally {
      Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", previousAuthToken);
    }
  }
}

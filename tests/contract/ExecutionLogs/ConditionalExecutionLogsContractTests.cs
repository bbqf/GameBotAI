using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Logging;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameBot.ContractTests.ExecutionLogs;

public sealed class ConditionalExecutionLogsContractTests : IDisposable {
  private readonly string? _prevToken;

  public ConditionalExecutionLogsContractTests() {
    _prevToken = Environment.GetEnvironmentVariable("GAMEBOT_AUTH_TOKEN");
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
  }

  public void Dispose() {
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", _prevToken);
    GC.SuppressFinalize(this);
  }

  [Fact]
  public async Task DetailEndpointExposesDeepLinkAndConditionTraceContracts() {
    using var app = new WebApplicationFactory<Program>();
    var client = app.CreateClient();
    client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");

    var repository = app.Services.GetRequiredService<IExecutionLogRepository>();
    var entry = new ExecutionLogEntry {
      Id = "contract-us3-1",
      TimestampUtc = DateTimeOffset.UtcNow,
      ExecutionType = "sequence",
      FinalStatus = "success",
      ObjectRef = new ExecutionObjectReference("sequence", "seq-contract-us3", "Contract Sequence"),
      Navigation = new ExecutionNavigationContext("/authoring/sequences/seq-contract-us3", null),
      Hierarchy = new ExecutionHierarchyContext("contract-us3-1", null, 0, null),
      Summary = "ok",
      StepOutcomes = new[] {
        new ExecutionStepOutcome(
          1,
          "condition",
          "executed",
          null,
          "Condition true",
          "seq-contract-us3",
          "step-1",
          "Contract Sequence",
          "Step 1",
          new ConditionEvaluationTrace(true, "true", null, Array.Empty<Dictionary<string, object?>>(), Array.Empty<Dictionary<string, object?>>()))
      },
      RetentionExpiresUtc = DateTimeOffset.UtcNow.AddDays(7)
    };

    await repository.AddAsync(entry).ConfigureAwait(false);

    var response = await client.GetAsync(new Uri($"/api/execution-logs/{entry.Id}", UriKind.Relative)).ConfigureAwait(false);
    response.EnsureSuccessStatusCode();

    using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    var step = doc.RootElement.GetProperty("stepOutcomes")[0];

    step.TryGetProperty("deepLink", out var deepLink).Should().BeTrue();
    deepLink.TryGetProperty("sequenceId", out _).Should().BeTrue();
    deepLink.TryGetProperty("stepId", out _).Should().BeTrue();
    deepLink.TryGetProperty("resolutionStatus", out _).Should().BeTrue();

    step.TryGetProperty("conditionTrace", out var trace).Should().BeTrue();
    trace.TryGetProperty("finalResult", out _).Should().BeTrue();
    trace.TryGetProperty("selectedBranch", out _).Should().BeTrue();
    trace.TryGetProperty("operandResults", out _).Should().BeTrue();
    trace.TryGetProperty("operatorSteps", out _).Should().BeTrue();
  }

  [Fact]
  public async Task DetailEndpointReturnsTheOperandResultsOfAGuardTrace() {
    // Feature 223: a step guard trace lists one operand result for each evaluated leaf.
    using var app = new WebApplicationFactory<Program>();
    var client = app.CreateClient();
    client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");

    var repository = app.Services.GetRequiredService<IExecutionLogRepository>();
    var operand = new Dictionary<string, object?> {
      ["operandType"] = "imageVisible",
      ["targetRef"] = "boss",
      ["expectedState"] = "visible",
      ["threshold"] = 0.85,
      ["negate"] = true,
      ["rawResult"] = true,
      ["result"] = false,
      ["score"] = 0.97,
      ["captureId"] = "cap1",
      ["frameAgeMs"] = 120L
    };
    var entry = new ExecutionLogEntry {
      Id = "contract-223-1",
      TimestampUtc = DateTimeOffset.UtcNow,
      ExecutionType = "sequence",
      FinalStatus = "success",
      ObjectRef = new ExecutionObjectReference("sequence", "seq-contract-223", "Contract Sequence"),
      Navigation = new ExecutionNavigationContext("/authoring/sequences/seq-contract-223", null),
      Hierarchy = new ExecutionHierarchyContext("contract-223-1", null, 0, null),
      Summary = "ok",
      StepOutcomes = new[] {
        new ExecutionStepOutcome(
          1,
          "condition",
          "skipped",
          null,
          "Step skipped",
          "seq-contract-223",
          "step-1",
          "Contract Sequence",
          "Step 1",
          new ConditionEvaluationTrace(false, "false", null, new[] { operand }, Array.Empty<Dictionary<string, object?>>()))
      },
      RetentionExpiresUtc = DateTimeOffset.UtcNow.AddDays(7)
    };

    await repository.AddAsync(entry).ConfigureAwait(false);

    var response = await client.GetAsync(new Uri($"/api/execution-logs/{entry.Id}", UriKind.Relative)).ConfigureAwait(false);
    response.EnsureSuccessStatusCode();

    using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    var operands = doc.RootElement.GetProperty("stepOutcomes")[0].GetProperty("conditionTrace").GetProperty("operandResults");
    operands.GetArrayLength().Should().Be(1);
    var first = operands[0];
    foreach (var key in new[] { "operandType", "targetRef", "threshold", "result", "negate", "score", "captureId", "frameAgeMs" }) {
      first.TryGetProperty(key, out _).Should().BeTrue($"the key {key} is in the contract");
    }
  }

  [Fact]
  public async Task SubtreeEndpointReturnsTheGuardTraceOfACommandNodeWithAChildEntry() {
    // Feature 224 (issue #453): the command node with a child entry keeps the trace of the step.
    using var app = new WebApplicationFactory<Program>();
    var client = app.CreateClient();
    client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");

    var repository = app.Services.GetRequiredService<IExecutionLogRepository>();
    var operands = Enumerable.Range(0, 3).Select(i => new Dictionary<string, object?> {
      ["operandType"] = "imageVisible",
      ["targetRef"] = $"img-{i}",
      ["expectedState"] = "visible",
      ["threshold"] = 0.85,
      ["negate"] = true,
      ["rawResult"] = false,
      ["result"] = true,
      ["score"] = 0.1,
      ["captureId"] = "cap1",
      ["frameAgeMs"] = 120L
    }).ToArray();
    var root = new ExecutionLogEntry {
      Id = "contract-224-root",
      TimestampUtc = DateTimeOffset.UtcNow,
      ExecutionType = "sequence",
      FinalStatus = "failure",
      ObjectRef = new ExecutionObjectReference("sequence", "seq-contract-224", "Contract Sequence"),
      Navigation = new ExecutionNavigationContext("/authoring/sequences/seq-contract-224", null),
      Hierarchy = new ExecutionHierarchyContext("contract-224-root", null, 0, null),
      Summary = "failed",
      StepOutcomes = new[] {
        new ExecutionStepOutcome(
          1, "command", "not_executed", "detection_failed_after_3_retries", "Step requires dispatch",
          "seq-contract-224", "step-1", "Contract Sequence", "Step 1",
          new ConditionEvaluationTrace(true, "true", null, operands, Array.Empty<Dictionary<string, object?>>())) {
          CommandName = "Tap",
          CommandId = "cmd-224"
        }
      },
      RetentionExpiresUtc = DateTimeOffset.UtcNow.AddDays(7)
    };
    var child = new ExecutionLogEntry {
      Id = "contract-224-child",
      TimestampUtc = DateTimeOffset.UtcNow,
      ExecutionType = "command",
      FinalStatus = "failure",
      ObjectRef = new ExecutionObjectReference("command", "cmd-224", "Tap"),
      Navigation = new ExecutionNavigationContext("/authoring/commands/cmd-224", "/authoring/sequences/seq-contract-224"),
      Hierarchy = new ExecutionHierarchyContext("contract-224-root", "contract-224-root", 1, 1),
      Summary = "Tap failed.",
      StepOutcomes = new[] { new ExecutionStepOutcome(1, "primitiveTap", "not_executed", "not_executed", "No tap.") },
      RetentionExpiresUtc = DateTimeOffset.UtcNow.AddDays(7)
    };

    await repository.AddAsync(root).ConfigureAwait(false);
    await repository.AddAsync(child).ConfigureAwait(false);

    var response = await client.GetAsync(new Uri($"/api/execution-logs/{root.Id}/subtree", UriKind.Relative)).ConfigureAwait(false);
    response.EnsureSuccessStatusCode();

    using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    var node = FindNode(doc.RootElement, "contract-224-child");
    node.Should().NotBeNull("the subtree has the child command node");
    var traced = node!.Value.GetProperty("conditionTrace").GetProperty("operandResults");
    traced.GetArrayLength().Should().Be(3);
    foreach (var key in new[] { "operandType", "targetRef", "threshold", "negate", "rawResult", "result", "score", "captureId", "frameAgeMs" }) {
      traced[0].TryGetProperty(key, out _).Should().BeTrue($"the key {key} is in the contract");
    }

    var detail = await client.GetAsync(new Uri($"/api/execution-logs/{root.Id}", UriKind.Relative)).ConfigureAwait(false);
    detail.EnsureSuccessStatusCode();
    using var detailDoc = JsonDocument.Parse(await detail.Content.ReadAsStringAsync().ConfigureAwait(false));
    detailDoc.RootElement.GetProperty("stepOutcomes")[0].GetProperty("conditionTrace")
      .GetProperty("operandResults").GetArrayLength().Should().Be(3);
  }

  private static JsonElement? FindNode(JsonElement element, string executionId) {
    if (element.ValueKind == JsonValueKind.Object) {
      if (element.TryGetProperty("executionId", out var id) && id.ValueKind == JsonValueKind.String && id.GetString() == executionId) {
        return element;
      }

      foreach (var property in element.EnumerateObject()) {
        var found = FindNode(property.Value, executionId);
        if (found is not null) return found;
      }
    }
    else if (element.ValueKind == JsonValueKind.Array) {
      foreach (var item in element.EnumerateArray()) {
        var found = FindNode(item, executionId);
        if (found is not null) return found;
      }
    }

    return null;
  }
}

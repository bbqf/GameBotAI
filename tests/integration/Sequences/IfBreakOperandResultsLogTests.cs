using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Logging;
using GameBot.Service.Services.ExecutionLog;
using GameBot.Service.Services.SequenceExecution;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

#pragma warning disable CA1861

namespace GameBot.IntegrationTests.Sequences;

/// <summary>
/// Feature 224 (issue 453): the detail and the subtree of a real run show the operand results of an If step
/// and of a conditional Break step. The messages do not change.
/// </summary>
[Collection("ConfigIsolation")]
public sealed class IfBreakOperandResultsLogTests : IDisposable {
  private readonly string? _prevUseAdb;
  private readonly string? _prevDynamicPort;
  private readonly string? _prevAuthToken;

  public IfBreakOperandResultsLogTests() {
    _prevUseAdb = Environment.GetEnvironmentVariable("GAMEBOT_USE_ADB");
    _prevDynamicPort = Environment.GetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT");
    _prevAuthToken = Environment.GetEnvironmentVariable("GAMEBOT_AUTH_TOKEN");
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", "true");
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    TestEnvironment.PrepareCleanDataDir();
  }

  public void Dispose() {
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", _prevUseAdb);
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", _prevDynamicPort);
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", _prevAuthToken);
    GC.SuppressFinalize(this);
  }

  private static object WaitStep(string stepId) => new {
    stepId,
    stepType = "Action",
    primitiveAction = new { type = "WaitForImage", schemaVersion = "v1", payload = new { timeoutMs = 0 } }
  };

  private static IEnumerable<JsonElement> Descendants(JsonElement node) {
    if (!node.TryGetProperty("children", out var children) || children.ValueKind != JsonValueKind.Array) yield break;
    foreach (var child in children.EnumerateArray()) {
      yield return child;
      foreach (var inner in Descendants(child)) yield return inner;
    }
  }

  private static string? StepIdOf(JsonElement node) =>
    node.TryGetProperty("deepLink", out var link) && link.ValueKind == JsonValueKind.Object && link.TryGetProperty("stepId", out var id)
      ? id.GetString()
      : null;

  [Fact]
  public async Task DetailAndSubtreeShowTheOperandResultsOfIfAndBreakSteps() {
    using var app = new WebApplicationFactory<Program>();
    using var client = app.CreateClient();
    client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");

    var create = await client.PostAsJsonAsync(new Uri("/api/sequences", UriKind.Relative), new {
      name = "if-break-operands",
      version = 1,
      parameters = new object[] { new { name = "batch", type = "number", @default = "1" } },
      steps = new object[] {
        new {
          stepId = "check",
          stepType = "If",
          @if = new { condition = new { type = "parameter", name = "batch", @operator = "equals", value = 1 } },
          body = new[] { WaitStep("in-if") }
        },
        new {
          stepId = "loop",
          stepType = "Loop",
          loop = new { loopType = "count", count = 2 },
          body = new object[] {
            new {
              stepId = "brk",
              stepType = "Break",
              breakCondition = new { type = "parameter", name = "batch", @operator = "equals", value = 2 }
            }
          }
        }
      }
    }).ConfigureAwait(false);
    var createBody = await create.Content.ReadAsStringAsync().ConfigureAwait(false);
    create.StatusCode.Should().Be(HttpStatusCode.Created, createBody);
    var sequenceId = JsonDocument.Parse(createBody).RootElement.GetProperty("id").GetString()!;

    await app.Services.GetRequiredService<ISequenceExecutionService>()
      .ExecuteAsync(sequenceId, sessionId: null, parentContext: null).ConfigureAwait(false);

    var page = await app.Services.GetRequiredService<IExecutionLogService>()
      .QueryAsync(new ExecutionLogQuery { ObjectType = "sequence", ObjectId = sequenceId, PageSize = 100 })
      .ConfigureAwait(false);
    var entryId = page.Items.Should().ContainSingle().Subject.Id;

    // Detail
    var detail = await client.GetFromJsonAsync<JsonElement>(new Uri($"/api/execution-logs/{entryId}", UriKind.Relative)).ConfigureAwait(false);
    var items = detail.GetProperty("stepOutcomes").EnumerateArray().ToList();
    AssertTraces(items.Where(i => i.GetProperty("stepId").GetString() == "check").ToList(), "check", expectedResult: true);
    AssertTraces(items.Where(i => i.GetProperty("stepId").GetString() == "brk").ToList(), "brk", expectedResult: false);

    // Subtree
    var subtree = await client.GetFromJsonAsync<JsonElement>(new Uri($"/api/execution-logs/{entryId}/subtree", UriKind.Relative)).ConfigureAwait(false);
    var nodes = Descendants(subtree.GetProperty("root")).ToList();
    AssertTraces(nodes.Where(n => StepIdOf(n) == "check").ToList(), "check", expectedResult: true);
    AssertTraces(nodes.Where(n => StepIdOf(n) == "brk").ToList(), "brk", expectedResult: false);
  }

  private static void AssertTraces(List<JsonElement> items, string stepId, bool expectedResult) {
    items.Should().NotBeEmpty($"the log has records of step '{stepId}'");
    foreach (var item in items) {
      var trace = item.GetProperty("conditionTrace");
      trace.GetProperty("selectedBranch").GetString().Should().Be(expectedResult ? "true" : "false");
      var operands = trace.GetProperty("operandResults");
      operands.GetArrayLength().Should().Be(1);
      operands[0].GetProperty("operandType").GetString().Should().Be("parameter");
      operands[0].GetProperty("targetRef").GetString().Should().Be("batch");
      operands[0].GetProperty("result").GetBoolean().Should().Be(expectedResult);
    }
  }
}

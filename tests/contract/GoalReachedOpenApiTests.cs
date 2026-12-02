using System;
using System.Linq;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

#pragma warning disable CA2007

namespace GameBot.ContractTests;

/// <summary>Feature 214: the published OpenAPI document describes the goal-reached step and the new run value.</summary>
public sealed class GoalReachedOpenApiTests {
  private static async Task<JsonElement> ReadDocumentAsync() {
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", "true");
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    using var app = new WebApplicationFactory<Program>();
    var client = app.CreateClient();
    var response = await client.GetAsync(new Uri("/swagger/v1/swagger.json", UriKind.Relative));
    response.EnsureSuccessStatusCode();
    using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    return document.RootElement.Clone();
  }

  private static JsonElement Schema(JsonElement document, string name)
    => document.GetProperty("components").GetProperty("schemas").GetProperty(name);

  [Fact]
  public async Task TheActionTypeListHasGoalReachedWithItsText() {
    var document = await ReadDocumentAsync();

    var schema = Schema(document, "PrimitiveAction");
    var values = schema.GetProperty("properties").GetProperty("type").GetProperty("enum").EnumerateArray().Select(v => v.GetString()).ToArray();
    values.Should().Contain("goal-reached");

    var payload = schema.GetProperty("properties").GetProperty("payload").GetProperty("description").GetString()!;
    payload.Should().Contain("goal-reached:");
    payload.Should().Contain("1000 characters");
    payload.Should().Contain("placeholder");
    payload.Should().Contain("ends the run");
  }

  [Fact]
  public async Task TheLastRunStatusTextAndValuesNameGoalReached() {
    var document = await ReadDocumentAsync();

    var status = Schema(document, "LastRunConditionContract").GetProperty("properties").GetProperty("status");
    status.GetProperty("description").GetString().Should().Contain("success, failure, cancelled or goalReached (not case-sensitive)");
    status.GetProperty("enum").EnumerateArray().Select(v => v.GetString()).Should().Contain("goalReached");
  }

  [Fact]
  public async Task TheQueueSequenceStatisticsSchemaHasTheGoalFields() {
    var document = await ReadDocumentAsync();

    var properties = Schema(document, "QueueSequenceStatsResponse").GetProperty("properties");
    properties.TryGetProperty("goalReachedCount", out _).Should().BeTrue();
    properties.TryGetProperty("lastGoalReachedAt", out _).Should().BeTrue();
    properties.TryGetProperty("lastGoalMessage", out _).Should().BeTrue();
    properties.GetProperty("lastRunStatus").GetProperty("enum").EnumerateArray().Select(v => v.GetString()).Should().Contain("goalReached");
  }
}

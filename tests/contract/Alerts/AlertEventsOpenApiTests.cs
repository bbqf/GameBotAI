using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace GameBot.ContractTests.Alerts;

/// <summary>Feature 215: the OpenAPI document describes GET /api/alerts/events.</summary>
public sealed class AlertEventsOpenApiTests {
  private static readonly string[] ParameterNames = [
    "sortBy", "sortDirection", "filterTime", "filterStatus", "filterQueue", "filterSequence", "filterText", "q", "page", "pageSize", "tzOffsetMinutes"
  ];

  private static readonly string[] StatusKeys = [
    "success", "failure", "cancelled", "recovered", "goalReached", "notLive", "liveAgain", "recoveryFailed", "message"
  ];

  private static async Task<JsonDocument> ReadDocumentAsync() {
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", "true");
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    using var app = new WebApplicationFactory<Program>();
    var client = app.CreateClient();
    var response = await client.GetAsync(new Uri("/swagger/v1/swagger.json", UriKind.Relative)).ConfigureAwait(false);
    response.EnsureSuccessStatusCode();
    return JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
  }

  [Fact]
  public async Task TheOperationHasTheNameTheTagAndTheElevenParameters() {
    using var document = await ReadDocumentAsync().ConfigureAwait(false);

    var operation = document.RootElement.GetProperty("paths").GetProperty("/api/alerts/events").GetProperty("get");
    operation.GetProperty("operationId").GetString().Should().Be("ListAlertEvents");
    operation.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).Should().Contain("Alerts");
    var names = operation.GetProperty("parameters").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ToList();
    names.Should().BeEquivalentTo(ParameterNames);
    operation.GetProperty("parameters").EnumerateArray().Select(p => p.TryGetProperty("description", out var d) ? d.GetString() : null)
      .Should().OnlyContain(d => !string.IsNullOrEmpty(d));
  }

  [Fact]
  public async Task TheDeleteOperationHasTheNameTheTagAndAnExample() {
    using var document = await ReadDocumentAsync().ConfigureAwait(false);

    var operation = document.RootElement.GetProperty("paths").GetProperty("/api/alerts/events").GetProperty("delete");
    operation.GetProperty("operationId").GetString().Should().Be("ClearAlertEvents");
    operation.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).Should().Contain("Alerts");
    operation.GetProperty("summary").GetString().Should().NotBeNullOrEmpty();
    operation.GetProperty("responses").GetProperty("200").GetProperty("content").GetProperty("application/json")
      .GetProperty("example").GetProperty("removed").GetInt32().Should().Be(132);
  }

  [Fact]
  public async Task TheStatusFieldHasTheEnumOfTheNineKeys() {
    using var document = await ReadDocumentAsync().ConfigureAwait(false);

    var schema = document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("AlertEventDto");
    var status = schema.GetProperty("properties").GetProperty("status");
    status.GetProperty("enum").EnumerateArray().Select(v => v.GetString()).Should().BeEquivalentTo(StatusKeys);
    status.TryGetProperty("description", out _).Should().BeTrue();
  }
}

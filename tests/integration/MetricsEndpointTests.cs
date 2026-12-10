using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace GameBot.IntegrationTests;

public class MetricsEndpointTests {
  public MetricsEndpointTests() {
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    TestEnvironment.PrepareCleanDataDir();
  }

  [Fact]
  public async Task MetricsEndpointReturnsSnapshot() {
    using var app = new WebApplicationFactory<Program>();
    var client = app.CreateClient();
    client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");

    var resp = await client.GetAsync(new Uri("/api/metrics/triggers", UriKind.Relative)).ConfigureAwait(true);
    resp.StatusCode.Should().Be(HttpStatusCode.OK);

    var json = await resp.Content.ReadFromJsonAsync<Dictionary<string, long>>().ConfigureAwait(true);
    json.Should().NotBeNull();
    json!.Should().ContainKey("evaluations");
    json!.Should().ContainKey("skippedNoSessions");
    json!.Should().ContainKey("overlapSkipped");
    json!.Should().ContainKey("lastCycleDurationMs");
  }

  [Fact]
  public async Task MemoryEndpointReturnsAllFieldsToASignedInClient() {
    using var app = new WebApplicationFactory<Program>();
    var client = app.CreateClient();
    client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");

    var resp = await client.GetAsync(new Uri("/api/metrics/memory", UriKind.Relative)).ConfigureAwait(true);
    resp.StatusCode.Should().Be(HttpStatusCode.OK);

    using var doc = System.Text.Json.JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(true));
    var root = doc.RootElement;
    root.GetProperty("privateMemoryBytes").GetInt64().Should().BePositive();
    root.GetProperty("workingSetBytes").GetInt64().Should().BePositive();
    root.GetProperty("managedHeapBytes").GetInt64().Should().BeGreaterThanOrEqualTo(0);
    root.GetProperty("gcMode").GetString().Should().BeOneOf("workstation", "server");
    root.GetProperty("executionLogSummaryCount").GetInt32().Should().BeGreaterThanOrEqualTo(0);
    root.GetProperty("standardLogEntryCount").GetInt32().Should().BeGreaterThanOrEqualTo(0);
    root.GetProperty("activeCaptureLoops").GetInt32().Should().BeGreaterThanOrEqualTo(0);
    root.GetProperty("pausedCaptureLoops").GetInt32().Should().BeGreaterThanOrEqualTo(0);
    root.GetProperty("capturedAtUtc").GetDateTimeOffset().Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
  }

  [Fact]
  public async Task MemoryEndpointRequiresAuthWhenTokenConfigured() {
    using var app = new WebApplicationFactory<Program>();
    using var client = app.CreateClient();

    var resp = await client.GetAsync(new Uri("/api/metrics/memory", UriKind.Relative)).ConfigureAwait(true);

    resp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
  }

  [Fact]
  public async Task HealthEndpointDoesNotShowMemoryValues() {
    using var app = new WebApplicationFactory<Program>();
    using var client = app.CreateClient();

    var resp = await client.GetAsync(new Uri("/health", UriKind.Relative)).ConfigureAwait(true);
    var body = await resp.Content.ReadAsStringAsync().ConfigureAwait(true);

    resp.StatusCode.Should().Be(HttpStatusCode.OK);
    body.Should().NotContain("privateMemoryBytes");
  }
}

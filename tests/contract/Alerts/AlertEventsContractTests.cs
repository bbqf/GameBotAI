using System.Net;
using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Alerts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameBot.ContractTests.Alerts;

/// <summary>Feature 215: the contract of GET /api/alerts/events.</summary>
public sealed class AlertEventsContractTests : IDisposable {
  private readonly string? _prevUseAdb;
  private readonly string? _prevDynPort;
  private readonly string? _prevToken;
  private readonly string? _prevDataDir;
  private readonly string? _prevRoot;
  private readonly string _dataDir = Path.Combine(Path.GetTempPath(), "GameBot.ContractTests", Guid.NewGuid().ToString("N"));

  public AlertEventsContractTests() {
    _prevUseAdb = Environment.GetEnvironmentVariable("GAMEBOT_USE_ADB");
    _prevDynPort = Environment.GetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT");
    _prevToken = Environment.GetEnvironmentVariable("GAMEBOT_AUTH_TOKEN");
    _prevDataDir = Environment.GetEnvironmentVariable("GAMEBOT_DATA_DIR");
    _prevRoot = Environment.GetEnvironmentVariable("Service__Storage__Root");
    Directory.CreateDirectory(_dataDir);
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", "true");
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    Environment.SetEnvironmentVariable("GAMEBOT_DATA_DIR", _dataDir);
    Environment.SetEnvironmentVariable("Service__Storage__Root", _dataDir);
  }

  public void Dispose() {
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", _prevUseAdb);
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", _prevDynPort);
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", _prevToken);
    Environment.SetEnvironmentVariable("GAMEBOT_DATA_DIR", _prevDataDir);
    Environment.SetEnvironmentVariable("Service__Storage__Root", _prevRoot);
    try {
      Directory.Delete(_dataDir, true);
    }
    catch (IOException) {
      // A temp folder that stays is not a test failure.
    }

    GC.SuppressFinalize(this);
  }

  private static HttpClient Client(WebApplicationFactory<Program> app, bool signedIn = true) {
    var client = app.CreateClient();
    if (signedIn) client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");
    return client;
  }

  private static async Task<JsonDocument> GetJsonAsync(HttpClient client, string url) {
    var response = await client.GetAsync(new Uri(url, UriKind.Relative)).ConfigureAwait(false);
    return JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
  }

  [Fact]
  public async Task WithNoSignInTheAnswerIs401() {
    using var app = new WebApplicationFactory<Program>();

    var response = await Client(app, signedIn: false).GetAsync(new Uri("/api/alerts/events", UriKind.Relative)).ConfigureAwait(false);

    response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
  }

  [Fact]
  public async Task DeleteWithNoSignInIs401() {
    using var app = new WebApplicationFactory<Program>();

    var response = await Client(app, signedIn: false).DeleteAsync(new Uri("/api/alerts/events", UriKind.Relative)).ConfigureAwait(false);

    response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
  }

  [Fact]
  public async Task DeleteRemovesAllEventsAndGivesTheCount() {
    using var app = new WebApplicationFactory<Program>();
    var store = app.Services.GetRequiredService<IAlertEventStore>();
    await store.ClearAsync(CancellationToken.None).ConfigureAwait(false);
    var at = DateTimeOffset.UtcNow.AddSeconds(1);
    store.Append(AlertEvent.Create(at, AlertEventKinds.Run, AlertEventStatuses.Success, "q1", "Farm A", "s1", "Daily", null));
    store.Append(AlertEvent.Create(at.AddMilliseconds(1), AlertEventKinds.Run, AlertEventStatuses.Failure, "q1", "Farm A", "s1", "Daily", null));
    await Task.Delay(TimeSpan.FromSeconds(1.1)).ConfigureAwait(false);
    var client = Client(app);

    var response = await client.DeleteAsync(new Uri("/api/alerts/events", UriKind.Relative)).ConfigureAwait(false);

    response.StatusCode.Should().Be(HttpStatusCode.OK);
    using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    body.RootElement.GetProperty("removed").GetInt32().Should().Be(2);
    using var list = await GetJsonAsync(client, "/api/alerts/events").ConfigureAwait(false);
    list.RootElement.GetProperty("total").GetInt32().Should().Be(0);
  }

  [Fact]
  public async Task TheAnswerHasTheShapeOfTheContract() {
    using var app = new WebApplicationFactory<Program>();
    var store = app.Services.GetRequiredService<IAlertEventStore>();
    store.Append(AlertEvent.Create(new DateTimeOffset(2026, 12, 2, 13, 45, 10, TimeSpan.Zero), AlertEventKinds.Run,
      AlertEventStatuses.GoalReached, "q1", "Farm A", "s1", "Daily quest", "Level 40 reached"));
    store.Append(AlertEvent.Create(new DateTimeOffset(2026, 12, 2, 13, 50, 0, TimeSpan.Zero), AlertEventKinds.Device,
      AlertEventStatuses.NotLive, "q1", null, null, null, "unknown"));
    store.Append(AlertEvent.Create(new DateTimeOffset(2026, 12, 2, 13, 40, 0, TimeSpan.Zero), AlertEventKinds.Notify,
      AlertEventStatuses.Message, null, null, null, null, null));

    using var doc = await GetJsonAsync(Client(app), "/api/alerts/events?tzOffsetMinutes=60").ConfigureAwait(false);

    var root = doc.RootElement;
    root.GetProperty("total").GetInt32().Should().BeGreaterThanOrEqualTo(3);
    root.GetProperty("page").GetInt32().Should().Be(1);
    root.GetProperty("pageSize").GetInt32().Should().Be(25);
    var items = root.GetProperty("items").EnumerateArray().ToList();
    var goal = items.Single(i => i.GetProperty("status").GetString() == "goalReached");
    goal.GetProperty("id").GetString().Should().NotBeNullOrEmpty();
    goal.GetProperty("occurredAtUtc").GetDateTimeOffset().Should().Be(new DateTimeOffset(2026, 12, 2, 13, 45, 10, TimeSpan.Zero));
    goal.GetProperty("timeText").GetString().Should().Be("2026-12-02 14:45:10");
    goal.GetProperty("kind").GetString().Should().Be("run");
    goal.GetProperty("statusText").GetString().Should().Be("Goal reached");
    goal.GetProperty("queueId").GetString().Should().Be("q1");
    goal.GetProperty("queueLabel").GetString().Should().Be("Farm A");
    goal.GetProperty("sequenceId").GetString().Should().Be("s1");
    goal.GetProperty("sequenceLabel").GetString().Should().Be("Daily quest");
    goal.GetProperty("text").GetString().Should().Be("Level 40 reached");

    var device = items.Single(i => i.GetProperty("status").GetString() == "notLive");
    device.TryGetProperty("sequenceId", out _).Should().BeFalse();
    device.GetProperty("sequenceLabel").GetString().Should().BeEmpty();
    device.GetProperty("queueLabel").GetString().Should().Be("q1");

    var message = items.Single(i => i.GetProperty("status").GetString() == "message");
    message.TryGetProperty("queueId", out _).Should().BeFalse();
    message.TryGetProperty("text", out _).Should().BeFalse();
    message.GetProperty("queueLabel").GetString().Should().BeEmpty();
  }

  [Theory]
  [InlineData("sortBy=bogus", "The value of sortBy is not valid.", "Use time, status, queue, sequence, or text.")]
  [InlineData("sortDirection=up", "The value of sortDirection is not valid.", "Use asc or desc.")]
  [InlineData("page=0", "The value of page is not valid.", "Use a number of 1 or more.")]
  [InlineData("pageSize=0", "The value of pageSize is not valid.", "Use a number from 1 to 100.")]
  [InlineData("pageSize=101", "The value of pageSize is not valid.", "Use a number from 1 to 100.")]
  [InlineData("tzOffsetMinutes=841", "The value of tzOffsetMinutes is not valid.", "Use a number from -840 to 840.")]
  [InlineData("tzOffsetMinutes=-841", "The value of tzOffsetMinutes is not valid.", "Use a number from -840 to 840.")]
  public async Task ABadQueryValueGives400WithTheContractTexts(string query, string message, string hint) {
    using var app = new WebApplicationFactory<Program>();
    var response = await Client(app).GetAsync(new Uri("/api/alerts/events?" + query, UriKind.Relative)).ConfigureAwait(false);

    response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    var error = doc.RootElement.GetProperty("error");
    error.GetProperty("code").GetString().Should().Be("invalid_query");
    error.GetProperty("message").GetString().Should().Be(message);
    error.GetProperty("hint").GetString().Should().Be(hint);
  }

  [Theory]
  [InlineData("filterTime")]
  [InlineData("filterStatus")]
  [InlineData("filterQueue")]
  [InlineData("filterSequence")]
  [InlineData("filterText")]
  [InlineData("q")]
  public async Task AFilterOfMoreThan200CharactersGives400(string name) {
    using var app = new WebApplicationFactory<Program>();
    var response = await Client(app).GetAsync(new Uri($"/api/alerts/events?{name}={new string('a', 201)}", UriKind.Relative)).ConfigureAwait(false);

    response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    var error = doc.RootElement.GetProperty("error");
    error.GetProperty("code").GetString().Should().Be("invalid_query");
    error.GetProperty("message").GetString().Should().Be("A filter has more than 200 characters.");
    error.GetProperty("hint").GetString().Should().Be("Use a shorter filter.");
  }

  [Fact]
  public async Task AFilterAndASortGive200WithTheMatchingRowsInOrder() {
    using var app = new WebApplicationFactory<Program>();
    var store = app.Services.GetRequiredService<IAlertEventStore>();
    var now = DateTimeOffset.UtcNow;
    store.Append(AlertEvent.Create(now.AddMinutes(-3), AlertEventKinds.Run, AlertEventStatuses.Success, "qa", "Zz Farm A", "s1", "Daily", null));
    store.Append(AlertEvent.Create(now.AddMinutes(-2), AlertEventKinds.Run, AlertEventStatuses.Success, "qb", "Aa Farm B", "s1", "Daily", null));
    store.Append(AlertEvent.Create(now.AddMinutes(-1), AlertEventKinds.Run, AlertEventStatuses.Success, "qc", "Other", "s1", "Daily", null));

    using var doc = await GetJsonAsync(Client(app), "/api/alerts/events?filterQueue=farm&sortBy=queue&sortDirection=asc").ConfigureAwait(false);

    doc.RootElement.GetProperty("total").GetInt32().Should().Be(2);
    doc.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("queueLabel").GetString())
      .Should().Equal("Aa Farm B", "Zz Farm A");
  }
}

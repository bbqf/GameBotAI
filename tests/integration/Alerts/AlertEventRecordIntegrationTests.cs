using System.Net.Http.Headers;
using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Notifications;
using GameBot.IntegrationTests.Notifications;
using GameBot.UnitTests.Notifications;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

#pragma warning disable CA2007, CA1861, CA1707, CA2000

namespace GameBot.IntegrationTests.Alerts;

/// <summary>Feature 215: the alert event table gets the events of the real worker, also with no target.</summary>
[Collection("ConfigIsolation")]
public sealed class AlertEventRecordIntegrationTests {
  private readonly string _dataDir;

  public AlertEventRecordIntegrationTests() {
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    _dataDir = TestEnvironment.PrepareCleanDataDir();
  }

  private static HttpClient Client(WebApplicationFactory<Program> app) {
    var client = app.CreateClient();
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "test-token");
    return client;
  }

  private static async Task<List<JsonElement>> ListAsync(HttpClient client) {
    var response = await client.GetAsync(new Uri("/api/alerts/events", UriKind.Relative));
    response.EnsureSuccessStatusCode();
    using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    return doc.RootElement.GetProperty("items").EnumerateArray().Select(i => i.Clone()).ToList();
  }

  private static async Task RunFailureThenRecoveryAsync(IServiceProvider services, string queueId, string sequenceId) {
    await NotificationIntegrationHelpers.SeedQueueAsync(services, queueId, NotificationLevel.Failure, sequenceId);
    await NotificationIntegrationHelpers.RunToCompletionAsync(services, queueId);
    await NotificationIntegrationHelpers.SeedSequenceAsync(services, sequenceId, stepCount: 1);
    await NotificationIntegrationHelpers.RunToCompletionAsync(services, queueId);
  }

  [Fact]
  public async Task WithNoTargetAFailureAndARecoveryGiveTwoRowsNewestFirst() {
    using var app = NotificationIntegrationHelpers.HostWithChannel(new RecordingChannel());
    var client = Client(app);

    await RunFailureThenRecoveryAsync(app.Services, "q-alert", "s-alert");
    List<JsonElement> rows = [];
    await NotificationIntegrationHelpers.WaitForAsync(() => {
      rows = ListAsync(client).GetAwaiter().GetResult();
      return rows.Count >= 2;
    });

    rows.Select(r => r.GetProperty("status").GetString()).Should().Equal("recovered", "failure");
    rows[1].GetProperty("queueLabel").GetString().Should().Be("Q-q-alert");
  }

  [Fact]
  public async Task TheRowTextsAgreeWithTheSentTelegramText() {
    var channel = new RecordingChannel();
    using var app = NotificationIntegrationHelpers.HostWithChannel(channel);
    var client = Client(app);
    NotificationIntegrationHelpers.AddTarget(app.Services);
    await NotificationIntegrationHelpers.SeedQueueAsync(app.Services, "q-same", NotificationLevel.Failure, "s-absent");

    await NotificationIntegrationHelpers.RunToCompletionAsync(app.Services, "q-same");
    await NotificationIntegrationHelpers.WaitForAsync(() => channel.Calls >= 1);

    var row = (await ListAsync(client)).Should().ContainSingle().Subject;
    var telegram = channel.Sent.Should().ContainSingle().Subject.Text;
    telegram.Should().Be($"{row.GetProperty("queueLabel").GetString()} : {row.GetProperty("sequenceLabel").GetString()} : \U0001F534 {row.GetProperty("status").GetString()}");
  }

  [Fact]
  public async Task TheRowsStayAfterARestartOfTheHost() {
    using (var first = NotificationIntegrationHelpers.HostWithChannel(new RecordingChannel())) {
      _ = first.CreateClient();
      await NotificationIntegrationHelpers.SeedQueueAsync(first.Services, "q-keep", NotificationLevel.Failure, "s-absent");
      await NotificationIntegrationHelpers.RunToCompletionAsync(first.Services, "q-keep");
      var folder = Path.Combine(_dataDir, "alert-events");
      await NotificationIntegrationHelpers.WaitForAsync(() => Directory.Exists(folder) && Directory.GetFiles(folder, "*.jsonl").Length > 0
        && Directory.GetFiles(folder, "*.jsonl").All(f => new FileInfo(f).Length > 0));
    }

    using var second = NotificationIntegrationHelpers.HostWithChannel(new RecordingChannel());
    var rows = await ListAsync(Client(second));

    rows.Should().ContainSingle().Which.GetProperty("status").GetString().Should().Be("failure");
  }
}

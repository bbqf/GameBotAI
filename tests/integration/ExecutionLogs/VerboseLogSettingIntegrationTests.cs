using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Commands;
using GameBot.Domain.Queues;
using GameBot.Domain.QueueTemplates;
using GameBot.Service.Services.QueueExecution;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

#pragma warning disable CA2007, CA2000

namespace GameBot.IntegrationTests.ExecutionLogs;

/// <summary>Feature 228: the verbose log setting stops the verbose entries and keeps the standard log.</summary>
[Collection("ConfigIsolation")]
public sealed class VerboseLogSettingIntegrationTests : IDisposable {
  private readonly string? _prevUseAdb;
  private readonly string? _prevAuthToken;
  private readonly string? _prevDefault;
  private readonly string _dataDir;

  public VerboseLogSettingIntegrationTests() {
    _prevUseAdb = Environment.GetEnvironmentVariable("GAMEBOT_USE_ADB");
    _prevAuthToken = Environment.GetEnvironmentVariable("GAMEBOT_AUTH_TOKEN");
    _prevDefault = Environment.GetEnvironmentVariable("Service__ExecutionLogs__VerboseDefault");
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    _dataDir = TestEnvironment.PrepareCleanDataDir();
  }

  public void Dispose() {
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", _prevUseAdb);
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", _prevAuthToken);
    Environment.SetEnvironmentVariable("Service__ExecutionLogs__VerboseDefault", _prevDefault);
    GC.SuppressFinalize(this);
  }

  private static CommandSequence OkSequence(string id, string name) {
    var sequence = new CommandSequence { Id = id, Name = name };
    sequence.SetSteps(new[] {
      new SequenceStep { Order = 0, StepId = "marker", StepType = SequenceStepType.Action, WaitForImage = new WaitForImageConfig { TimeoutMs = 0 } }
    });
    return sequence;
  }

  private static HttpClient NewClient(WebApplicationFactory<Program> app) {
    var client = app.CreateClient();
    client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");
    return client;
  }

  private void WriteSettingFile(bool verboseEnabled) {
    Directory.CreateDirectory(Path.Combine(_dataDir, "config"));
    File.WriteAllText(
      Path.Combine(_dataDir, "config", "execution-log-settings.json"),
      verboseEnabled ? "{\"verboseEnabled\": true}" : "{\"verboseEnabled\": false}");
  }

  private int VerboseFileCount() {
    var dir = Path.Combine(_dataDir, "execution-logs");
    return Directory.Exists(dir) ? Directory.GetFiles(dir, "*.json").Length : 0;
  }

  [Fact]
  public async Task WithTheSettingOffADirectRunWritesAStandardEntryAndNoVerboseFile() {
    WriteSettingFile(false);
    using var app = new WebApplicationFactory<Program>();
    var client = NewClient(app);
    await app.Services.GetRequiredService<ISequenceRepository>().CreateAsync(OkSequence("seq-off", "Off sequence")).ConfigureAwait(false);

    (await client.PostAsJsonAsync(new Uri("/api/sequences/seq-off/execute", UriKind.Relative), new { }).ConfigureAwait(false)).EnsureSuccessStatusCode();

    var standard = await client.GetFromJsonAsync<JsonElement>(new Uri("/api/execution-logs/standard", UriKind.Relative)).ConfigureAwait(false);
    var item = standard.GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;
    item.GetProperty("hasVerboseEntry").GetBoolean().Should().BeFalse();
    VerboseFileCount().Should().Be(0);
  }

  [Fact]
  public async Task SettingTheValueToTrueWritesVerboseEntriesForNewRunsAndTheValueSurvivesARestart() {
    WriteSettingFile(false);
    using (var app = new WebApplicationFactory<Program>()) {
      var client = NewClient(app);
      await app.Services.GetRequiredService<ISequenceRepository>().CreateAsync(OkSequence("seq-on", "On sequence")).ConfigureAwait(false);

      var put = await client.PutAsJsonAsync(new Uri("/api/execution-logs/settings", UriKind.Relative), new { verboseEnabled = true }).ConfigureAwait(false);
      put.EnsureSuccessStatusCode();
      (await client.PostAsJsonAsync(new Uri("/api/sequences/seq-on/execute", UriKind.Relative), new { }).ConfigureAwait(false)).EnsureSuccessStatusCode();

      VerboseFileCount().Should().BeGreaterThan(0);
      var standard = await client.GetFromJsonAsync<JsonElement>(new Uri("/api/execution-logs/standard", UriKind.Relative)).ConfigureAwait(false);
      standard.GetProperty("items")[0].GetProperty("hasVerboseEntry").GetBoolean().Should().BeTrue();
    }

    using var second = new WebApplicationFactory<Program>();
    var secondClient = NewClient(second);
    var settings = await secondClient.GetFromJsonAsync<JsonElement>(new Uri("/api/execution-logs/settings", UriKind.Relative)).ConfigureAwait(false);
    settings.GetProperty("verboseEnabled").GetBoolean().Should().BeTrue();
  }

  [Fact]
  public async Task AQueueRunThatEndsWithTheSettingOffGivesTheMonitorLastOutcome() {
    WriteSettingFile(false);
    using var app = new WebApplicationFactory<Program>();
    var client = NewClient(app);
    var services = app.Services;
    await services.GetRequiredService<ISequenceRepository>().CreateAsync(OkSequence("seq-mon", "Monitor sequence")).ConfigureAwait(false);
    var template = new QueueTemplate { Id = "tpl-mon", Name = "T-mon" };
    template.Entries.Add(new QueueTemplateEntry { EntryId = "e-mon", SequenceId = "seq-mon", ScheduleType = ScheduleType.OncePerRun });
    await services.GetRequiredService<IQueueTemplateRepository>().CreateAsync(template).ConfigureAwait(false);
    await services.GetRequiredService<IQueueRepository>().CreateAsync(new ExecutionQueue {
      Id = "q-mon", Name = "Q-mon", EmulatorSerial = "emu-offline", CycleExecution = false, LinkedTemplateId = template.Id
    }).ConfigureAwait(false);

    var engine = services.GetRequiredService<IQueueExecutionService>();
    (await engine.StartAsync("q-mon").ConfigureAwait(false)).Should().Be(QueueStartOutcome.Started);

    JsonElement monitor = default;
    var sw = Stopwatch.StartNew();
    while (sw.ElapsedMilliseconds < 10000) {
      monitor = await client.GetFromJsonAsync<JsonElement>(new Uri("/api/queues/q-mon/monitor", UriKind.Relative)).ConfigureAwait(false);
      if (!monitor.GetProperty("running").GetBoolean() && monitor.TryGetProperty("lastOutcome", out var last) && last.ValueKind == JsonValueKind.Object) break;
      await Task.Delay(100).ConfigureAwait(false);
    }

    monitor.GetProperty("running").GetBoolean().Should().BeFalse();
    monitor.GetProperty("lastOutcome").ValueKind.Should().Be(JsonValueKind.Object);
    VerboseFileCount().Should().Be(0);
  }

  [Fact]
  public async Task AHostWithNoSettingFileUsesTheDefaultFromTheConfiguration() {
    Environment.SetEnvironmentVariable("Service__ExecutionLogs__VerboseDefault", "false");
    using var app = new WebApplicationFactory<Program>();
    var client = NewClient(app);

    var settings = await client.GetFromJsonAsync<JsonElement>(new Uri("/api/execution-logs/settings", UriKind.Relative)).ConfigureAwait(false);

    settings.GetProperty("verboseEnabled").GetBoolean().Should().BeFalse();
  }
}

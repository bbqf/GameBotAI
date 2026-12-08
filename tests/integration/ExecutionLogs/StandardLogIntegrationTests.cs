using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Commands;
using GameBot.Domain.Queues;
using GameBot.Domain.QueueTemplates;
using GameBot.Service.Services.QueueExecution;
using GameBot.Service.Services.SequenceExecution;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

#pragma warning disable CA2007, CA2000

namespace GameBot.IntegrationTests.ExecutionLogs;

/// <summary>Feature 228: the standard log has one entry for each sequence run.</summary>
[Collection("ConfigIsolation")]
public sealed class StandardLogIntegrationTests : IDisposable {
  private readonly string? _prevUseAdb;
  private readonly string? _prevAuthToken;

  public StandardLogIntegrationTests() {
    _prevUseAdb = Environment.GetEnvironmentVariable("GAMEBOT_USE_ADB");
    _prevAuthToken = Environment.GetEnvironmentVariable("GAMEBOT_AUTH_TOKEN");
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    TestEnvironment.PrepareCleanDataDir();
  }

  public void Dispose() {
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", _prevUseAdb);
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", _prevAuthToken);
    GC.SuppressFinalize(this);
  }

  // A wait step with no target and a zero timeout. It needs no device and ends with success.
  private static CommandSequence OkSequence(string id, string name) {
    var sequence = new CommandSequence { Id = id, Name = name };
    sequence.SetSteps(new[] {
      new SequenceStep { Order = 0, StepId = "marker", StepType = SequenceStepType.Action, WaitForImage = new WaitForImageConfig { TimeoutMs = 0 } }
    });
    return sequence;
  }

  // A command step whose command does not exist. The run ends with a failure and a reason.
  private static CommandSequence BadSequence(string id, string name) {
    var sequence = new CommandSequence { Id = id, Name = name };
    sequence.SetSteps(new[] {
      new SequenceStep { Order = 0, StepId = "bad", StepType = SequenceStepType.Command, CommandId = "no-such-command" }
    });
    return sequence;
  }

  private static HttpClient NewClient(WebApplicationFactory<Program> app) {
    var client = app.CreateClient();
    client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");
    return client;
  }

  private static async Task<List<JsonElement>> ReadStandardAsync(HttpClient client, string query = "") {
    var json = await client.GetFromJsonAsync<JsonElement>(new Uri("/api/execution-logs/standard" + query, UriKind.Relative)).ConfigureAwait(false);
    return json.GetProperty("items").EnumerateArray().Select(e => e.Clone()).ToList();
  }

  private static async Task<List<JsonElement>> WaitForFinishedAsync(HttpClient client, int count) {
    var sw = Stopwatch.StartNew();
    List<JsonElement> items;
    do {
      items = await ReadStandardAsync(client).ConfigureAwait(false);
      if (items.Count(i => i.GetProperty("result").GetString() != "running") >= count) break;
      await Task.Delay(50).ConfigureAwait(false);
    } while (sw.ElapsedMilliseconds < 10000);
    return items;
  }

  [Fact]
  public async Task AQueueRunGivesOneEntryForEachSequenceUnderTheQueueWithTheErrorMessage() {
    using var app = new WebApplicationFactory<Program>();
    var client = NewClient(app);
    var services = app.Services;
    var sequences = services.GetRequiredService<ISequenceRepository>();
    await sequences.CreateAsync(OkSequence("seq-ok", "Ok sequence")).ConfigureAwait(false);
    await sequences.CreateAsync(BadSequence("seq-bad", "Bad sequence")).ConfigureAwait(false);
    await sequences.CreateAsync(OkSequence("seq-far", "Far sequence")).ConfigureAwait(false);

    var template = new QueueTemplate { Id = "tpl-std", Name = "T-std" };
    template.Entries.Add(new QueueTemplateEntry { EntryId = "e-ok", SequenceId = "seq-ok", ScheduleType = ScheduleType.OncePerRun });
    template.Entries.Add(new QueueTemplateEntry { EntryId = "e-bad", SequenceId = "seq-bad", ScheduleType = ScheduleType.OncePerRun });
    template.Entries.Add(new QueueTemplateEntry { EntryId = "e-far", SequenceId = "seq-far", ScheduleType = ScheduleType.Timer, TimerRelativeOffset = TimeSpan.FromHours(1) });
    await services.GetRequiredService<IQueueTemplateRepository>().CreateAsync(template).ConfigureAwait(false);
    await services.GetRequiredService<IQueueRepository>().CreateAsync(new ExecutionQueue {
      Id = "q-std", Name = "Q-std", EmulatorSerial = "emu-offline", CycleExecution = false, LinkedTemplateId = template.Id
    }).ConfigureAwait(false);

    var engine = services.GetRequiredService<IQueueExecutionService>();
    (await engine.StartAsync("q-std").ConfigureAwait(false)).Should().Be(QueueStartOutcome.Started);
    var items = await WaitForFinishedAsync(client, 2).ConfigureAwait(false);
    await engine.StopAsync("q-std").ConfigureAwait(false);

    items.Should().HaveCount(2);
    items.Should().OnlyContain(i => i.GetProperty("queueName").GetString() == "Q-std" && i.GetProperty("queueId").GetString() == "q-std");
    var ok = items.Single(i => i.GetProperty("sequenceName").GetString() == "Ok sequence");
    ok.GetProperty("result").GetString().Should().Be("success");
    ok.GetProperty("endedAtUtc").ValueKind.Should().Be(JsonValueKind.String);
    var bad = items.Single(i => i.GetProperty("sequenceName").GetString() == "Bad sequence");
    bad.GetProperty("result").GetString().Should().Be("failure");
    bad.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
  }

  [Fact]
  public async Task AQueueRunThatEndsGivesAFinishedQueueEntryThatTheListDoesNotShow() {
    using var app = new WebApplicationFactory<Program>();
    var client = NewClient(app);
    var services = app.Services;
    await services.GetRequiredService<ISequenceRepository>().CreateAsync(OkSequence("seq-one", "One")).ConfigureAwait(false);
    var template = new QueueTemplate { Id = "tpl-one", Name = "T-one" };
    template.Entries.Add(new QueueTemplateEntry { EntryId = "e-one", SequenceId = "seq-one", ScheduleType = ScheduleType.OncePerRun });
    await services.GetRequiredService<IQueueTemplateRepository>().CreateAsync(template).ConfigureAwait(false);
    await services.GetRequiredService<IQueueRepository>().CreateAsync(new ExecutionQueue {
      Id = "q-one", Name = "Q-one", EmulatorSerial = "emu-offline", CycleExecution = false, LinkedTemplateId = template.Id
    }).ConfigureAwait(false);

    var engine = services.GetRequiredService<IQueueExecutionService>();
    (await engine.StartAsync("q-one").ConfigureAwait(false)).Should().Be(QueueStartOutcome.Started);
    var items = await WaitForFinishedAsync(client, 1).ConfigureAwait(false);
    await engine.StopAsync("q-one").ConfigureAwait(false);

    items.Should().ContainSingle();
    var log = services.GetRequiredService<GameBot.Service.Services.ExecutionLog.IExecutionLogService>();
    var sw = Stopwatch.StartNew();
    GameBot.Domain.Logging.StandardLogPage queuePage;
    do {
      queuePage = await log.QueryStandardAsync(new GameBot.Domain.Logging.StandardLogQuery { Kind = GameBot.Domain.Logging.StandardLogKinds.Queue, QueueId = "q-one" }).ConfigureAwait(false);
      if (queuePage.Items.Count > 0 && queuePage.Items[0].Result != GameBot.Domain.Logging.StandardLogResults.Running) break;
      await Task.Delay(50).ConfigureAwait(false);
    } while (sw.ElapsedMilliseconds < 10000);
    queuePage.Items.Should().ContainSingle();
    queuePage.Items[0].Result.Should().NotBe(GameBot.Domain.Logging.StandardLogResults.Running);
  }

  [Fact]
  public async Task ADirectRunGivesAnEntryWithNullQueueFields() {
    using var app = new WebApplicationFactory<Program>();
    var client = NewClient(app);
    await app.Services.GetRequiredService<ISequenceRepository>().CreateAsync(OkSequence("seq-direct", "Direct sequence")).ConfigureAwait(false);

    var response = await client.PostAsJsonAsync(new Uri("/api/sequences/seq-direct/execute", UriKind.Relative), new { }).ConfigureAwait(false);
    response.EnsureSuccessStatusCode();

    var items = await ReadStandardAsync(client).ConfigureAwait(false);
    var item = items.Should().ContainSingle().Subject;
    item.GetProperty("queueId").ValueKind.Should().Be(JsonValueKind.Null);
    item.GetProperty("queueName").ValueKind.Should().Be(JsonValueKind.Null);
    item.GetProperty("sequenceName").GetString().Should().Be("Direct sequence");
    item.GetProperty("result").GetString().Should().Be("success");
  }

  [Fact]
  public async Task ARunInProgressShowsRunningAndNoEndTime() {
    using var app = new WebApplicationFactory<Program>();
    var client = NewClient(app);
    var log = app.Services.GetRequiredService<GameBot.Service.Services.ExecutionLog.IExecutionLogService>();

    await log.LogSequenceStartAsync("seq-open", "Open sequence").ConfigureAwait(false);

    var item = (await ReadStandardAsync(client).ConfigureAwait(false)).Should().ContainSingle().Subject;
    item.GetProperty("result").GetString().Should().Be("running");
    item.GetProperty("endedAtUtc").ValueKind.Should().Be(JsonValueKind.Null);
  }

  [Fact]
  public async Task ARenameAfterTheRunDoesNotChangeTheNamesOfTheEntry() {
    using var app = new WebApplicationFactory<Program>();
    var client = NewClient(app);
    var services = app.Services;
    var sequences = services.GetRequiredService<ISequenceRepository>();
    await sequences.CreateAsync(OkSequence("seq-name", "Old sequence name")).ConfigureAwait(false);
    var template = new QueueTemplate { Id = "tpl-name", Name = "T-name" };
    template.Entries.Add(new QueueTemplateEntry { EntryId = "e-name", SequenceId = "seq-name", ScheduleType = ScheduleType.OncePerRun });
    await services.GetRequiredService<IQueueTemplateRepository>().CreateAsync(template).ConfigureAwait(false);
    var queues = services.GetRequiredService<IQueueRepository>();
    await queues.CreateAsync(new ExecutionQueue {
      Id = "q-name", Name = "Old queue name", EmulatorSerial = "emu-offline", CycleExecution = false, LinkedTemplateId = template.Id
    }).ConfigureAwait(false);

    var engine = services.GetRequiredService<IQueueExecutionService>();
    (await engine.StartAsync("q-name").ConfigureAwait(false)).Should().Be(QueueStartOutcome.Started);
    await WaitForFinishedAsync(client, 1).ConfigureAwait(false);
    await engine.StopAsync("q-name").ConfigureAwait(false);

    var queue = (await queues.GetAsync("q-name").ConfigureAwait(false))!;
    queue.Name = "New queue name";
    await queues.UpdateAsync(queue).ConfigureAwait(false);
    var sequence = (await sequences.GetAsync("seq-name").ConfigureAwait(false))!;
    sequence.Name = "New sequence name";
    await sequences.UpdateAsync(sequence).ConfigureAwait(false);

    var item = (await ReadStandardAsync(client).ConfigureAwait(false)).Should().ContainSingle().Subject;
    item.GetProperty("queueName").GetString().Should().Be("Old queue name");
    item.GetProperty("sequenceName").GetString().Should().Be("Old sequence name");
  }
}

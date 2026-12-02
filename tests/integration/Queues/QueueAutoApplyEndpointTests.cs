using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Commands;
using GameBot.Domain.Queues;
using GameBot.Domain.QueueTemplates;
using GameBot.Service.Services.QueueExecution;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

#pragma warning disable CA2000, CA1861

namespace GameBot.IntegrationTests.Queues;

/// <summary>
/// Feature 217: a template save asks for an automatic apply, and the template-diff response shows its state. A real run
/// loop needs a device, so these tests register a hand-built run handle, as the tests of feature 171 do.
/// </summary>
[Collection("ConfigIsolation")]
public sealed class QueueAutoApplyEndpointTests {
  private static readonly DateTimeOffset Start = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

  public QueueAutoApplyEndpointTests() {
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    TestEnvironment.PrepareCleanDataDir();
  }

  private static HttpClient NewClient(WebApplicationFactory<Program> app) {
    var client = app.CreateClient();
    client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");
    return client;
  }

  private static async Task<JsonElement> BodyAsync(HttpResponseMessage resp) =>
    JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(true)).RootElement.Clone();

  private static async Task<JsonElement> SaveAsync(HttpClient client, bool overwrite, params object[] entries) {
    var resp = await client.PostAsJsonAsync(new Uri("/api/queue-templates", UriKind.Relative), new { name = "Auto template", entries, overwrite }).ConfigureAwait(true);
    resp.IsSuccessStatusCode.Should().BeTrue(await resp.Content.ReadAsStringAsync().ConfigureAwait(true));
    return await BodyAsync(resp).ConfigureAwait(true);
  }

  private sealed record Live(string QueueId, QueueRunHandle Handle, List<string> EntryIds);

  private static async Task<Live> StartLiveAsync(WebApplicationFactory<Program> app, HttpClient client) {
    var sequences = app.Services.GetRequiredService<ISequenceRepository>();
    foreach (var id in new[] { "seq-a", "seq-b", "seq-c" }) {
      await sequences.CreateAsync(new CommandSequence { Id = id, Name = "Name-" + id }).ConfigureAwait(true);
    }
    var saved = await SaveAsync(client, false,
      new { sequenceId = "seq-a", scheduleType = "OncePerRun" }, new { sequenceId = "seq-b", scheduleType = "OncePerRun" }).ConfigureAwait(true);
    var templateId = saved.GetProperty("id").GetString()!;
    var created = await client.PostAsJsonAsync(new Uri("/api/queues", UriKind.Relative),
      new { name = "Auto farm", emulatorSerial = "emu-offline", cycleExecution = true }).ConfigureAwait(true);
    var queueId = (await BodyAsync(created).ConfigureAwait(true)).GetProperty("id").GetString()!;
    (await client.PutAsJsonAsync(new Uri($"/api/queues/{queueId}/template", UriKind.Relative), new { templateId }).ConfigureAwait(true))
      .StatusCode.Should().Be(HttpStatusCode.OK);

    var template = (await app.Services.GetRequiredService<IQueueTemplateRepository>().GetAsync(templateId).ConfigureAwait(true))!;
    var handle = new QueueRunHandle { QueueId = queueId, Cts = new CancellationTokenSource() };
    handle.RunStartedAt = Start;
    handle.Schedule = new QueueRunSchedule(QueueRunPlan.Build(template.Entries, 0), Start, cycling: true);
    app.Services.GetRequiredService<IQueueRunRegistry>().TryAdd(queueId, handle).Should().BeTrue();
    var runtime = app.Services.GetRequiredService<IQueueRuntimeStore>();
    runtime.ReplaceEntries(queueId, template.Entries.Select(e => new QueueEntry { EntryId = e.EntryId, SequenceId = e.SequenceId }));
    runtime.SetStatus(queueId, QueueExecutionStatus.Running);
    return new Live(queueId, handle, template.Entries.Select(e => e.EntryId).ToList());
  }

  private static void Stop(WebApplicationFactory<Program> app, Live live) {
    app.Services.GetRequiredService<IQueueRuntimeStore>().SetStatus(live.QueueId, QueueExecutionStatus.Stopped);
    app.Services.GetRequiredService<IQueueRunRegistry>().Remove(live.QueueId, out _);
    live.Handle.Cts.Dispose();
  }

  private static async Task<JsonElement> DiffAsync(HttpClient client, string queueId) {
    var resp = await client.GetAsync(new Uri($"/api/queues/{queueId}/template-diff", UriKind.Relative)).ConfigureAwait(true);
    resp.StatusCode.Should().Be(HttpStatusCode.OK);
    return await BodyAsync(resp).ConfigureAwait(true);
  }

  [Fact]
  public async Task ATemplateSaveSetsTheRequestAndTheDiffShowsIt() {
    using var app = new WebApplicationFactory<Program>();
    var client = NewClient(app);
    var live = await StartLiveAsync(app, client).ConfigureAwait(true);
    try {
      var before = (await DiffAsync(client, live.QueueId).ConfigureAwait(true)).GetProperty("autoApply");
      before.GetProperty("pending").GetBoolean().Should().BeFalse();
      before.GetProperty("requestedAt").ValueKind.Should().Be(JsonValueKind.Null);
      before.GetProperty("sequenceRunning").GetBoolean().Should().BeFalse();
      before.GetProperty("lastResult").ValueKind.Should().Be(JsonValueKind.Null);

      await SaveAsync(client, true,
        new { entryId = live.EntryIds[0], sequenceId = "seq-a", scheduleType = "OncePerRun", enabled = false },
        new { entryId = live.EntryIds[1], sequenceId = "seq-b", scheduleType = "OncePerRun" }).ConfigureAwait(true);
      live.Handle.SetCurrentSequence("seq-a", Start);

      var after = (await DiffAsync(client, live.QueueId).ConfigureAwait(true)).GetProperty("autoApply");
      after.GetProperty("pending").GetBoolean().Should().BeTrue();
      after.GetProperty("requestedAt").ValueKind.Should().Be(JsonValueKind.String);
      after.GetProperty("sequenceRunning").GetBoolean().Should().BeTrue();
    }
    finally { Stop(app, live); }
  }

  [Fact]
  public async Task ASaveWhileTheOperatorPausedAppliesAtOnceAndTheDiffShowsTheResult() {
    using var app = new WebApplicationFactory<Program>();
    var client = NewClient(app);
    var live = await StartLiveAsync(app, client).ConfigureAwait(true);
    try {
      live.Handle.RequestOperatorPause(Start);
      _ = live.Handle.WaitAtOperatorGateAsync(Start, CancellationToken.None);

      await SaveAsync(client, true,
        new { entryId = live.EntryIds[0], sequenceId = "seq-a", scheduleType = "OncePerRun", enabled = false },
        new { entryId = live.EntryIds[1], sequenceId = "seq-b", scheduleType = "OncePerRun" },
        new { sequenceId = "seq-c", scheduleType = "OncePerRun" }).ConfigureAwait(true);

      var diff = await DiffAsync(client, live.QueueId).ConfigureAwait(true);
      diff.GetProperty("differences").GetArrayLength().Should().Be(0);
      var auto = diff.GetProperty("autoApply");
      auto.GetProperty("pending").GetBoolean().Should().BeFalse();
      var last = auto.GetProperty("lastResult");
      last.GetProperty("state").GetString().Should().Be("applied");
      last.GetProperty("appliedCount").GetInt32().Should().Be(2);
      last.GetProperty("errors").GetArrayLength().Should().Be(0);
      live.Handle.OperatorPause.Should().Be(OperatorPauseState.Paused);
      live.Handle.Schedule!.Plan.Version.Should().Be(1);
    }
    finally { Stop(app, live); }
  }

  [Fact]
  public async Task ASaveForAnotherTemplateOrAStoppedQueueSetsNoRequest() {
    using var app = new WebApplicationFactory<Program>();
    var client = NewClient(app);
    var live = await StartLiveAsync(app, client).ConfigureAwait(true);
    try {
      var resp = await client.PostAsJsonAsync(new Uri("/api/queue-templates", UriKind.Relative),
        new { name = "Other template", entries = new object[] { new { sequenceId = "seq-a", scheduleType = "OncePerRun" } }, overwrite = false }).ConfigureAwait(true);
      resp.IsSuccessStatusCode.Should().BeTrue();

      live.Handle.AutoApplyRequested.Should().BeFalse();
    }
    finally { Stop(app, live); }
  }
}

using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Logging;
using GameBot.Service.Hosted;
using GameBot.Service.Services.ExecutionLog;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

#pragma warning disable CA2007, CA2000

namespace GameBot.IntegrationTests.ExecutionLogs;

/// <summary>Feature 228: one retention policy applies to the verbose log and the standard log.</summary>
[Collection("ConfigIsolation")]
public sealed class StandardLogRetentionIntegrationTests {
  private static StandardLogEntry Standard(string id, DateTimeOffset started, string result = StandardLogResults.Success) => new() {
    Id = id,
    Kind = StandardLogKinds.Sequence,
    SequenceId = "s1",
    SequenceName = "Seq",
    StartedAtUtc = started,
    EndedAtUtc = result == StandardLogResults.Running ? null : started.AddSeconds(5),
    Result = result
  };

  private static ExecutionLogEntry Verbose(string id, DateTimeOffset ts) => new() {
    Id = id,
    TimestampUtc = ts,
    ExecutionType = "command",
    FinalStatus = "success",
    ObjectRef = new ExecutionObjectReference("command", id, id),
    Navigation = new ExecutionNavigationContext("/authoring/commands/" + id, null),
    Hierarchy = new ExecutionHierarchyContext(id, null, 0, null),
    Summary = "Summary"
  };

  [Fact]
  public async Task AnOldEntryOfEachStoreIsRemovedAndANewEntryStays() {
    TestEnvironment.PrepareCleanDataDir();
    using var app = new WebApplicationFactory<Program>();
    _ = app.CreateClient();
    var log = app.Services.GetRequiredService<IExecutionLogService>();
    var verbose = app.Services.GetRequiredService<IExecutionLogRepository>();
    var standard = app.Services.GetRequiredService<IStandardLogRepository>();
    await log.UpdateRetentionAsync(true, 1, 30).ConfigureAwait(false);
    var old = DateTimeOffset.UtcNow.AddDays(-5);
    await verbose.AddAsync(Verbose("old-v", old)).ConfigureAwait(false);
    await verbose.AddAsync(Verbose("new-v", DateTimeOffset.UtcNow)).ConfigureAwait(false);
    await standard.UpsertAsync(Standard("old-s", old)).ConfigureAwait(false);
    await standard.UpsertAsync(Standard("new-s", DateTimeOffset.UtcNow)).ConfigureAwait(false);

    var result = await log.CleanupExpiredAsync().ConfigureAwait(false);

    result.DeletedEntries.Should().Be(2);
    (await verbose.GetAsync("old-v").ConfigureAwait(false)).Should().BeNull();
    (await verbose.GetAsync("new-v").ConfigureAwait(false)).Should().NotBeNull();
    (await standard.GetAsync("old-s").ConfigureAwait(false)).Should().BeNull();
    (await standard.GetAsync("new-s").ConfigureAwait(false)).Should().NotBeNull();
  }

  [Fact]
  public async Task WithThePolicyOffNoEntryIsRemoved() {
    TestEnvironment.PrepareCleanDataDir();
    using var app = new WebApplicationFactory<Program>();
    _ = app.CreateClient();
    var log = app.Services.GetRequiredService<IExecutionLogService>();
    var standard = app.Services.GetRequiredService<IStandardLogRepository>();
    await log.UpdateRetentionAsync(false, 1, 30).ConfigureAwait(false);
    await standard.UpsertAsync(Standard("old-s", DateTimeOffset.UtcNow.AddDays(-5))).ConfigureAwait(false);

    var result = await log.CleanupExpiredAsync().ConfigureAwait(false);

    result.Should().Be(ExecutionLogCleanupResult.None);
    (await standard.GetAsync("old-s").ConfigureAwait(false)).Should().NotBeNull();
  }

  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

  [Fact]
  public async Task ARunningStandardEntryFromBeforeTheHostStartIsClosedByTheStartSweep() {
    var dir = TestEnvironment.PrepareCleanDataDir();
    var standardDir = Path.Combine(dir, "standard-logs");
    Directory.CreateDirectory(standardDir);
    // The entry is older than the process, but inside the retention period, so the cleanup does not remove it after the sweep closes it.
    var started = new DateTimeOffset(System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime()).AddHours(-1);
    var entry = Standard("run-before", started, StandardLogResults.Running);
    await File.WriteAllTextAsync(Path.Combine(standardDir, "run-before.json"), JsonSerializer.Serialize(entry, JsonOptions)).ConfigureAwait(false);

    using var app = new WebApplicationFactory<Program>();
    _ = app.CreateClient();
    var standard = app.Services.GetRequiredService<IStandardLogRepository>();
    StandardLogEntry? closed = null;
    for (var i = 0; i < 100; i++) {
      closed = await standard.GetAsync("run-before").ConfigureAwait(false);
      if (closed?.Result == StandardLogResults.Failure) break;
      await Task.Delay(50).ConfigureAwait(false);
    }

    closed.Should().NotBeNull();
    closed!.Result.Should().Be(StandardLogResults.Failure);
    closed.Message.Should().Be("The service stopped before the run ended.");
  }
}

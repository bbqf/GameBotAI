using FluentAssertions;
using GameBot.Domain.Logging;
using GameBot.Service.Services.ExecutionLog;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameBot.IntegrationTests.ExecutionLogs;

[Collection("ConfigIsolation")]
public sealed class ExecutionLogRetentionAgeIntegrationTests {
  [Fact]
  public async Task CleanupUsesCurrentPeriodAndDoesNothingWhenPolicyIsOff() {
    TestEnvironment.PrepareCleanDataDir();
    using var app = new WebApplicationFactory<Program>();
    _ = app.CreateClient();
    var logService = app.Services.GetRequiredService<IExecutionLogService>();
    var logRepo = app.Services.GetRequiredService<IExecutionLogRepository>();

    await logService.UpdateRetentionAsync(false, 30, 30).ConfigureAwait(false);
    await logRepo.AddAsync(Entry("age-off-001", DateTimeOffset.UtcNow.AddDays(-10), DateTimeOffset.MaxValue)).ConfigureAwait(false);

    var off = await logService.CleanupExpiredAsync().ConfigureAwait(false);
    off.Should().Be(ExecutionLogCleanupResult.None);
    (await logRepo.GetAsync("age-off-001").ConfigureAwait(false)).Should().NotBeNull();

    await logService.UpdateRetentionAsync(true, 7, 30).ConfigureAwait(false);
    var on = await logService.CleanupExpiredAsync().ConfigureAwait(false);
    on.DeletedEntries.Should().Be(1);
    (await logRepo.GetAsync("age-off-001").ConfigureAwait(false)).Should().BeNull();
  }

  [Fact]
  public async Task ShorterPeriodDeletesEntryWithLongStoredEndDate() {
    TestEnvironment.PrepareCleanDataDir();
    using var app = new WebApplicationFactory<Program>();
    _ = app.CreateClient();
    var logService = app.Services.GetRequiredService<IExecutionLogService>();
    var logRepo = app.Services.GetRequiredService<IExecutionLogRepository>();

    await logService.UpdateRetentionAsync(true, 30, 30).ConfigureAwait(false);
    var ts = DateTimeOffset.UtcNow.AddDays(-10);
    await logRepo.AddAsync(Entry("age-period-001", ts, ts.AddDays(30))).ConfigureAwait(false);
    await logService.UpdateRetentionAsync(true, 7, 30).ConfigureAwait(false);

    await logService.CleanupExpiredAsync().ConfigureAwait(false);

    (await logRepo.GetAsync("age-period-001").ConfigureAwait(false)).Should().BeNull();
  }

  private static ExecutionLogEntry Entry(string id, DateTimeOffset ts, DateTimeOffset expires) => new() {
    Id = id,
    TimestampUtc = ts,
    ExecutionType = "command",
    FinalStatus = "success",
    ObjectRef = new ExecutionObjectReference("command", id, id),
    Navigation = new ExecutionNavigationContext("/authoring/commands/" + id, null),
    Hierarchy = new ExecutionHierarchyContext(id, null, 0, null),
    Summary = "Summary",
    RetentionExpiresUtc = expires
  };
}

using FluentAssertions;
using GameBot.Domain.Alerts;
using GameBot.Domain.Logging;
using GameBot.Service.Hosted;
using GameBot.Service.Services.ExecutionLog;
using GameBot.UnitTests.Notifications;
using GameBot.UnitTests.Queues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GameBot.UnitTests.Alerts;

public sealed class AlertEventRetentionTests {
  private static async Task<(List<(int Id, LogLevel Level)> Lines, CuttingStore Store, RecordingExecutionLog Log)> RunOneCycleAsync(
    ExecutionLogRetentionPolicy policy, bool throwOnDelete = false, int removed = 0) {
    var root = Path.Combine(Path.GetTempPath(), "GameBot.UnitTests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    using var repository = new FileExecutionLogRepository(root);
    var recording = new RecordingExecutionLog { Policy = policy };
    var store = new CuttingStore { Throw = throwOnDelete, Removed = removed };
    var services = new ServiceCollection();
    services.AddSingleton<IExecutionLogRepository>(repository);
    services.AddSingleton<IExecutionLogService>(recording);
    services.AddSingleton<IAlertEventStore>(store);
    using var provider = services.BuildServiceProvider();
    var logger = new RecordingLogger();
    using var service = new ExecutionLogRetentionCleanupService(provider, logger, DateTimeOffset.UtcNow);
    try {
      await service.StartAsync(CancellationToken.None).ConfigureAwait(false);
      var deadline = DateTime.UtcNow.AddSeconds(5);
      while (recording.CleanupCalls < 1 && DateTime.UtcNow < deadline) await Task.Delay(20).ConfigureAwait(false);
      await Task.Delay(200).ConfigureAwait(false);
      await service.StopAsync(CancellationToken.None).ConfigureAwait(false);
    }
    finally {
      try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }

    return (logger.Lines, store, recording);
  }

  [Theory]
  [InlineData(3)]
  [InlineData(0)]
  public async Task PolicyOnCallsTheDeleteWithTheCutoffAsync(int days) {
    var before = DateTimeOffset.UtcNow;
    var (_, store, _) = await RunOneCycleAsync(new ExecutionLogRetentionPolicy { Enabled = true, RetentionDays = days }).ConfigureAwait(false);
    var after = DateTimeOffset.UtcNow;

    var cutoff = store.Cutoffs.Should().ContainSingle().Subject;
    var span = TimeSpan.FromDays(Math.Max(1, days));
    cutoff.Should().BeOnOrAfter(before - span).And.BeOnOrBefore(after - span);
  }

  [Fact]
  public async Task ARemovedCountWritesLog12053Async() {
    var (lines, _, _) = await RunOneCycleAsync(new ExecutionLogRetentionPolicy { Enabled = true }, removed: 4).ConfigureAwait(false);

    lines.Count(l => l.Id == 12053 && l.Level == LogLevel.Information).Should().Be(1);
  }

  [Fact]
  public async Task NoRemovedEventWritesNoLog12053Async() {
    var (lines, _, _) = await RunOneCycleAsync(new ExecutionLogRetentionPolicy { Enabled = true }).ConfigureAwait(false);

    lines.Should().NotContain(l => l.Id == 12053);
  }

  [Fact]
  public async Task PolicyOffDoesNotCallTheDeleteAsync() {
    var (_, store, recording) = await RunOneCycleAsync(new ExecutionLogRetentionPolicy { Enabled = false }).ConfigureAwait(false);

    store.Cutoffs.Should().BeEmpty();
    recording.CleanupCalls.Should().Be(1);
  }

  [Fact]
  public async Task AFailedAlertCleanupWritesLog12054AndTheExecutionLogCleanupStillRunsAsync() {
    var (lines, _, recording) = await RunOneCycleAsync(new ExecutionLogRetentionPolicy { Enabled = true }, throwOnDelete: true).ConfigureAwait(false);

    recording.CleanupCalls.Should().Be(1);
    lines.Should().ContainSingle(l => l.Id == 12054 && l.Level == LogLevel.Warning);
    lines.Should().NotContain(l => l.Id == 7101);
  }

  private sealed class CuttingStore : IAlertEventStore {
    public bool Throw { get; set; }

    public int Removed { get; set; }

    public List<DateTimeOffset> Cutoffs { get; } = new();

    public Action<string, int>? OnSkippedLines { get; set; }

    public System.Threading.Channels.ChannelReader<AlertEvent> PendingWrites { get; } = System.Threading.Channels.Channel.CreateUnbounded<AlertEvent>().Reader;

    public void Append(AlertEvent e) { }

    public IReadOnlyList<AlertEvent> Snapshot() => Array.Empty<AlertEvent>();

    public Task WriteAsync(AlertEvent e, CancellationToken ct) => Task.CompletedTask;

    public Task EnsureLoadedAsync(CancellationToken ct) => Task.CompletedTask;

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoffUtc, CancellationToken ct) {
      Cutoffs.Add(cutoffUtc);
      if (Throw) throw new IOException("disk");
      return Task.FromResult(Removed);
    }

    public Task<int> ClearAsync(CancellationToken ct) => Task.FromResult(0);
  }

  private sealed class RecordingLogger : ILogger<ExecutionLogRetentionCleanupService> {
    public List<(int Id, LogLevel Level)> Lines { get; } = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) {
      lock (Lines) Lines.Add((eventId.Id, logLevel));
    }
  }
}

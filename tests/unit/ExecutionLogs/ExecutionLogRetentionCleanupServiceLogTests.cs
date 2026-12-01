using FluentAssertions;
using GameBot.Domain.Logging;
using GameBot.Service.Hosted;
using GameBot.Service.Services.ExecutionLog;
using GameBot.UnitTests.Queues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GameBot.UnitTests.ExecutionLogs;

public sealed class ExecutionLogRetentionCleanupServiceLogTests {
  [Fact]
  public async Task ResultWithAllCountsWritesThreeLogLines() {
    var lines = await RunOneCycleAsync(new ExecutionLogCleanupResult(3, 2, 1, "x")).ConfigureAwait(false);

    lines.Count(l => l.Id == 7100).Should().Be(1);
    lines.Count(l => l.Id == 7104).Should().Be(1);
    lines.Count(l => l.Id == 7105 && l.Level == LogLevel.Warning).Should().Be(1);
  }

  [Fact]
  public async Task EmptyResultWritesNoCleanupLogLines() {
    var lines = await RunOneCycleAsync(ExecutionLogCleanupResult.None).ConfigureAwait(false);

    lines.Should().NotContain(l => l.Id == 7100 || l.Id == 7104 || l.Id == 7105);
  }

  private static async Task<List<(int Id, LogLevel Level)>> RunOneCycleAsync(ExecutionLogCleanupResult result) {
    var root = Path.Combine(Path.GetTempPath(), "GameBot.UnitTests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    using var repository = new FileExecutionLogRepository(root);
    var recording = new RecordingExecutionLog { CleanupResult = result };
    var services = new ServiceCollection();
    services.AddSingleton<IExecutionLogRepository>(repository);
    services.AddSingleton<IExecutionLogService>(recording);
    using var provider = services.BuildServiceProvider();
    var logger = new RecordingLogger();
    using var service = new ExecutionLogRetentionCleanupService(provider, logger, DateTimeOffset.UtcNow);
    try {
      await service.StartAsync(CancellationToken.None).ConfigureAwait(false);
      var deadline = DateTime.UtcNow.AddSeconds(5);
      while (recording.CleanupCalls < 1 && DateTime.UtcNow < deadline) {
        await Task.Delay(20).ConfigureAwait(false);
      }
      await Task.Delay(100).ConfigureAwait(false);
      await service.StopAsync(CancellationToken.None).ConfigureAwait(false);
    }
    finally {
      try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }
    recording.CleanupCalls.Should().Be(1);
    return logger.Lines;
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

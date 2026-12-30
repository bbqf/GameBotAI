using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Service.Hosted;
using GameBot.Service.Services.QueueExecution;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

#pragma warning disable CA2007, CA2000, CA1812

namespace GameBot.UnitTests.Queues;

/// <summary>Feature 237: <see cref="QueueShutdownService"/> waits for the queue runs when the service stops.</summary>
public sealed class QueueShutdownServiceTests {
  private sealed class CapturingLogger : ILogger<QueueShutdownService> {
    private readonly List<(int EventId, LogLevel Level)> _entries = new();
    public IReadOnlyList<(int EventId, LogLevel Level)> Entries { get { lock (_entries) return _entries.ToList(); } }
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) {
      lock (_entries) _entries.Add((eventId.Id, logLevel));
    }
  }

  private sealed class FakeEngine : IQueueExecutionService {
    public IReadOnlyList<string> Left { get; set; } = Array.Empty<string>();
    public Exception? Fault { get; set; }
    public CancellationToken SeenToken { get; private set; }
    public int Calls { get; private set; }

    public Task<IReadOnlyList<string>> StopAllForShutdownAsync(CancellationToken ct) {
      Calls++;
      SeenToken = ct;
      if (Fault is not null) throw Fault;
      return Task.FromResult(Left);
    }

    public Task<QueueStartOutcome> StartAsync(string queueId, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<QueueStartOutcome> StartAsync(string queueId, QueueStartMode mode, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<QueueStartOutcome> RestartForWatchdogAsync(string queueId, CancellationToken ct = default) => throw new NotSupportedException();
    public bool IsStartingEmulator(string queueId) => throw new NotSupportedException();
    public bool IsEmulatorIdleClosed(string queueId) => throw new NotSupportedException();
    public Task StopAsync(string queueId, CancellationToken ct = default) => throw new NotSupportedException();
    public bool IsRunning(string queueId) => throw new NotSupportedException();
    public LiveScheduleResult ScheduleRelative(string queueId, string sequenceId, TimeSpan offset) => throw new NotSupportedException();
    public RunNextResult RunNext(string queueId, string entryId) => throw new NotSupportedException();
  }

  private static QueueRunHandle NewHandle(string queueId) => new() { QueueId = queueId, Cts = new CancellationTokenSource() };

  [Fact]
  public async Task StopAsync_WithNoRunDoesNotBuildTheQueueEngine() {
    var engineBuilt = 0;
    var services = new ServiceCollection();
    services.AddSingleton<IQueueRunRegistry, QueueRunRegistry>();
    services.AddSingleton<IQueueExecutionService>(_ => { engineBuilt++; return new FakeEngine(); });
    using var provider = services.BuildServiceProvider();
    var service = new QueueShutdownService(provider, new CapturingLogger());

    await service.StopAsync(CancellationToken.None);

    engineBuilt.Should().Be(0);
  }

  [Fact]
  public async Task StopAsync_WaitsForTheRunsAndLogsEachRunThatDidNotEnd() {
    var engine = new FakeEngine { Left = new[] { "q1" } };
    var registry = new QueueRunRegistry();
    registry.TryAdd("q1", NewHandle("q1")).Should().BeTrue();
    var services = new ServiceCollection();
    services.AddSingleton<IQueueRunRegistry>(registry);
    services.AddSingleton<IQueueExecutionService>(engine);
    using var provider = services.BuildServiceProvider();
    var logger = new CapturingLogger();
    var service = new QueueShutdownService(provider, logger);
    using var cts = new CancellationTokenSource();

    await service.StopAsync(cts.Token);

    engine.Calls.Should().Be(1);
    engine.SeenToken.Should().Be(cts.Token);
    logger.Entries.Select(e => e.EventId).Should().Contain(new[] { 7320, 7321 });
  }

  [Fact]
  public async Task StopAsync_AFaultOfTheWaitIsLoggedAndDoesNotThrow() {
    var engine = new FakeEngine { Fault = new InvalidOperationException("boom") };
    var registry = new QueueRunRegistry();
    registry.TryAdd("q1", NewHandle("q1")).Should().BeTrue();
    var services = new ServiceCollection();
    services.AddSingleton<IQueueRunRegistry>(registry);
    services.AddSingleton<IQueueExecutionService>(engine);
    using var provider = services.BuildServiceProvider();
    var logger = new CapturingLogger();
    var service = new QueueShutdownService(provider, logger);

    var act = () => service.StopAsync(CancellationToken.None);

    await act.Should().NotThrowAsync();
    logger.Entries.Should().Contain(e => e.EventId == 7322 && e.Level == LogLevel.Warning);
  }
}

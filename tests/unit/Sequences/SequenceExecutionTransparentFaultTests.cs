using System;
using System.Collections.Generic;
using FluentAssertions;
using GameBot.Domain.Sessions;
using GameBot.Service.Services.SequenceExecution;
using Microsoft.Extensions.Logging;
using Xunit;

#pragma warning disable CA2007, CA1848

namespace GameBot.UnitTests.Sequences;

/// <summary>Feature 238: the callback that records a transparent fault when a step fails with capture_transparent.</summary>
public sealed class SequenceExecutionTransparentFaultTests {
  private sealed class RecordingTracker : IDeviceLivenessTracker {
    public List<string> Faults { get; } = new();
    public DateTimeOffset Now => DateTimeOffset.UtcNow;
    public void LoopStarted(string sessionId) { }
    public void LoopStopped(string sessionId) { }
    public void RecordCapture(string sessionId, bool changed) { }
    public void RecordTransparentFault(string sessionId) => Faults.Add(sessionId);
    public void RecordInputStarted(string sessionId) { }
    public void RecordInputCompleted(string sessionId, InputOutcome outcome) { }
    public void Remove(string sessionId) { }
    public DeviceLivenessSample Sample(string sessionId, bool hasDevice, bool? transportReady = null) =>
      new(hasDevice, transportReady, false, null, null, null, null, null, null);
    public bool HasCaptureData(string sessionId) => false;
  }

  private sealed class CapturingLogger : ILogger<SequenceExecutionService> {
    public List<(int EventId, LogLevel Level, string Message)> Entries { get; } = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
      Entries.Add((eventId.Id, logLevel, formatter(state, exception)));
  }

  private static SequenceExecutionService Create(IDeviceLivenessTracker? tracker, ILogger<SequenceExecutionService>? logger) =>
    new(runner: null!, evalSvc: null!, imageVisibleConditionAdapter: null!, imageRepository: null!,
      executionLogService: null!, commandRepository: null!, sequenceRepository: null!, commandExecutor: null!,
      selfRescheduleCoordinator: null!, sessionManager: null!, ensureGameRunning: null!,
      ensureEmulatorRunning: null!, sessionService: null!, ocrOffsetResolver: null!,
      logger: logger, livenessTracker: tracker);

  [Fact]
  public void TheCallbackRecordsTheFaultOnceAndWritesLogEvent1178() {
    var tracker = new RecordingTracker();
    var logger = new CapturingLogger();
    var service = Create(tracker, logger);

    var callback = service.BuildTransparentFaultCallback("s1");
    callback.Should().NotBeNull();
    callback!();

    tracker.Faults.Should().Equal("s1");
    var entry = logger.Entries.Should().ContainSingle(e => e.EventId == 1178).Subject;
    entry.Level.Should().Be(LogLevel.Warning);
    entry.Message.Should().Contain("s1").And.Contain("capture_transparent");
  }

  [Fact]
  public void WithNoTrackerTheMethodGivesNull() {
    Create(null, new CapturingLogger()).BuildTransparentFaultCallback("s1").Should().BeNull();
  }
}

using System.Threading.Channels;
using FluentAssertions;
using GameBot.Domain.Alerts;
using GameBot.Service.Hosted;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GameBot.UnitTests.Alerts;

public sealed class AlertEventWriterTests {
  [Fact]
  public async Task WriterLoadsTheStoreOneTimeAtStartAsync() {
    var store = new FakeStore();
    using var writer = new AlertEventWriter(store, new RecordingLogger());

    await writer.StartAsync(CancellationToken.None).ConfigureAwait(false);
    await store.Loaded.Task.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
    await writer.StopAsync(CancellationToken.None).ConfigureAwait(false);

    store.LoadCalls.Should().Be(1);
  }

  [Fact]
  public async Task WriterWritesTheEventsInOrderAsync() {
    var store = new FakeStore();
    using var writer = new AlertEventWriter(store, new RecordingLogger());
    var first = FileAlertEventStoreTests.Make(DateTimeOffset.UtcNow);
    var second = FileAlertEventStoreTests.Make(DateTimeOffset.UtcNow);
    store.Channel.Writer.TryWrite(first);
    store.Channel.Writer.TryWrite(second);

    await writer.StartAsync(CancellationToken.None).ConfigureAwait(false);
    await store.WaitForWritesAsync(2).ConfigureAwait(false);
    await writer.StopAsync(CancellationToken.None).ConfigureAwait(false);

    store.Written.Should().Equal(first, second);
  }

  [Fact]
  public async Task FailedWriteWritesLog12051AndTheNextEventIsWrittenAsync() {
    var store = new FakeStore { FailFirstWrite = true };
    var logger = new RecordingLogger();
    using var writer = new AlertEventWriter(store, logger);
    var first = FileAlertEventStoreTests.Make(DateTimeOffset.UtcNow);
    var second = FileAlertEventStoreTests.Make(DateTimeOffset.UtcNow);
    store.Channel.Writer.TryWrite(first);
    store.Channel.Writer.TryWrite(second);

    await writer.StartAsync(CancellationToken.None).ConfigureAwait(false);
    await store.WaitForWritesAsync(2).ConfigureAwait(false);
    await writer.StopAsync(CancellationToken.None).ConfigureAwait(false);

    logger.Lines.Should().ContainSingle(l => l.Id == 12051 && l.Level == LogLevel.Warning);
    store.Written.Should().Equal(first, second);
  }

  [Fact]
  public async Task SkippedLinesCallbackWritesLog12052Async() {
    var store = new FakeStore();
    var logger = new RecordingLogger();
    using var writer = new AlertEventWriter(store, logger);

    await writer.StartAsync(CancellationToken.None).ConfigureAwait(false);
    await store.Loaded.Task.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
    store.OnSkippedLines.Should().NotBeNull();
    store.OnSkippedLines!("alert-events-20261202.jsonl", 3);
    await writer.StopAsync(CancellationToken.None).ConfigureAwait(false);

    logger.Lines.Should().ContainSingle(l => l.Id == 12052 && l.Level == LogLevel.Warning);
  }

  [Fact]
  public async Task StopOfTheHostEndsTheLoopWithNoErrorAsync() {
    var store = new FakeStore();
    var logger = new RecordingLogger();
    using var writer = new AlertEventWriter(store, logger);

    await writer.StartAsync(CancellationToken.None).ConfigureAwait(false);
    await store.Loaded.Task.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
    var stop = () => writer.StopAsync(CancellationToken.None);

    await stop.Should().NotThrowAsync().ConfigureAwait(false);
    logger.Lines.Should().BeEmpty();
  }

  private sealed class FakeStore : IAlertEventStore {
    private readonly object _gate = new();

    public Channel<AlertEvent> Channel { get; } = System.Threading.Channels.Channel.CreateUnbounded<AlertEvent>();

    public TaskCompletionSource Loaded { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public List<AlertEvent> Written { get; } = new();

    public int LoadCalls { get; private set; }

    public bool FailFirstWrite { get; set; }

    public Action<string, int>? OnSkippedLines { get; set; }

    public ChannelReader<AlertEvent> PendingWrites => Channel.Reader;

    public void Append(AlertEvent e) => Channel.Writer.TryWrite(e);

    public IReadOnlyList<AlertEvent> Snapshot() => Written;

    public Task EnsureLoadedAsync(CancellationToken ct) {
      LoadCalls++;
      Loaded.TrySetResult();
      return Task.CompletedTask;
    }

    public Task WriteAsync(AlertEvent e, CancellationToken ct) {
      lock (_gate) {
        if (FailFirstWrite) {
          FailFirstWrite = false;
          Written.Add(e);
          throw new IOException("disk");
        }

        Written.Add(e);
      }

      return Task.CompletedTask;
    }

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoffUtc, CancellationToken ct) => Task.FromResult(0);

    public Task<int> ClearAsync(CancellationToken ct) => Task.FromResult(0);

    public async Task WaitForWritesAsync(int count) {
      var deadline = DateTime.UtcNow.AddSeconds(5);
      while (DateTime.UtcNow < deadline) {
        lock (_gate) {
          if (Written.Count >= count) return;
        }

        await Task.Delay(10).ConfigureAwait(false);
      }

      throw new TimeoutException("The writer did not write the events.");
    }
  }

  private sealed class RecordingLogger : ILogger<AlertEventWriter> {
    public List<(int Id, LogLevel Level)> Lines { get; } = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) {
      lock (Lines) Lines.Add((eventId.Id, logLevel));
    }
  }
}

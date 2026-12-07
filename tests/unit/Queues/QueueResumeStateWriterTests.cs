using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Queues;
using GameBot.Service.Services.QueueExecution;
using Xunit;

#pragma warning disable CA2007, CA2000

namespace GameBot.UnitTests.Queues;

/// <summary>
/// Feature 226: the writer merges save requests and never throws a store error.
/// </summary>
public sealed class QueueResumeStateWriterTests {
  private sealed class FakeStore : IQueueResumeStateStore {
    private int _saves;
    public int Saves => Volatile.Read(ref _saves);
    public TimeSpan SaveDelay { get; set; }
    public Exception? Throws { get; set; }
    public List<QueueResumeState> Written { get; } = new();

    public Task<QueueResumeStateLoadResult> LoadAsync(string queueId, CancellationToken ct = default) =>
      Task.FromResult(new QueueResumeStateLoadResult(null, "missing"));

    public async Task SaveAsync(QueueResumeState state, CancellationToken ct = default) {
      if (SaveDelay > TimeSpan.Zero) await Task.Delay(SaveDelay, CancellationToken.None);
      if (Throws is not null) throw Throws;
      lock (Written) Written.Add(state);
      Interlocked.Increment(ref _saves);
    }

    public Task DeleteAsync(string queueId, CancellationToken ct = default) => Task.CompletedTask;
  }

  private static async Task WaitForAsync(Func<bool> condition, int timeoutMs = 5000) {
    var sw = Stopwatch.StartNew();
    while (!condition() && sw.ElapsedMilliseconds < timeoutMs) await Task.Delay(5);
  }

  [Fact]
  public async Task ManyRequestsGiveFewerWrites() {
    var store = new FakeStore { SaveDelay = TimeSpan.FromMilliseconds(30) };
    var counter = 0;
    using var writer = new QueueResumeStateWriter(store, () => new QueueResumeState { QueueId = "q1", TemplateId = "t" + Interlocked.Increment(ref counter) }, _ => { });

    for (var i = 0; i < 100; i++) writer.RequestSave();
    await WaitForAsync(() => store.Saves >= 1);
    await writer.FinishAsync(saveLast: false);

    store.Saves.Should().BeGreaterThan(0).And.BeLessThan(100);
  }

  [Fact]
  public async Task AStoreExceptionDoesNotLeaveTheWriter() {
    var store = new FakeStore { Throws = new System.IO.IOException("disk full") };
    var errors = new List<Exception>();
    using var writer = new QueueResumeStateWriter(store, () => new QueueResumeState { QueueId = "q1" }, ex => { lock (errors) errors.Add(ex); });

    writer.RequestSave();
    await WaitForAsync(() => { lock (errors) return errors.Count > 0; });
    await FluentActions.Awaiting(() => writer.SaveNowAsync()).Should().NotThrowAsync();
    await FluentActions.Awaiting(() => writer.FinishAsync(saveLast: true)).Should().NotThrowAsync();

    errors.Should().NotBeEmpty().And.AllBeOfType<System.IO.IOException>();
  }

  [Fact]
  public async Task ACaptureExceptionGoesToTheErrorCallback() {
    var store = new FakeStore();
    var errors = 0;
    using var writer = new QueueResumeStateWriter(store, () => throw new InvalidOperationException("bad state"), _ => Interlocked.Increment(ref errors));

    await writer.FinishAsync(saveLast: true);

    errors.Should().Be(1);
    store.Saves.Should().Be(0);
  }

  [Fact]
  public async Task ASaveAfterTheLastChangeHasTheNewestState() {
    var store = new FakeStore { SaveDelay = TimeSpan.FromMilliseconds(20) };
    var version = 0;
    using var writer = new QueueResumeStateWriter(store, () => new QueueResumeState { QueueId = "q1", TemplateId = "v" + Volatile.Read(ref version) }, _ => { });

    for (var i = 1; i <= 10; i++) {
      Volatile.Write(ref version, i);
      writer.RequestSave();
    }
    await WaitForAsync(() => { lock (store.Written) return store.Written.Count > 0 && store.Written[^1].TemplateId == "v10"; });

    lock (store.Written) store.Written[^1].TemplateId.Should().Be("v10");
    await writer.FinishAsync(saveLast: false);
  }

  [Fact]
  public async Task SaveNowWritesOnlyWhenARequestIsOpen() {
    var store = new FakeStore();
    using var writer = new QueueResumeStateWriter(store, () => new QueueResumeState { QueueId = "q1" }, _ => { });

    await writer.SaveNowAsync();
    store.Saves.Should().Be(0);

    writer.RequestSave();
    await WaitForAsync(() => store.Saves >= 1);
    await writer.SaveNowAsync();

    store.Saves.Should().Be(1);
    await writer.FinishAsync(saveLast: false);
  }

  [Fact]
  public async Task NoWriteHappensAfterFinish() {
    var store = new FakeStore();
    using var writer = new QueueResumeStateWriter(store, () => new QueueResumeState { QueueId = "q1" }, _ => { });

    await writer.FinishAsync(saveLast: false);
    writer.RequestSave();
    await writer.SaveNowAsync();
    await Task.Delay(50);

    store.Saves.Should().Be(0);
  }

  [Fact]
  public async Task FinishWithSaveLastWritesOneLastTime() {
    var store = new FakeStore();
    using var writer = new QueueResumeStateWriter(store, () => new QueueResumeState { QueueId = "q1" }, _ => { });

    await writer.FinishAsync(saveLast: true);

    store.Saves.Should().Be(1);
  }
}

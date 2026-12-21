#pragma warning disable CA2007 // test code: no ConfigureAwait
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Sessions;
using GameBot.Emulator.Session;
using GameBot.UnitTests.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameBot.UnitTests.Emulator;

/// <summary>
/// Feature 232 (issue #462): the capture loop discards a fully transparent capture. The current frame, the frame
/// count, and the stale repeat data do not change, and the loop counts the transparent captures.
/// </summary>
public sealed class BackgroundScreenCaptureTransparentTests : IDisposable {
  private static readonly byte[] Transparent = TransparentPngFactory.Transparent(8, 8);
  private static readonly byte[] OpaqueA = TransparentPngFactory.Opaque(Color.Red, 8, 8);
  private static readonly byte[] OpaqueB = TransparentPngFactory.Opaque(Color.Blue, 8, 8);

  private BackgroundScreenCaptureService? _service;

  public void Dispose() => _service?.Dispose();

  /// <summary>Returns the scripted captures in order. After the last entry, it returns the last entry again. A null entry is a failed capture.</summary>
  private sealed class ScriptedProvider : IAdbScreenCaptureProvider {
    private readonly byte[]?[] _script;
    private int _calls;

    public ScriptedProvider(params byte[]?[] script) => _script = script;

    public int Calls => Volatile.Read(ref _calls);

    public Task<byte[]?> CaptureScreenshotPngAsync(CancellationToken ct) {
      var n = Interlocked.Increment(ref _calls) - 1;
      return Task.FromResult(_script[Math.Min(n, _script.Length - 1)]);
    }
  }

  private sealed class BlockedProvider : IAdbScreenCaptureProvider {
    public async Task<byte[]?> CaptureScreenshotPngAsync(CancellationToken ct) {
      await Task.Delay(Timeout.Infinite, ct);
      return null;
    }
  }

  private sealed class RecordingTracker : IDeviceLivenessTracker {
    private readonly ConcurrentQueue<bool> _captures = new();

    public bool[] Captures => _captures.ToArray();
    public DateTimeOffset Now => DateTimeOffset.UtcNow;
    public void LoopStarted(string sessionId) { }
    public void LoopStopped(string sessionId) { }
    public void RecordCapture(string sessionId, bool changed) => _captures.Enqueue(changed);
    public int TransparentCaptures => Volatile.Read(ref _transparentCaptures);
    private int _transparentCaptures;
    public void RecordTransparentCapture(string sessionId) {
      Interlocked.Increment(ref _transparentCaptures);
      _captures.Enqueue(false);
    }
    public void RecordInputStarted(string sessionId) { }
    public void RecordInputCompleted(string sessionId, InputOutcome outcome) { }
    public void Remove(string sessionId) { }
    public DeviceLivenessSample Sample(string sessionId, bool hasDevice, bool? transportReady = null) =>
      new(hasDevice, transportReady, false, null, null, null, null, null, null);
    public bool HasCaptureData(string sessionId) => false;
  }

  private BackgroundScreenCaptureService Create(
      Func<string, IAdbScreenCaptureProvider> factory,
      IDeviceLivenessTracker? tracker = null,
      ILogger<BackgroundScreenCaptureService>? logger = null,
      int idleStopMs = 0) {
    _service = new BackgroundScreenCaptureService(
      factory, 50, logger ?? NullLogger<BackgroundScreenCaptureService>.Instance, tracker) {
      IdleStopMsForTests = idleStopMs
    };
    return _service;
  }

  private static async Task WaitForAsync(Func<bool> condition, int timeoutMs = 5000) {
    var sw = Stopwatch.StartNew();
    while (!condition() && sw.ElapsedMilliseconds < timeoutMs) await Task.Delay(10);
  }

  [Fact]
  public async Task ATransparentCaptureDoesNotReplaceTheCurrentFrame() {
    // The reproduction of issue #462: before the fix, the transparent capture became the frame.
    var provider = new ScriptedProvider(OpaqueA, Transparent);
    var service = Create(_ => provider);

    service.StartCapture("s1", "d1");
    await WaitForAsync(() => service.GetCachedFrame("s1") is not null);
    var first = service.GetCachedFrame("s1")!;
    await WaitForAsync(() => provider.Calls >= 4);

    var after = service.GetCachedFrame("s1")!;
    after.FrameId.Should().Be(first.FrameId);
    after.Timestamp.Should().Be(first.Timestamp);
    after.PngBytes.Should().Equal(OpaqueA);
  }

  [Fact]
  public async Task ATransparentCaptureIsCountedInTheState() {
    var provider = new ScriptedProvider(OpaqueA, Transparent);
    var service = Create(_ => provider);

    service.StartCapture("s1", "d1");
    await WaitForAsync(() => service.GetTransparentState("s1")?.CountSinceFrame >= 2);

    var state = service.GetTransparentState("s1")!;
    state.CountSinceFrame.Should().BeGreaterThanOrEqualTo(2);
    state.TotalCount.Should().Be(state.CountSinceFrame);
    state.FirstAt.Should().NotBeNull();
    state.LastAt.Should().BeOnOrAfter(state.FirstAt!.Value);
    state.IsNewerThan(service.GetCachedFrame("s1")).Should().BeTrue();
  }

  [Fact]
  public async Task ANormalCaptureAfterATransparentOneResetsTheRunAndKeepsTheTotal() {
    var provider = new ScriptedProvider(OpaqueA, Transparent, OpaqueB);
    var service = Create(_ => provider);

    service.StartCapture("s1", "d1");
    await WaitForAsync(() => service.GetCachedFrame("s1")?.PngBytes.AsSpan().SequenceEqual(OpaqueB) == true);

    var state = service.GetTransparentState("s1")!;
    state.CountSinceFrame.Should().Be(0);
    state.TotalCount.Should().Be(1);
    state.FirstAt.Should().BeNull();
    state.LastAt.Should().BeNull();
  }

  [Fact]
  public async Task AFirstCaptureThatIsTransparentGivesNoFrame() {
    var provider = new ScriptedProvider(Transparent);
    var service = Create(_ => provider);

    service.StartCapture("s1", "d1");
    await WaitForAsync(() => provider.Calls >= 3);

    service.GetCachedFrame("s1").Should().BeNull();
    service.GetTransparentState("s1")!.IsNewerThan(null).Should().BeTrue();
  }

  [Fact]
  public async Task ATransparentCaptureIsACaptureWithNoChangeAndNotAFrame() {
    var tracker = new RecordingTracker();
    var provider = new ScriptedProvider(OpaqueA, Transparent);
    var service = Create(_ => provider, tracker);

    service.StartCapture("s1", "d1");
    await WaitForAsync(() => tracker.Captures.Length >= 4);

    var captures = tracker.Captures;
    captures[0].Should().BeTrue("the first frame is a change");
    captures.Skip(1).Should().OnlyContain(changed => !changed);
    service.GetCaptureMetrics("s1")!.FrameCount.Should().Be(1);
  }

  [Fact]
  public async Task ATransparentCaptureCallsRecordTransparentCapture() {
    // Feature 238: the loop tells the tracker that the capture was transparent.
    var tracker = new RecordingTracker();
    var provider = new ScriptedProvider(OpaqueA, Transparent);
    var service = Create(_ => provider, tracker);

    service.StartCapture("s1", "d1");
    await WaitForAsync(() => tracker.TransparentCaptures >= 2);

    tracker.TransparentCaptures.Should().BeGreaterThanOrEqualTo(2);
  }

  [Fact]
  public async Task ATransparentCaptureKeepsTheStaleRepeatRuleOfFeature197() {
    // A failed capture, a transparent capture, and the same bytes as the frame: still a stale repeat.
    var provider = new ScriptedProvider(OpaqueA, null, Transparent, OpaqueA);
    var service = Create(_ => provider);

    service.StartCapture("s1", "d1");
    await WaitForAsync(() => service.GetCachedFrame("s1") is not null);
    var first = service.GetCachedFrame("s1")!;
    await WaitForAsync(() => provider.Calls >= 4 && service.GetCachedFrame("s1")?.StaleRepeat == true);

    var frame = service.GetCachedFrame("s1")!;
    frame.FrameId.Should().Be(first.FrameId);
    frame.StaleRepeat.Should().BeTrue();
  }

  [Fact]
  public async Task GetTransparentStateDoesNotResetTheIdleTime() {
    var provider = new ScriptedProvider(Transparent);
    var service = Create(_ => provider, idleStopMs: 300);

    service.StartCapture("s1", "d1");
    var sw = Stopwatch.StartNew();
    while (sw.ElapsedMilliseconds < 3000 && service.CaptureLoopCounts.Paused == 0) {
      service.GetTransparentState("s1");
      await Task.Delay(20);
    }

    service.CaptureLoopCounts.Paused.Should().Be(1, "reading the transparent state is not a frame request");
  }

  [Fact]
  public async Task AnIdlePauseClearsTheRunAndKeepsTheTotal() {
    var provider = new ScriptedProvider(Transparent);
    var service = Create(_ => provider, idleStopMs: 300);

    service.StartCapture("s1", "d1");
    await WaitForAsync(() => service.CaptureLoopCounts.Paused == 1);

    var state = service.GetTransparentState("s1")!;
    state.CountSinceFrame.Should().Be(0);
    state.FirstAt.Should().BeNull();
    state.LastAt.Should().BeNull();
    state.TotalCount.Should().BeGreaterThan(0);
  }

  [Fact]
  public async Task ANewLoopStartsWithAnEmptyState() {
    var first = true;
    var service = Create(_ => {
      var wasFirst = first;
      first = false;
      return wasFirst ? new ScriptedProvider(Transparent) : new BlockedProvider();
    });

    service.StartCapture("s1", "d1");
    await WaitForAsync(() => service.GetTransparentState("s1")?.TotalCount > 0);
    service.StartCapture("s1", "d1");

    service.GetTransparentState("s1").Should().Be(TransparentCaptureState.Empty);
  }

  [Fact]
  public void NoLoopGivesNoState() {
    var service = Create(_ => new ScriptedProvider(OpaqueA));

    service.GetTransparentState("none").Should().BeNull();
    service.GetTransparentState(" ").Should().BeNull();
  }

  [Fact]
  public async Task OneMessageMarksTheStartAndOneTheEndOfAPeriod() {
    using var provider = new TestLoggerProvider(LogLevel.Information);
    using var factory = LoggerFactory.Create(b => b.AddProvider(provider).SetMinimumLevel(LogLevel.Information));
    var script = new ScriptedProvider(OpaqueA, Transparent, Transparent, Transparent, OpaqueB);
    var service = Create(_ => script, logger: factory.CreateLogger<BackgroundScreenCaptureService>());

    service.StartCapture("s1", "d1");
    await WaitForAsync(() => service.GetCachedFrame("s1")?.PngBytes.AsSpan().SequenceEqual(OpaqueB) == true);

    var entries = provider.Entries;
    entries.Where(e => e.Level == LogLevel.Warning && e.Message.Contains("is fully transparent. The frame is discarded.", StringComparison.Ordinal))
      .Should().ContainSingle();
    entries.Where(e => e.Level == LogLevel.Information && e.Message.Contains("Transparent captures of session s1 device d1 ended after 3 captures", StringComparison.Ordinal))
      .Should().ContainSingle();
  }
}

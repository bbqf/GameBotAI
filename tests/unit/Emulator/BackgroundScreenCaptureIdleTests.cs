#pragma warning disable CA2007 // test code: no ConfigureAwait
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Sessions;
using GameBot.Emulator.Session;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameBot.UnitTests.Emulator;

/// <summary>Feature 229 (FR-008): the capture loop pauses after an idle time and starts again on request.</summary>
public sealed class BackgroundScreenCaptureIdleTests : IDisposable {
  private const int IdleMs = 200;
  private readonly CountingProvider _provider = new();
  private readonly IdleRecordingTracker _tracker = new();
  private readonly BackgroundScreenCaptureService _service;

  public BackgroundScreenCaptureIdleTests() {
    _service = new BackgroundScreenCaptureService(_ => _provider, 50, NullLogger<BackgroundScreenCaptureService>.Instance, _tracker) {
      IdleStopMsForTests = IdleMs
    };
  }

  public void Dispose() => _service.Dispose();

  [Fact]
  public async Task LoopPausesWithNoFrameRequestAndReleasesTheFrame() {
    _service.StartCapture("s1", "d1");

    await WaitForAsync(() => _service.CaptureLoopCounts.Paused == 1);
    var countAtPause = _provider.Calls;
    await Task.Delay(300);

    _service.CaptureLoopCounts.Should().Be((0, 1));
    _provider.Calls.Should().Be(countAtPause, "a paused loop captures nothing");
    _tracker.StoppedCount.Should().Be(1);
    _service.GetCachedFrame("s1").Should().BeNull("the paused loop released its frame");
  }

  [Fact]
  public async Task FrameRequestResumesTheLoopWithANewFrame() {
    _service.StartCapture("s1", "d1");
    await WaitForAsync(() => _service.GetCachedFrame("s1") is not null);
    var before = _service.GetCachedFrame("s1")!;
    await WaitForAsync(() => _service.CaptureLoopCounts.Paused == 1);

    _service.GetCachedFrame("s1").Should().BeNull();
    await WaitForAsync(() => _service.GetCachedFrame("s1") is not null);

    var after = _service.GetCachedFrame("s1");
    after.Should().NotBeNull();
    after.Should().NotBeSameAs(before);
    after!.Timestamp.Should().BeAfter(before.Timestamp);
    _tracker.StartedCount.Should().BeGreaterThanOrEqualTo(2, "the resume tells the tracker that the loop runs again");
  }

  [Fact]
  public async Task OpenLeaseKeepsTheLoopActive() {
    _service.StartCapture("s1", "d1");
    var lease = _service.AcquireActivity("s1");

    await Task.Delay(IdleMs * 3);
    _service.CaptureLoopCounts.Should().Be((1, 0));

    lease.Dispose();
    lease.Dispose();
    await WaitForAsync(() => _service.CaptureLoopCounts.Paused == 1);
    _service.CaptureLoopCounts.Should().Be((0, 1));
  }

  [Fact]
  public async Task LeaseResumesAPausedLoop() {
    _service.StartCapture("s1", "d1");
    await WaitForAsync(() => _service.CaptureLoopCounts.Paused == 1);
    var calls = _provider.Calls;

    using var lease = _service.AcquireActivity("s1");
    await WaitForAsync(() => _provider.Calls > calls);

    _service.CaptureLoopCounts.Should().Be((1, 0));
  }

  [Fact]
  public async Task IdleTimeZeroNeverPauses() {
    _service.UpdateIdleStopSeconds(0);
    _service.StartCapture("s1", "d1");

    await Task.Delay(IdleMs * 3);

    _service.CaptureLoopCounts.Should().Be((1, 0));
  }

  [Fact]
  public async Task UpdateToZeroResumesAPausedLoop() {
    _service.StartCapture("s1", "d1");
    await WaitForAsync(() => _service.CaptureLoopCounts.Paused == 1);

    _service.UpdateIdleStopSeconds(0);
    await WaitForAsync(() => _service.CaptureLoopCounts.Paused == 0);

    _service.CaptureLoopCounts.Should().Be((1, 0));
  }

  [Fact]
  public async Task StopCaptureEndsAPausedLoop() {
    _service.StartCapture("s1", "d1");
    _service.StartCapture("s2", "d2");
    using var lease = _service.AcquireActivity("s2");
    await WaitForAsync(() => _service.CaptureLoopCounts.Paused == 1);
    _service.CaptureLoopCounts.Should().Be((1, 1));

    _service.StopCapture("s1");

    _service.CaptureLoopCounts.Should().Be((1, 0));
  }

  [Fact]
  public void LeaseForUnknownSessionIsEmpty() {
    using var lease = _service.AcquireActivity("none");
    lease.Should().NotBeNull();
  }

  private static async Task WaitForAsync(Func<bool> condition, int timeoutMs = 3000) {
    var sw = Stopwatch.StartNew();
    while (!condition() && sw.ElapsedMilliseconds < timeoutMs) await Task.Delay(10);
  }

  private sealed class CountingProvider : IAdbScreenCaptureProvider {
    private int _calls;

    public int Calls => Volatile.Read(ref _calls);

    public Task<byte[]?> CaptureScreenshotPngAsync(CancellationToken ct) {
      var n = Interlocked.Increment(ref _calls);
      using var bmp = new System.Drawing.Bitmap(2, 2);
      bmp.SetPixel(0, 0, System.Drawing.Color.FromArgb(255, n % 256, 0, 0));
      using var ms = new System.IO.MemoryStream();
      bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
      return Task.FromResult<byte[]?>(ms.ToArray());
    }
  }

  private sealed class IdleRecordingTracker : IDeviceLivenessTracker {
    private int _started;
    private int _stopped;

    public int StartedCount => Volatile.Read(ref _started);
    public int StoppedCount => Volatile.Read(ref _stopped);
    public DateTimeOffset Now => DateTimeOffset.UtcNow;
    public void LoopStarted(string sessionId) => Interlocked.Increment(ref _started);
    public void LoopStopped(string sessionId) => Interlocked.Increment(ref _stopped);
    public void RecordCapture(string sessionId, bool changed) { }
    public void RecordInputStarted(string sessionId) { }
    public void RecordInputCompleted(string sessionId, InputOutcome outcome) { }
    public void Remove(string sessionId) { }
    public DeviceLivenessSample Sample(string sessionId, bool hasDevice, bool? transportReady = null) =>
      new(hasDevice, transportReady, false, null, null, null, null, null, null);
    public bool HasCaptureData(string sessionId) => false;
  }
}

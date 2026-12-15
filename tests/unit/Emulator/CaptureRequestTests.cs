#pragma warning disable CA2007 // test code: no ConfigureAwait
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Emulator.Session;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameBot.UnitTests.Emulator;

/// <summary>Feature 234 (contract section 6): a capture request ends the interval delay of the loop.</summary>
public sealed class CaptureRequestTests : IDisposable {
  private readonly CountingProvider _provider = new();
  private readonly BackgroundScreenCaptureService _service;

  public CaptureRequestTests() {
    _service = new BackgroundScreenCaptureService(_ => _provider, 5000, NullLogger<BackgroundScreenCaptureService>.Instance);
  }

  public void Dispose() => _service.Dispose();

  [Fact]
  public async Task ARequestStartsTheNextCaptureBeforeTheIntervalEnds() {
    _service.StartCapture("s1", "d1");
    await WaitForAsync(() => _provider.Calls >= 1);
    var calls = _provider.Calls;
    await Task.Delay(100);

    _service.RequestCapture("s1").Should().BeTrue();
    var sw = Stopwatch.StartNew();
    await WaitForAsync(() => _provider.Calls > calls, 2000);

    _provider.Calls.Should().BeGreaterThan(calls);
    sw.ElapsedMilliseconds.Should().BeLessThan(1000, "the interval is 5000 ms");
  }

  [Fact]
  public async Task CapturesNeverRunAtTheSameTimeEvenWithManyRequests() {
    _service.StartCapture("s1", "d1");
    await WaitForAsync(() => _provider.Calls >= 1);

    for (var i = 0; i < 20; i++) {
      _service.RequestCapture("s1");
      await Task.Delay(5);
    }

    await Task.Delay(200);
    _provider.MaxConcurrent.Should().Be(1);
  }

  [Fact]
  public async Task ARequestToAPausedLoopStartsItAgain() {
    using var service = new BackgroundScreenCaptureService(_ => _provider, 50, NullLogger<BackgroundScreenCaptureService>.Instance) {
      IdleStopMsForTests = 200
    };
    service.StartCapture("s1", "d1");
    await WaitForAsync(() => service.CaptureLoopCounts.Paused == 1);
    var calls = _provider.Calls;

    service.RequestCapture("s1").Should().BeTrue();
    await WaitForAsync(() => _provider.Calls > calls);

    _provider.Calls.Should().BeGreaterThan(calls);
  }

  [Fact]
  public void ARequestForAnUnknownOrEmptySessionIsFalse() {
    _service.RequestCapture("none").Should().BeFalse();
    _service.RequestCapture(" ").Should().BeFalse();
  }

  private static async Task WaitForAsync(Func<bool> condition, int timeoutMs = 3000) {
    var sw = Stopwatch.StartNew();
    while (!condition() && sw.ElapsedMilliseconds < timeoutMs) await Task.Delay(10);
  }

  private sealed class CountingProvider : IAdbScreenCaptureProvider {
    private int _calls;
    private int _running;
    private int _maxConcurrent;

    public int Calls => Volatile.Read(ref _calls);
    public int MaxConcurrent => Volatile.Read(ref _maxConcurrent);

    public async Task<byte[]?> CaptureScreenshotPngAsync(CancellationToken ct) {
      var n = Interlocked.Increment(ref _calls);
      var running = Interlocked.Increment(ref _running);
      int seen;
      while (running > (seen = Volatile.Read(ref _maxConcurrent))) {
        if (Interlocked.CompareExchange(ref _maxConcurrent, running, seen) == seen) break;
      }

      await Task.Delay(10, ct).ConfigureAwait(false);
      Interlocked.Decrement(ref _running);
      using var bmp = new System.Drawing.Bitmap(2, 2);
      bmp.SetPixel(0, 0, System.Drawing.Color.FromArgb(255, n % 256, 0, 0));
      using var ms = new System.IO.MemoryStream();
      bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
      return ms.ToArray();
    }
  }
}

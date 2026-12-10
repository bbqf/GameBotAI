#pragma warning disable CA2007 // test code: no ConfigureAwait
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Emulator.Session;
using GameBot.Service.Services;
using GameBot.Service.Services.SequenceExecution;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameBot.UnitTests.Sequences;

/// <summary>
/// Feature 229 (T027): a sequence run holds a capture activity lease, so the capture loop does not pause during a
/// step that reads no frame, such as a long delay.
/// </summary>
public sealed class SequenceExecutionCaptureLeaseTests : IDisposable {
  private const int IdleMs = 200;
  private readonly BackgroundScreenCaptureService _capture;

  public SequenceExecutionCaptureLeaseTests() {
    _capture = new BackgroundScreenCaptureService(_ => new PngProvider(), 50, NullLogger<BackgroundScreenCaptureService>.Instance) {
      IdleStopMsForTests = IdleMs
    };
    _capture.StartCapture("s1", "d1");
  }

  public void Dispose() => _capture.Dispose();

  [Fact]
  public async Task RunLeaseKeepsTheLoopActiveUntilTheRunEnds() {
    var service = CreateService(_capture);

    using (service.AcquireCaptureLease("s1", dryRun: false)) {
      await Task.Delay(IdleMs * 3);
      _capture.CaptureLoopCounts.Should().Be((1, 0), "the run holds a lease during a long delay step");
    }

    await WaitForAsync(() => _capture.CaptureLoopCounts.Paused == 1);
    _capture.CaptureLoopCounts.Should().Be((0, 1));
  }

  [Fact]
  public void DryRunOpensNoLease() {
    CreateService(_capture).AcquireCaptureLease("s1", dryRun: true).Should().BeNull();
  }

  [Fact]
  public void ServiceWithNoCaptureServiceOpensNoLease() {
    CreateService(null).AcquireCaptureLease("s1", dryRun: false).Should().BeNull();
  }

  private static SequenceExecutionService CreateService(BackgroundScreenCaptureService? capture) =>
    new(
      runner: null!, evalSvc: null!, imageVisibleConditionAdapter: null!, imageRepository: null!,
      executionLogService: null!, commandRepository: null!, sequenceRepository: null!, commandExecutor: null!,
      selfRescheduleCoordinator: null!, sessionManager: null!, ensureGameRunning: null!,
      ensureEmulatorRunning: null!, sessionService: null!, ocrOffsetResolver: null!, captureService: capture);

  private static async Task WaitForAsync(Func<bool> condition, int timeoutMs = 3000) {
    var sw = Stopwatch.StartNew();
    while (!condition() && sw.ElapsedMilliseconds < timeoutMs) await Task.Delay(10);
  }

  private sealed class PngProvider : IAdbScreenCaptureProvider {
    private static readonly byte[] Png = Create();

    public Task<byte[]?> CaptureScreenshotPngAsync(CancellationToken ct) => Task.FromResult<byte[]?>(Png);

    private static byte[] Create() {
      using var bmp = new System.Drawing.Bitmap(2, 2);
      using var ms = new System.IO.MemoryStream();
      bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
      return ms.ToArray();
    }
  }
}

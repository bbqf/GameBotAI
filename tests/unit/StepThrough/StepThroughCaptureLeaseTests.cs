#pragma warning disable CA2007 // test code: no ConfigureAwait
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Emulator.Session;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static GameBot.UnitTests.StepThrough.StepThroughServiceRig;

namespace GameBot.UnitTests.StepThrough;

/// <summary>Feature 229 (T038): an open step-through keeps the capture loop of its game session active.</summary>
public sealed class StepThroughCaptureLeaseTests : IDisposable {
  private const int IdleMs = 200;
  private readonly BackgroundScreenCaptureService _capture;

  public StepThroughCaptureLeaseTests() {
    _capture = new BackgroundScreenCaptureService(_ => new PngProvider(), 50, NullLogger<BackgroundScreenCaptureService>.Instance) {
      IdleStopMsForTests = IdleMs
    };
    _capture.StartCapture(GameSessionId, Serial);
  }

  public void Dispose() => _capture.Dispose();

  [Fact]
  public async Task OpenStepThroughKeepsTheLoopActiveAndEndReleasesIt() {
    var rig = new StepThroughServiceRig(_capture);
    var id = await rig.StartAsync(await rig.SeedAsync("one", Cmd(0, "a")));

    await Task.Delay(IdleMs * 3);
    _capture.CaptureLoopCounts.Should().Be((1, 0), "the open step-through holds a lease");

    await rig.Service.EndAsync(id);
    await rig.Service.EndAsync(id);

    await WaitForAsync(() => _capture.CaptureLoopCounts.Paused == 1);
    _capture.CaptureLoopCounts.Should().Be((0, 1));
  }

  [Fact]
  public async Task ExpiredStepThroughReleasesTheLease() {
    var rig = new StepThroughServiceRig(_capture);
    _ = await rig.StartAsync(await rig.SeedAsync("one", Cmd(0, "a")));
    rig.Time.Advance(GameBot.Service.Services.StepThrough.StepThroughService.LeaseDuration + TimeSpan.FromSeconds(1));

    (await rig.Service.SweepExpiredAsync()).Should().Be(1);

    await WaitForAsync(() => _capture.CaptureLoopCounts.Paused == 1);
    _capture.CaptureLoopCounts.Should().Be((0, 1));
  }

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

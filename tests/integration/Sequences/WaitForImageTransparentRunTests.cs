using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Sessions;
using GameBot.UnitTests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameBot.IntegrationTests.Sequences;

/// <summary>
/// Feature 232 (issue #462): a <c>WaitForImage</c> step through the real capture loop while the fake device
/// returns fully transparent captures. A transparent capture is never a frame, so the step does not read a
/// score of 0 from it, and a wait "until absent" does not count it as an absent capture.
/// </summary>
[Collection("ConfigIsolation")]
public sealed class WaitForImageTransparentRunTests : IDisposable {
  private const int FrameMaxAgeMs = 1000;
  private static readonly byte[] TransparentPng = TransparentPngFactory.Transparent();
  private readonly WaitForImageCaptureTestHost _host = new(services =>
    services.PostConfigure<DeviceLivenessOptions>(o => o.FrameMaxAgeMs = FrameMaxAgeMs));

  public void Dispose() {
    _host.Dispose();
    GC.SuppressFinalize(this);
  }

  private async Task WaitForTransparentAsync(string sessionId) {
    var sw = System.Diagnostics.Stopwatch.StartNew();
    while (sw.ElapsedMilliseconds < 5000) {
      if (_host.CaptureService.GetTransparentState(sessionId) is { CountSinceFrame: > 0 }) return;
      await Task.Delay(20).ConfigureAwait(false);
    }
  }

  [Fact]
  public async Task AWaitWithATransparentPeriodInItsTimeoutDetectsTheImage() {
    await _host.UploadImageAsync(WaitForImageCaptureTestHost.ImageId, _host.ReferencePngBase64).ConfigureAwait(true);
    _host.Provider.SetFrame(_host.NoImageFramePng);
    var sessionId = await _host.CreateSessionAsync().ConfigureAwait(true);
    (await _host.WaitForFirstFrameAsync(sessionId).ConfigureAwait(true)).Should().BeTrue();
    var sequenceId = await _host.CreateInlineWaitSequenceAsync(WaitForImageCaptureTestHost.ImageId, 8000, 0.85).ConfigureAwait(true);

    _host.Provider.SetFrame(TransparentPng);
    await WaitForTransparentAsync(sessionId).ConfigureAwait(true);
    var run = _host.ExecuteSequenceFirstStepAsync(sequenceId, sessionId);
    await Task.Delay(2000).ConfigureAwait(true);
    _host.Provider.SetFrame(_host.ImageFramePng);
    var (step, _) = await run.ConfigureAwait(true);

    step.GetProperty("actionOutcome").GetString().Should().Be("image_detected");
    step.GetProperty("transparentCaptureCount").GetInt32().Should().BeGreaterThan(0);
  }

  [Fact]
  public async Task AWaitWhoseTimeoutEndsInATransparentPeriodGivesTheReasonCaptureTransparent() {
    await _host.UploadImageAsync(WaitForImageCaptureTestHost.ImageId, _host.ReferencePngBase64).ConfigureAwait(true);
    _host.Provider.SetFrame(_host.NoImageFramePng);
    var sessionId = await _host.CreateSessionAsync().ConfigureAwait(true);
    (await _host.WaitForFirstFrameAsync(sessionId).ConfigureAwait(true)).Should().BeTrue();
    var sequenceId = await _host.CreateInlineWaitSequenceAsync(WaitForImageCaptureTestHost.ImageId, 2500, 0.85).ConfigureAwait(true);

    _host.Provider.SetFrame(TransparentPng);
    await WaitForTransparentAsync(sessionId).ConfigureAwait(true);
    var (step, _) = await _host.ExecuteSequenceFirstStepAsync(sequenceId, sessionId).ConfigureAwait(true);

    step.GetProperty("actionOutcome").GetString().Should().Be("timeout_elapsed");
    var details = step.GetProperty("waitForImageDetails");
    details.GetProperty("staleReason").GetString().Should().Be("capture_transparent");
    step.GetProperty("transparentCaptureCount").GetInt32().Should().BeGreaterThan(0);
  }

  [Fact]
  public async Task AWaitUntilAbsentDoesNotCountTransparentCapturesAsAbsentCaptures() {
    await _host.UploadImageAsync(WaitForImageCaptureTestHost.ImageId, _host.ReferencePngBase64).ConfigureAwait(true);
    _host.Provider.SetFrame(_host.ImageFramePng);
    var sessionId = await _host.CreateSessionAsync().ConfigureAwait(true);
    (await _host.WaitForFirstFrameAsync(sessionId).ConfigureAwait(true)).Should().BeTrue();
    var sequenceId = await _host.CreateInlineWaitSequenceAsync(WaitForImageCaptureTestHost.ImageId, 2500, 0.85, "absent").ConfigureAwait(true);

    _host.Provider.SetFrame(TransparentPng);
    await WaitForTransparentAsync(sessionId).ConfigureAwait(true);
    var (step, _) = await _host.ExecuteSequenceFirstStepAsync(sequenceId, sessionId).ConfigureAwait(true);

    // The image is on the last normal frame. Before the fix, two transparent frames read as two absent captures.
    step.GetProperty("actionOutcome").GetString().Should().NotBe("image_absent");
  }
}

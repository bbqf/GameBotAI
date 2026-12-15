using GameBot.Domain.Sessions;

namespace GameBot.Service.Services.Liveness;

/// <summary>
/// The result of <see cref="TransparentCaptureRetry.CaptureAsync"/> (feature 232).
/// </summary>
/// <param name="Png">The normal capture, or null when all attempts were fully transparent.</param>
/// <param name="TransparentCount">The count of fully transparent attempts.</param>
/// <param name="AllTransparent">True when no normal capture came in the wait limit.</param>
#pragma warning disable CA1819 // Png is the PNG snapshot of one capture
internal sealed record TransparentCaptureResult(byte[]? Png, int TransparentCount, bool AllTransparent);
#pragma warning restore CA1819

/// <summary>
/// A direct capture that discards a fully transparent capture and captures again (feature 232, research R-009).
/// The screenshot endpoint without a capture loop, and the session snapshot endpoint, use it.
/// </summary>
internal static class TransparentCaptureRetry {
  /// <summary>
  /// Captures until the PNG is not fully transparent, or until <paramref name="transparentWaitMs"/> passed.
  /// Each attempt has its own <paramref name="captureTimeoutMs"/> limit. A timed-out attempt throws
  /// <see cref="OperationCanceledException"/> to the caller, as a direct capture does. A transparent attempt
  /// waits <c>max(50, intervalMs)</c> and captures again.
  /// </summary>
  /// <param name="capture">Gives one capture as PNG bytes.</param>
  /// <param name="transparentWaitMs">The longest time to wait for a normal capture. 0 gives only one attempt.</param>
  /// <param name="intervalMs">The pause between two attempts.</param>
  /// <param name="captureTimeoutMs">The time limit of one attempt.</param>
  /// <param name="clock">The clock of the wait.</param>
  /// <param name="ct">Cancellation token of the caller.</param>
  public static async Task<TransparentCaptureResult> CaptureAsync(
      Func<CancellationToken, Task<byte[]>> capture,
      int transparentWaitMs,
      int intervalMs,
      int captureTimeoutMs,
      TimeProvider clock,
      CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(capture);
    ArgumentNullException.ThrowIfNull(clock);
    var start = clock.GetUtcNow();
    var transparent = 0;
    while (true) {
      byte[] png;
      using (var limit = CancellationTokenSource.CreateLinkedTokenSource(ct)) {
        limit.CancelAfter(Math.Max(1, captureTimeoutMs));
        png = await capture(limit.Token).WaitAsync(limit.Token).ConfigureAwait(false);
      }

      if (!IsTransparent(png)) return new TransparentCaptureResult(png, transparent, false);

      transparent++;
      if ((clock.GetUtcNow() - start).TotalMilliseconds >= transparentWaitMs) {
        return new TransparentCaptureResult(null, transparent, true);
      }

      await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(50, intervalMs)), clock, ct).ConfigureAwait(false);
    }
  }

  private static bool IsTransparent(byte[] png) =>
    OperatingSystem.IsWindows() && TransparentFrameDetector.IsFullyTransparentPng(png);
}

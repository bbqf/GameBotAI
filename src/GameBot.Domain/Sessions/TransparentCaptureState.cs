using System;
using System.Runtime.Versioning;

namespace GameBot.Domain.Sessions;

/// <summary>
/// The transparent capture data of one capture loop (feature 232). The loop owns it and replaces it with a new
/// record at each change.
/// </summary>
/// <param name="TotalCount">All transparent captures since the start of the loop. It never decreases.</param>
/// <param name="CountSinceFrame">Transparent captures since the newest normal frame.</param>
/// <param name="FirstAt">The time of the first transparent capture since the newest normal frame. Null when the count is 0.</param>
/// <param name="LastAt">The time of the newest transparent capture since the newest normal frame. Null when the count is 0.</param>
public sealed record TransparentCaptureState(long TotalCount, int CountSinceFrame, DateTimeOffset? FirstAt, DateTimeOffset? LastAt) {
  /// <summary>The state of a new loop.</summary>
  public static TransparentCaptureState Empty { get; } = new(0, 0, null, null);

  /// <summary>The state after a transparent capture at the given time.</summary>
  public TransparentCaptureState WithTransparent(DateTimeOffset now) =>
    new(TotalCount + 1, CountSinceFrame + 1, FirstAt ?? now, now);

  /// <summary>The state after a normal capture or an idle pause. The total count stays.</summary>
  public TransparentCaptureState WithNormal() => new(TotalCount, 0, null, null);

  /// <summary>
  /// True when a transparent capture came after the frame: <see cref="LastAt"/> is set and the frame is null or
  /// older than <see cref="LastAt"/>.
  /// </summary>
  [SupportedOSPlatform("windows")]
  public bool IsNewerThan(CachedFrame? frame) =>
    LastAt is { } last && (frame is null || last > frame.Timestamp);
}

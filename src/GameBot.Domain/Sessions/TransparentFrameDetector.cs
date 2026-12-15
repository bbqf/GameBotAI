using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GameBot.Domain.Sessions;

/// <summary>
/// Finds a fully transparent capture (feature 232, issue #462). An emulator sometimes returns a screenshot in
/// which each pixel has the alpha value 0. The decision uses the pixels, not the size of the PNG.
/// </summary>
[SupportedOSPlatform("windows")]
public static class TransparentFrameDetector {
  /// <summary>
  /// True only when the pixel format has an alpha channel and each pixel has the alpha value 0.
  /// A normal frame ends the check at the first opaque pixel.
  /// </summary>
  /// <param name="bitmap">The decoded capture.</param>
  public static bool IsFullyTransparent(Bitmap bitmap) {
    ArgumentNullException.ThrowIfNull(bitmap);
    if (!Image.IsAlphaPixelFormat(bitmap.PixelFormat)) return false;
    if (bitmap.Width <= 0 || bitmap.Height <= 0) return false;

    var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
    var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
    try {
      var rowBytes = bitmap.Width * 4;
      var row = new byte[rowBytes];
      for (var y = 0; y < bitmap.Height; y++) {
        var rowPtr = IntPtr.Add(data.Scan0, y * data.Stride);
        Marshal.Copy(rowPtr, row, 0, rowBytes);
        for (var i = 3; i < rowBytes; i += 4) {
          if (row[i] != 0) return false;
        }
      }

      return true;
    }
    finally {
      bitmap.UnlockBits(data);
    }
  }

  /// <summary>
  /// Decodes a PNG and calls <see cref="IsFullyTransparent(Bitmap)"/>. An empty array, or bytes that are not a PNG, give false.
  /// </summary>
  /// <param name="png">The PNG bytes.</param>
  public static bool IsFullyTransparentPng(byte[]? png) {
    if (png is not { Length: > 0 }) return false;
    try {
      using var ms = new MemoryStream(png, writable: false);
      using var bitmap = new Bitmap(ms);
      return IsFullyTransparent(bitmap);
    }
    catch (ArgumentException) {
      return false;
    }
    catch (ExternalException) {
      return false;
    }
  }
}

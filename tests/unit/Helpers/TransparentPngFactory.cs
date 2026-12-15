using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.Versioning;

namespace GameBot.UnitTests.Helpers;

/// <summary>Makes PNG test data for the transparent capture tests (feature 232).</summary>
[SupportedOSPlatform("windows")]
internal static class TransparentPngFactory {
  /// <summary>A PNG with the alpha format and all pixels transparent.</summary>
  public static byte[] Transparent(int width = 540, int height = 960) {
    using var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(bmp)) {
      g.Clear(Color.Transparent);
    }

    return Save(bmp);
  }

  /// <summary>A PNG with the alpha format and all pixels in one opaque color.</summary>
  public static byte[] Opaque(Color color, int width = 540, int height = 960) {
    using var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(bmp)) {
      g.Clear(Color.FromArgb(255, color));
    }

    return Save(bmp);
  }

  /// <summary>A transparent PNG that has alpha 1 at one pixel.</summary>
  public static byte[] TransparentWithOnePixel(int x, int y, int width = 540, int height = 960) {
    using var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(bmp)) {
      g.Clear(Color.Transparent);
    }

    bmp.SetPixel(x, y, Color.FromArgb(1, 255, 255, 255));
    return Save(bmp);
  }

  /// <summary>A PNG with no alpha channel.</summary>
  public static byte[] RgbNoAlpha(int width, int height) {
    using var bmp = new Bitmap(width, height, PixelFormat.Format24bppRgb);
    using (var g = Graphics.FromImage(bmp)) {
      g.Clear(Color.Black);
    }

    return Save(bmp);
  }

  private static byte[] Save(Bitmap bmp) {
    using var ms = new MemoryStream();
    bmp.Save(ms, ImageFormat.Png);
    return ms.ToArray();
  }
}

using System.Globalization;
using GameBot.Domain.Emulators;

namespace GameBot.Emulator.LdPlayer;

/// <summary>Builds the options of <c>ldconsole modify</c> from a settings change (feature 234, research.md R-005, R-006).</summary>
public static class LdModifyArguments {
  /// <summary>Builds the options for the changed values. The frame rate is not part of <c>modify</c>.</summary>
  /// <param name="current">The settings that the instance has now. It gives the other part of a size.</param>
  /// <param name="change">The changed values. A null value is no change.</param>
  /// <returns>The options, or an empty text when no option is needed.</returns>
  public static string Build(EmulatorSettings current, EmulatorSettings change) {
    ArgumentNullException.ThrowIfNull(current);
    ArgumentNullException.ThrowIfNull(change);
    var parts = new List<string>();
    if (change.Width is not null || change.Height is not null || change.Dpi is not null) {
      var width = change.Width ?? current.Width;
      var height = change.Height ?? current.Height;
      var dpi = change.Dpi ?? current.Dpi;
      if (width is int w && height is int h && dpi is int d) {
        parts.Add(string.Create(CultureInfo.InvariantCulture, $"--resolution {w},{h},{d}"));
      }
    }
    if (change.CpuCores is int cpu) parts.Add(string.Create(CultureInfo.InvariantCulture, $"--cpu {cpu}"));
    if (change.MemoryMb is int memory) parts.Add(string.Create(CultureInfo.InvariantCulture, $"--memory {memory}"));
    if (change.LockWindow is bool lockWindow) parts.Add("--lockwindow " + Flag(lockWindow));
    if (change.AutoRotate is bool autoRotate) parts.Add("--autorotate " + Flag(autoRotate));
    if (change.Root is bool root) parts.Add("--root " + Flag(root));
    return string.Join(' ', parts);
  }

  /// <summary>Builds the options for a new device identity. The manufacturer and the model stay.</summary>
  public static string NewIdentity() => "--imei auto --imsi auto --simserial auto --androidid auto --mac auto";

  private static string Flag(bool value) => value ? "1" : "0";

  /// <summary>Gives the names of the settings that differ between a change and the settings that were read.</summary>
  /// <param name="change">The requested values.</param>
  /// <param name="actual">The values that the instance has.</param>
  /// <returns>The names of the values that are not as requested.</returns>
  public static IReadOnlyList<string> Differences(EmulatorSettings change, EmulatorSettings actual) {
    ArgumentNullException.ThrowIfNull(change);
    ArgumentNullException.ThrowIfNull(actual);
    var names = new List<string>();
    void Check<T>(string name, T? wanted, T? have) where T : struct {
      if (wanted is not null && have is not null && !wanted.Value.Equals(have.Value)) names.Add(name);
    }
    Check("width", change.Width, actual.Width);
    Check("height", change.Height, actual.Height);
    Check("dpi", change.Dpi, actual.Dpi);
    Check("cpu", change.CpuCores, actual.CpuCores);
    Check("memory", change.MemoryMb, actual.MemoryMb);
    Check("frame rate", change.FrameRate, actual.FrameRate);
    Check("lock window", change.LockWindow, actual.LockWindow);
    Check("auto rotate", change.AutoRotate, actual.AutoRotate);
    Check("root", change.Root, actual.Root);
    return names;
  }
}

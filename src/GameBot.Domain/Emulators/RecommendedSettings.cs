using System.Globalization;

namespace GameBot.Domain.Emulators;

/// <summary>One setting of an instance that is not the recommended value.</summary>
/// <param name="Name">The setting name, for example <c>memory</c>.</param>
/// <param name="Actual">The value of the instance as text, or "not known".</param>
/// <param name="Expected">The recommended value as text.</param>
public sealed record SettingDifference(string Name, string Actual, string Expected);

/// <summary>The recommended settings and the comparison with an instance (feature 234, FR-006, FR-021).</summary>
public static class RecommendedSettings {
  /// <summary>The text for a value that GameBot cannot read.</summary>
  public const string NotKnown = "not known";

  /// <summary>The default recommended settings (FR-021).</summary>
  public static EmulatorSettings Defaults { get; } = new() {
    Width = 540,
    Height = 960,
    Dpi = 240,
    CpuCores = 4,
    MemoryMb = 4096,
    FrameRate = 30,
    LockWindow = true,
    AutoRotate = true,
    Root = false
  };

  /// <summary>Gives the differences between the settings of an instance and the recommended settings.</summary>
  /// <param name="actual">The settings of the instance.</param>
  /// <param name="recommended">The recommended settings.</param>
  /// <param name="capabilities">The capabilities of the type. A setting that the type does not support is not compared.</param>
  /// <returns>An empty list when the instance has the recommended settings.</returns>
  public static IReadOnlyList<SettingDifference> Compare(EmulatorSettings actual, EmulatorSettings recommended, EmulatorCapabilities capabilities) {
    ArgumentNullException.ThrowIfNull(actual);
    ArgumentNullException.ThrowIfNull(recommended);
    var list = new List<SettingDifference>();
    if (capabilities.HasFlag(EmulatorCapabilities.ReadSettings)) {
      Add(list, "width", actual.Width, recommended.Width);
      Add(list, "height", actual.Height, recommended.Height);
      Add(list, "dpi", actual.Dpi, recommended.Dpi);
      Add(list, "cpu", actual.CpuCores, recommended.CpuCores);
      Add(list, "memory", actual.MemoryMb, recommended.MemoryMb);
      if (capabilities.HasFlag(EmulatorCapabilities.FrameRate)) Add(list, "frame rate", actual.EffectiveFrameRate, recommended.FrameRate);
      Add(list, "lock window", actual.LockWindow, recommended.LockWindow);
      Add(list, "auto rotate", actual.AutoRotate, recommended.AutoRotate);
      if (capabilities.HasFlag(EmulatorCapabilities.Root)) Add(list, "root", actual.Root, recommended.Root);
    }
    return list;
  }

  /// <summary>Checks each value of a settings change against the limits.</summary>
  /// <param name="settings">The settings. A null value is not checked.</param>
  /// <param name="limits">The limits of the type.</param>
  /// <param name="allowGlobalFrameRate">True when a frame rate of 0 is allowed.</param>
  /// <returns>A map of field name to problem sentence. Empty when all values are good.</returns>
  public static IReadOnlyDictionary<string, string> Validate(EmulatorSettings settings, EmulatorLimits limits, bool allowGlobalFrameRate = false) {
    ArgumentNullException.ThrowIfNull(settings);
    ArgumentNullException.ThrowIfNull(limits);
    var errors = new Dictionary<string, string>(StringComparer.Ordinal);
    if (settings.Width is int w && (w < limits.SizeMin || w > limits.SizeMax)) errors["width"] = $"Use a width from {limits.SizeMin} to {limits.SizeMax}.";
    if (settings.Height is int h && (h < limits.SizeMin || h > limits.SizeMax)) errors["height"] = $"Use a height from {limits.SizeMin} to {limits.SizeMax}.";
    if (settings.Dpi is int d && (d < limits.DpiMin || d > limits.DpiMax)) errors["dpi"] = $"Use a DPI from {limits.DpiMin} to {limits.DpiMax}.";
    if (settings.CpuCores is int c && (c < limits.CpuCoresMin || c > limits.CpuCoresMax)) errors["cpuCores"] = $"Use 1 to {limits.CpuCoresMax} CPU cores.";
    if (settings.MemoryMb is int m && !limits.AllowedMemoryMb.Contains(m)) errors["memoryMb"] = "Use one of these values: " + string.Join(", ", limits.AllowedMemoryMb) + ".";
    if (settings.FrameRate is int f && !limits.AllowedFrameRates.Contains(f) && !(allowGlobalFrameRate && f == 0)) {
      errors["frameRate"] = "Use one of these values: " + string.Join(", ", limits.AllowedFrameRates) + ".";
    }
    return errors;
  }

  private static void Add(List<SettingDifference> list, string name, int? actual, int? expected) {
    if (expected is null) return;
    if (actual is null) list.Add(new SettingDifference(name, NotKnown, expected.Value.ToString(CultureInfo.InvariantCulture)));
    else if (actual != expected) list.Add(new SettingDifference(name, actual.Value.ToString(CultureInfo.InvariantCulture), expected.Value.ToString(CultureInfo.InvariantCulture)));
  }

  private static void Add(List<SettingDifference> list, string name, bool? actual, bool? expected) {
    if (expected is null) return;
    if (actual is null) list.Add(new SettingDifference(name, NotKnown, Text(expected.Value)));
    else if (actual != expected) list.Add(new SettingDifference(name, Text(actual.Value), Text(expected.Value)));
  }

  private static string Text(bool value) => value ? "on" : "off";
}

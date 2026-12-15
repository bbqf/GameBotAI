using System.Text.Json.Serialization;

namespace GameBot.Domain.Emulators;

/// <summary>
/// The nine settings of an emulator instance (feature 234, data-model.md). A null value means "not known" when GameBot
/// reads it, and "no change" when GameBot writes it.
/// </summary>
public sealed record EmulatorSettings {
  /// <summary>The screen width in pixels.</summary>
  public int? Width { get; init; }

  /// <summary>The screen height in pixels.</summary>
  public int? Height { get; init; }

  /// <summary>The screen density in DPI.</summary>
  public int? Dpi { get; init; }

  /// <summary>The number of CPU cores.</summary>
  public int? CpuCores { get; init; }

  /// <summary>The memory in MB.</summary>
  public int? MemoryMb { get; init; }

  /// <summary>The frame rate. A value of 0 from a read means that the instance uses the global value.</summary>
  public int? FrameRate { get; init; }

  /// <summary>True when the window size is locked.</summary>
  public bool? LockWindow { get; init; }

  /// <summary>True when the screen rotates by itself.</summary>
  public bool? AutoRotate { get; init; }

  /// <summary>True when root access is on.</summary>
  public bool? Root { get; init; }

  /// <summary>The global frame rate of the emulator type. Only a read sets it. It is not part of the stored data.</summary>
  [JsonIgnore]
  public int? GlobalFrameRate { get; init; }

  /// <summary>The frame rate that the instance really uses: <see cref="FrameRate"/>, or the global value when it is 0.</summary>
  [JsonIgnore]
  public int? EffectiveFrameRate => FrameRate == 0 ? GlobalFrameRate : FrameRate;

  /// <summary>True when GameBot knows none of the settings.</summary>
  [JsonIgnore]
  public bool IsUnknown =>
    Width is null && Height is null && Dpi is null && CpuCores is null && MemoryMb is null && FrameRate is null
    && LockWindow is null && AutoRotate is null && Root is null;
}

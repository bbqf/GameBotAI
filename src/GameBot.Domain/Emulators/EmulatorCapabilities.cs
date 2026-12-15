namespace GameBot.Domain.Emulators;

/// <summary>The functions that an emulator type supports (feature 234, research.md R-002).</summary>
[Flags]
public enum EmulatorCapabilities {
  /// <summary>No function.</summary>
  None = 0,

  /// <summary>Start an instance.</summary>
  Start = 1,

  /// <summary>Stop an instance.</summary>
  Stop = 2,

  /// <summary>Restart an instance.</summary>
  Reboot = 4,

  /// <summary>Read the settings of an instance.</summary>
  ReadSettings = 8,

  /// <summary>Write the settings of a stopped instance.</summary>
  WriteSettings = 16,

  /// <summary>Make an empty instance.</summary>
  Create = 32,

  /// <summary>Copy an instance.</summary>
  Copy = 64,

  /// <summary>Delete an instance.</summary>
  Delete = 128,

  /// <summary>Read and set root access.</summary>
  Root = 256,

  /// <summary>Give a copy a new device identity.</summary>
  NewIdentity = 512,

  /// <summary>Set the frame rate of one instance.</summary>
  FrameRate = 1024
}

/// <summary>The allowed values of the settings of one emulator type (data-model.md).</summary>
public sealed record EmulatorLimits {
  /// <summary>The allowed memory values in MB.</summary>
  public IReadOnlyList<int> AllowedMemoryMb { get; init; } = [];

  /// <summary>The smallest number of CPU cores.</summary>
  public int CpuCoresMin { get; init; } = 1;

  /// <summary>The largest number of CPU cores.</summary>
  public int CpuCoresMax { get; init; } = 1;

  /// <summary>The allowed frame rates.</summary>
  public IReadOnlyList<int> AllowedFrameRates { get; init; } = [];

  /// <summary>The smallest DPI.</summary>
  public int DpiMin { get; init; } = 1;

  /// <summary>The largest DPI.</summary>
  public int DpiMax { get; init; } = 1;

  /// <summary>The smallest width or height.</summary>
  public int SizeMin { get; init; } = 1;

  /// <summary>The largest width or height.</summary>
  public int SizeMax { get; init; } = 1;

  /// <summary>The largest length of a name.</summary>
  public int NameMaxLength { get; init; } = 40;

  /// <summary>The characters that a name must not have.</summary>
  public string NameForbiddenCharacters { get; init; } = ",\"\\/:*?<>|";

  /// <summary>The limits of LDPlayer.</summary>
  public static EmulatorLimits LdPlayer { get; } = new() {
    AllowedMemoryMb = [256, 512, 768, 1024, 1536, 2048, 4096, 8192],
    CpuCoresMin = 1,
    CpuCoresMax = 4,
    AllowedFrameRates = [20, 30, 40, 60],
    DpiMin = 120,
    DpiMax = 640,
    SizeMin = 320,
    SizeMax = 4096,
    NameMaxLength = 40,
    NameForbiddenCharacters = ",\"\\/:*?<>|"
  };
}

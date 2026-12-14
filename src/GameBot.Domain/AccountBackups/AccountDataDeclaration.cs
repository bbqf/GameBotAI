namespace GameBot.Domain.AccountBackups;

/// <summary>The values of <see cref="AccountDataPath.Location"/> (feature 231, data-model.md).</summary>
public static class AccountDataLocations {
  /// <summary>The private app data folder <c>/data/data/&lt;package&gt;/</c>. Root access is necessary.</summary>
  public const string Private = "private";

  /// <summary>The shared app data folder <c>/sdcard/Android/data/&lt;package&gt;/</c>.</summary>
  public const string Shared = "shared";

  /// <summary>True when the value is <see cref="Private"/> or <see cref="Shared"/>.</summary>
  /// <param name="value">The value to check.</param>
  public static bool IsValid(string? value) => value is Private or Shared;

  /// <summary>Gives the base folder on the device for a location and a package.</summary>
  /// <param name="location">One of the locations.</param>
  /// <param name="packageName">The package name.</param>
  /// <returns>The folder with a trailing slash.</returns>
  public static string BaseFolder(string location, string packageName) =>
    location == Private ? "/data/data/" + packageName + "/" : "/sdcard/Android/data/" + packageName + "/";
}

/// <summary>The values of <see cref="AccountDataDeclaration.Source"/>.</summary>
public static class AccountDataSources {
  /// <summary>The declaration is in the service.</summary>
  public const string BuiltIn = "builtIn";

  /// <summary>A gamepack gave the declaration.</summary>
  public const string Gamepack = "gamepack";
}

/// <summary>One declared path of the account data of a game (data-model.md).</summary>
public sealed record AccountDataPath {
  /// <summary>The location: see <see cref="AccountDataLocations"/>.</summary>
  public string Location { get; init; } = AccountDataLocations.Private;

  /// <summary>The relative path. See <see cref="AccountDataPathRules"/>.</summary>
  public string Path { get; init; } = string.Empty;

  /// <summary>True when a missing file does not stop a backup (FR-031).</summary>
  public bool Optional { get; init; }
}

/// <summary>The account files of one game (FR-010, research.md R-004).</summary>
public sealed record AccountDataDeclaration {
  /// <summary>The largest number of paths in one declaration.</summary>
  public const int MaxPaths = 20;

  /// <summary>The Android package name of the game.</summary>
  public string PackageName { get; init; } = string.Empty;

  /// <summary>The declared paths: 1 to <see cref="MaxPaths"/> items.</summary>
  public IReadOnlyList<AccountDataPath> Paths { get; init; } = [];

  /// <summary>The source: see <see cref="AccountDataSources"/>.</summary>
  public string Source { get; init; } = AccountDataSources.BuiltIn;

  /// <summary>The gamepack name, when the source is a gamepack.</summary>
  public string? GamepackName { get; init; }

  /// <summary>The gamepack version, when the source is a gamepack.</summary>
  public string? GamepackVersion { get; init; }
}

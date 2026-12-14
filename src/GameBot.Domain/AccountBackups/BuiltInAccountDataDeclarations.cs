namespace GameBot.Domain.AccountBackups;

/// <summary>The account data declarations in the service (FR-020). A gamepack declaration replaces a built-in one.</summary>
public static class BuiltInAccountDataDeclarations {
  /// <summary>The package name of Puzzles &amp; Survival.</summary>
  public const string PuzzlesAndSurvivalPackage = "com.global.ztmslg";

  /// <summary>The built-in declarations.</summary>
  public static IReadOnlyList<AccountDataDeclaration> All { get; } = [
    new AccountDataDeclaration {
      PackageName = PuzzlesAndSurvivalPackage,
      Source = AccountDataSources.BuiltIn,
      Paths = [
        new AccountDataPath { Location = AccountDataLocations.Private, Path = "shared_prefs/RIVERSDK_LOGIN_SP_STORAGE.xml", Optional = false },
        new AccountDataPath { Location = AccountDataLocations.Shared, Path = "files/river_sdk/river_login_cache_*", Optional = true }
      ]
    }
  ];

  /// <summary>Gives the built-in declaration of a package, or null.</summary>
  /// <param name="packageName">The package name.</param>
  public static AccountDataDeclaration? Find(string? packageName) =>
    All.FirstOrDefault(d => string.Equals(d.PackageName, packageName, StringComparison.Ordinal));
}

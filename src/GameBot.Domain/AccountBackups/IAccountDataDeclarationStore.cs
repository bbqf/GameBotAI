namespace GameBot.Domain.AccountBackups;

/// <summary>Keeps the account data declarations of the gamepacks and gives the effective declaration (feature 231).</summary>
public interface IAccountDataDeclarationStore {
  /// <summary>Gives the effective declaration of a package: the gamepack declaration, or else the built-in one.</summary>
  /// <param name="packageName">The package name.</param>
  /// <returns>The declaration, or null when no declaration exists.</returns>
  AccountDataDeclaration? GetEffective(string? packageName);

  /// <summary>Gives the effective declaration of each package, ordered by package name.</summary>
  IReadOnlyList<AccountDataDeclaration> ListEffective();

  /// <summary>Replaces the declarations of one gamepack. An empty list removes them.</summary>
  /// <param name="gamepackName">The gamepack name.</param>
  /// <param name="declarations">The new declarations of the gamepack.</param>
  void ReplaceForGamepack(string gamepackName, IReadOnlyList<AccountDataDeclaration> declarations);

  /// <summary>Gives back the declarations of an earlier version of the gamepack, after a rollback.</summary>
  /// <param name="gamepackName">The gamepack name.</param>
  /// <param name="version">The version that is active again.</param>
  void RestoreVersion(string gamepackName, string version);
}

namespace GameBot.Domain.Installs;

/// <summary>
/// Keeps the fingerprints of the games from the gamepacks (feature 230, research.md R-012). File:
/// <c>&lt;data&gt;\config\trusted-game-certificates.json</c>. Only a gamepack apply changes the list.
/// </summary>
public interface ITrustedGameCertificateStore {
  /// <summary>Gives the entries, all or only the entries of one package.</summary>
  IReadOnlyList<TrustedGameCertificate> List(string? packageName = null);

  /// <summary>
  /// Replaces all entries of one gamepack with the given entries. An empty list removes the entries. The store keeps the
  /// replaced entries of an other version as the previous version, for a rollback.
  /// </summary>
  void ReplaceForGamepack(string gamepackName, IReadOnlyList<TrustedGameCertificate> entries);

  /// <summary>
  /// Gives the signature status and the origin that the store recorded for one version of a gamepack (the current or the
  /// previous entries), or null when it has no entry for that version.
  /// </summary>
  (string SignatureStatus, string Origin)? FindTrust(string gamepackName, string version);

  /// <summary>
  /// For a rollback: makes the kept entries of <paramref name="version"/> the current entries of the gamepack, with their
  /// signature status and origin. When the current entries have this version already (a reinstall point), nothing
  /// changes. When the store has no entries of this version, the gamepack has no entries after the call.
  /// </summary>
  void RestoreVersion(string gamepackName, string version);
}

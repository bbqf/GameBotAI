namespace GameBot.Domain.AccountBackups;

/// <summary>
/// The rules of a declared account data path (research.md R-004). The rules keep each copy inside the data folders of
/// the game (FR-011), and make a path safe to put in single quotes in a device command.
/// </summary>
public static class AccountDataPathRules {
  /// <summary>The largest length of a path.</summary>
  public const int MaxLength = 200;

  /// <summary>Checks a declared path. A declared path can have <c>*</c> in its last part and can end with <c>/</c>.</summary>
  /// <param name="path">The path.</param>
  /// <returns>Null when the path is valid, or a sentence that tells the problem.</returns>
  public static string? Validate(string? path) => Check(path, allowPattern: true);

  /// <summary>Checks a real file path (no <c>*</c>, no trailing <c>/</c>), for example a path in a backup.</summary>
  /// <param name="path">The path.</param>
  /// <returns>Null when the path is valid, or a sentence that tells the problem.</returns>
  public static string? ValidateFilePath(string? path) => Check(path, allowPattern: false);

  /// <summary>True when <paramref name="path"/> is a folder path (it ends with <c>/</c>).</summary>
  /// <param name="path">A valid declared path.</param>
  public static bool IsFolder(string path) => path?.EndsWith('/') == true;

  /// <summary>True when the last part of the path has <c>*</c>.</summary>
  /// <param name="path">A valid declared path.</param>
  public static bool IsPattern(string path) => path?.Contains('*', StringComparison.Ordinal) == true;

  /// <summary>
  /// Compares a file name with a pattern of the last part. <c>*</c> matches zero or more characters. The compare is
  /// case-sensitive, the same as the file system of Android.
  /// </summary>
  /// <param name="pattern">The last part of a declared path, for example <c>river_login_cache_*</c>.</param>
  /// <param name="name">A file name.</param>
  /// <returns>True when the name matches.</returns>
  public static bool MatchesPattern(string pattern, string name) {
    ArgumentNullException.ThrowIfNull(pattern);
    ArgumentNullException.ThrowIfNull(name);
    return Match(pattern, 0, name, 0);
  }

  private static bool Match(string p, int pi, string s, int si) {
    while (pi < p.Length) {
      if (p[pi] == '*') {
        // Collapse a run of '*', then try each rest of the name.
        while (pi < p.Length && p[pi] == '*') pi++;
        if (pi == p.Length) return true;
        for (var k = si; k <= s.Length; k++) {
          if (Match(p, pi, s, k)) return true;
        }
        return false;
      }
      if (si >= s.Length || p[pi] != s[si]) return false;
      pi++;
      si++;
    }
    return si == s.Length;
  }

  private static string? Check(string? path, bool allowPattern) {
    if (string.IsNullOrEmpty(path)) return "The path is empty.";
    if (path.Length > MaxLength) return $"The path is longer than {MaxLength} characters.";
    if (path[0] == '/') return "The path must be relative. It must not start with '/'.";
    foreach (var c in path) {
      var ok = c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-' or '/' or '*';
      if (!ok) return $"The path has the character '{c}'. Use only A-Z, a-z, 0-9, '.', '_', '-', '/', and '*'.";
    }

    var isFolder = path.EndsWith('/');
    if (isFolder && !allowPattern) return "The path must be a file, not a folder.";
    var parts = (isFolder ? path[..^1] : path).Split('/');
    for (var i = 0; i < parts.Length; i++) {
      var part = parts[i];
      if (part.Length == 0) return "The path has an empty part.";
      if (part is "." or "..") return "The path must not have '.' or '..' parts.";
      if (part.Contains('*', StringComparison.Ordinal)) {
        if (!allowPattern) return "The path must not have '*'.";
        if (i != parts.Length - 1 || isFolder) return "Only the last part of the path can have '*'.";
      }
    }
    return null;
  }
}

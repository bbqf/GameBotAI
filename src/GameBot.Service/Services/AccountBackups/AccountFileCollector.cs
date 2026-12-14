using GameBot.Domain.AccountBackups;

namespace GameBot.Service.Services.AccountBackups;

/// <summary>One real account file on a device.</summary>
/// <param name="Location">The location.</param>
/// <param name="Path">The relative path, with no <c>*</c>.</param>
internal sealed record AccountDeviceFile(string Location, string Path);

/// <summary>The result of <see cref="AccountFileCollector.CollectAsync"/>.</summary>
/// <param name="Files">The real files, in the order of the declaration.</param>
/// <param name="MissingRequired">The required declared paths with no file.</param>
internal sealed record AccountFileCollection(IReadOnlyList<AccountDeviceFile> Files, IReadOnlyList<string> MissingRequired);

/// <summary>Expands the declared paths of a game to the real files on a device (research.md R-004, FR-031).</summary>
internal static class AccountFileCollector {
  /// <summary>
  /// Finds the real files of each declared path: a fixed path, a <c>*</c> pattern in the last part, or a folder (all files,
  /// also in sub-folders).
  /// </summary>
  /// <param name="shell">The device shell.</param>
  /// <param name="declaration">The declaration.</param>
  /// <param name="ct">Cancels the work.</param>
  /// <returns>The files and the missing required paths.</returns>
  /// <exception cref="AccountJobFailedException"><c>copy_failed</c> when the device does not answer or a declaration gives more than 200 files.</exception>
  public static async Task<AccountFileCollection> CollectAsync(IAccountDeviceShell shell, AccountDataDeclaration declaration, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(shell);
    ArgumentNullException.ThrowIfNull(declaration);
    var files = new List<AccountDeviceFile>();
    var missing = new List<string>();
    foreach (var declared in declaration.Paths) {
      var found = await FindAsync(shell, declaration.PackageName, declared, ct).ConfigureAwait(false);
      if (found.Count == 0) {
        if (!declared.Optional) missing.Add(declared.Location + ":" + declared.Path);
        continue;
      }
      foreach (var path in found) {
        if (!files.Exists(f => f.Location == declared.Location && f.Path == path)) files.Add(new AccountDeviceFile(declared.Location, path));
      }
    }
    if (files.Count > AccountBackup.MaxFiles) {
      throw new AccountJobFailedException(AccountErrorCodes.CopyFailed, $"The declaration gives {files.Count} files. The limit is {AccountBackup.MaxFiles}.");
    }
    return new AccountFileCollection(files, missing);
  }

  private static async Task<IReadOnlyList<string>> FindAsync(IAccountDeviceShell shell, string packageName, AccountDataPath declared, CancellationToken ct) {
    var path = declared.Path;
    if (AccountDataPathRules.IsFolder(path)) {
      var folder = path.TrimEnd('/');
      return await ListAsync(shell, declared.Location, packageName, folder, recursive: true, ct).ConfigureAwait(false);
    }

    var slash = path.LastIndexOf('/');
    var parent = slash < 0 ? string.Empty : path[..slash];
    var name = slash < 0 ? path : path[(slash + 1)..];
    var list = await ListAsync(shell, declared.Location, packageName, parent, recursive: false, ct).ConfigureAwait(false);
    var prefix = parent.Length == 0 ? string.Empty : parent + "/";
    return list
      .Where(p => p.StartsWith(prefix, StringComparison.Ordinal) && !p[prefix.Length..].Contains('/', StringComparison.Ordinal))
      .Where(p => AccountDataPathRules.IsPattern(name) ? AccountDataPathRules.MatchesPattern(name, p[prefix.Length..]) : p == path)
      .ToList();
  }

  private static async Task<IReadOnlyList<string>> ListAsync(IAccountDeviceShell shell, string location, string packageName, string folder, bool recursive, CancellationToken ct) {
    var list = await shell.ListFilesAsync(location, packageName, folder, recursive, ct).ConfigureAwait(false);
    return list ?? throw new AccountJobFailedException(AccountErrorCodes.CopyFailed, $"The device gave no file list for {location}:{folder}.");
  }
}

/// <summary>Ends an account job with an error code.</summary>
internal sealed class AccountJobFailedException : Exception {
  public AccountJobFailedException() : this(AccountErrorCodes.CopyFailed, (string?)null) { }

  public AccountJobFailedException(string message) : this(AccountErrorCodes.CopyFailed, (string?)message) { }

  public AccountJobFailedException(string message, Exception inner) : base(message, inner) => ErrorCode = AccountErrorCodes.CopyFailed;

  /// <summary>Makes the exception.</summary>
  /// <param name="errorCode">The error code.</param>
  /// <param name="details">The technical text, with no file contents.</param>
  /// <param name="values">The values of the user sentence.</param>
  public AccountJobFailedException(string errorCode, string? details, params string[] values) : base(details ?? errorCode) {
    ErrorCode = errorCode;
    Details = details;
    Values = values;
  }

  /// <summary>The error code.</summary>
  public string ErrorCode { get; }

  /// <summary>The technical text.</summary>
  public string? Details { get; }

  /// <summary>The values of the user sentence.</summary>
  public IReadOnlyList<string> Values { get; } = [];

  /// <summary>The end state of the job. Default <c>failed</c>.</summary>
  public string EndState { get; init; } = AccountJobStates.Failed;
}

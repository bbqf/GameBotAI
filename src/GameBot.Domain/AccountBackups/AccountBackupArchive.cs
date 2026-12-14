using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace GameBot.Domain.AccountBackups;

/// <summary>The result of <see cref="AccountBackupArchive.Import"/>.</summary>
/// <param name="Backup">The new backup, or null.</param>
/// <param name="ErrorCode">The error code, or null.</param>
/// <param name="Details">The technical text of an error.</param>
public sealed record AccountBackupImportResult(AccountBackup? Backup, string? ErrorCode, string? Details);

/// <summary>
/// The download file of a backup (research.md R-006): a zip file with <c>backup.json</c> at the root and the folder
/// <c>files/&lt;location&gt;/&lt;path&gt;</c>. No encryption. The import checks each part before it makes a backup.
/// </summary>
public static class AccountBackupArchive {
  /// <summary>The largest size of an import: 50 MB.</summary>
  public const long MaxBytes = 50L * 1024 * 1024;

  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

  /// <summary>Gives the download file name: <c>&lt;name&gt;-&lt;yyyyMMdd-HHmm&gt;.gbaccount.zip</c>.</summary>
  /// <param name="backup">The backup.</param>
  public static string FileName(AccountBackup backup) {
    ArgumentNullException.ThrowIfNull(backup);
    var safe = new string(backup.Name.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray()).Trim('_');
    if (safe.Length == 0) safe = "account";
    if (safe.Length > 60) safe = safe[..60];
    return safe + "-" + backup.CreatedAtUtc.ToString("yyyyMMdd-HHmm", System.Globalization.CultureInfo.InvariantCulture) + ".gbaccount.zip";
  }

  /// <summary>Writes the zip file of a backup.</summary>
  /// <param name="backup">The backup.</param>
  /// <param name="store">The store that has the files.</param>
  /// <param name="output">The output stream.</param>
  public static void Export(AccountBackup backup, IAccountBackupStore store, Stream output) {
    ArgumentNullException.ThrowIfNull(backup);
    ArgumentNullException.ThrowIfNull(store);
    ArgumentNullException.ThrowIfNull(output);
    using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
    var meta = zip.CreateEntry("backup.json", CompressionLevel.Optimal);
    using (var stream = meta.Open()) {
      JsonSerializer.Serialize(stream, backup, JsonOptions);
    }
    foreach (var file in backup.Files) {
      var entry = zip.CreateEntry("files/" + file.Location + "/" + file.Path, CompressionLevel.Optimal);
      using var target = entry.Open();
      using var source = File.OpenRead(store.GetFilePath(backup.Id, file));
      source.CopyTo(target);
    }
  }

  /// <summary>
  /// Checks a zip file and makes a new backup with a new id and the reason <c>import</c>. The checks: the zip format, the
  /// file <c>backup.json</c>, the format version, the file count, the size, each path (also against zip slip), each
  /// SHA-256 value, and a declaration for the package.
  /// </summary>
  /// <param name="input">The zip stream.</param>
  /// <param name="declarations">The declarations.</param>
  /// <param name="store">The backup store.</param>
  /// <param name="tempRoot">A temporary folder for the files.</param>
  /// <param name="now">The import time.</param>
  /// <returns>The new backup or an error code.</returns>
  public static AccountBackupImportResult Import(Stream input, IAccountDataDeclarationStore declarations, IAccountBackupStore store, string tempRoot, DateTimeOffset now) {
    ArgumentNullException.ThrowIfNull(input);
    ArgumentNullException.ThrowIfNull(declarations);
    ArgumentNullException.ThrowIfNull(store);
    ArgumentException.ThrowIfNullOrWhiteSpace(tempRoot);
    var folder = Path.Combine(tempRoot, "import-" + Guid.NewGuid().ToString("N"));
    try {
      ZipArchive zip;
      try {
#pragma warning disable CA2000 // the using block below disposes it
        zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
#pragma warning restore CA2000
      }
      catch (InvalidDataException ex) {
        return Error(AccountErrorCodes.InvalidBackupFile, "The file is not a zip file: " + ex.Message);
      }

      using (zip) {
        if (zip.Entries.Count > AccountBackup.MaxFiles + 1) return Error(AccountErrorCodes.InvalidBackupFile, "The file has too many entries.");
        if (zip.Entries.Sum(e => e.Length) > MaxBytes) return Error(AccountErrorCodes.InvalidBackupFile, "The file is larger than 50 MB.");

        var metaEntry = zip.GetEntry("backup.json");
        if (metaEntry is null) return Error(AccountErrorCodes.InvalidBackupFile, "The file has no backup.json.");
        AccountBackup? meta;
        try {
          using var stream = metaEntry.Open();
          meta = JsonSerializer.Deserialize<AccountBackup>(stream, JsonOptions);
        }
        catch (JsonException ex) {
          return Error(AccountErrorCodes.InvalidBackupFile, "backup.json is not valid: " + ex.Message);
        }
        if (meta is null) return Error(AccountErrorCodes.InvalidBackupFile, "backup.json is empty.");
        if (meta.FormatVersion != AccountBackup.CurrentFormatVersion) return Error(AccountErrorCodes.InvalidBackupFile, "Unknown format version " + meta.FormatVersion + ".");
        if (meta.Files.Count is 0 or > AccountBackup.MaxFiles) return Error(AccountErrorCodes.InvalidBackupFile, "The backup must have 1 to 200 files.");
        if (string.IsNullOrWhiteSpace(meta.PackageName) || AccountBackup.ValidateName(meta.Name) is not null || AccountBackup.ValidateNote(meta.Note) is not null) {
          return Error(AccountErrorCodes.InvalidBackupFile, "The metadata of the backup is not valid.");
        }

        var expected = new HashSet<string>(StringComparer.Ordinal) { "backup.json" };
        foreach (var file in meta.Files) {
          if (!AccountDataLocations.IsValid(file.Location) || AccountDataPathRules.ValidateFilePath(file.Path) is not null) {
            return Error(AccountErrorCodes.InvalidBackupPath, $"The path {file.Location}:{file.Path} is not valid.");
          }
          if (!expected.Add("files/" + file.Location + "/" + file.Path)) return Error(AccountErrorCodes.InvalidBackupPath, $"The path {file.Path} is two times in the backup.");
        }
        // Zip slip: each entry must be one of the known names. A folder entry is ignored.
        foreach (var entry in zip.Entries.Where(e => !e.FullName.EndsWith('/'))) {
          if (!expected.Contains(entry.FullName)) return Error(AccountErrorCodes.InvalidBackupPath, $"The entry {entry.FullName} is not permitted.");
        }

        if (declarations.GetEffective(meta.PackageName) is null) return Error(AccountErrorCodes.GameNotSupported, "No declaration for " + meta.PackageName + ".");

        var filesFolder = Path.GetFullPath(Path.Combine(folder, "files"));
        foreach (var file in meta.Files) {
          var entry = zip.GetEntry("files/" + file.Location + "/" + file.Path);
          if (entry is null) return Error(AccountErrorCodes.InvalidBackupFile, $"The file {file.Location}:{file.Path} is missing.");
          // The path rules refuse "..", but each target path must also stay in the import folder (zip slip).
          var local = Path.GetFullPath(Path.Combine(filesFolder, file.Location, file.Path.Replace('/', Path.DirectorySeparatorChar)));
          if (!local.StartsWith(filesFolder + Path.DirectorySeparatorChar, StringComparison.Ordinal)) {
            return Error(AccountErrorCodes.InvalidBackupPath, $"The path {file.Location}:{file.Path} is not valid.");
          }
          Directory.CreateDirectory(Path.GetDirectoryName(local)!);
          using (var source = entry.Open())
          using (var target = File.Create(local)) {
            source.CopyTo(target);
          }
          using var check = File.OpenRead(local);
          var sha = Convert.ToHexStringLower(SHA256.HashData(check));
          if (!string.Equals(sha, file.Sha256, StringComparison.OrdinalIgnoreCase) || check.Length != file.Size) {
            return Error(AccountErrorCodes.BackupCheckFailed, $"The check of {file.Location}:{file.Path} failed.");
          }
        }

        var backup = meta with {
          Id = Guid.NewGuid().ToString("N"),
          Name = meta.Name.Trim(),
          Reason = AccountBackupReasons.Import,
          ImportedAtUtc = now,
#pragma warning disable CA1308 // the data model stores lowercase hex
          Files = meta.Files.Select(f => f with { Sha256 = f.Sha256.ToLowerInvariant() }).ToList()
#pragma warning restore CA1308
        };
        return new AccountBackupImportResult(store.Create(backup, filesFolder), null, null);
      }
    }
    finally {
      try {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
      }
      catch (IOException) { }
      catch (UnauthorizedAccessException) { }
    }
  }

  private static AccountBackupImportResult Error(string code, string details) => new(null, code, details);
}

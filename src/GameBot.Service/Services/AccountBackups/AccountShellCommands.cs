using System.Globalization;
using System.Text.RegularExpressions;
using GameBot.Domain.AccountBackups;
using GameBot.Domain.Installs;

namespace GameBot.Service.Services.AccountBackups;

/// <summary>
/// Builds the device commands of the account backups (research.md R-001, R-010). Each path goes in single quotes. A path
/// with a quote, or a package name or job id that is not safe, is refused before a command is built.
/// </summary>
internal static partial class AccountShellCommands {
  /// <summary>The parent of the staging folders.</summary>
  public const string StagingRoot = "/data/local/tmp/gamebot-account";

  /// <summary>Gives the base folder of a location (with a trailing slash).</summary>
  public static string BaseFolder(string location, string packageName) {
    CheckPackage(packageName);
    if (!AccountDataLocations.IsValid(location)) throw new ArgumentException("The location is not valid.", nameof(location));
    return AccountDataLocations.BaseFolder(location, packageName);
  }

  /// <summary>Gives the full device path of a relative path.</summary>
  public static string FullPath(string location, string packageName, string relativePath) {
    ArgumentNullException.ThrowIfNull(relativePath);
    if (relativePath.Length > 0 && AccountDataPathRules.ValidateFilePath(relativePath) is not null) {
      throw new ArgumentException("The path is not valid.", nameof(relativePath));
    }
    return BaseFolder(location, packageName) + relativePath;
  }

  /// <summary>Gives the staging folder of a job.</summary>
  public static string StagingFolder(string jobId) {
    if (jobId is null || !JobIdRegex().IsMatch(jobId)) throw new ArgumentException("The job id is not valid.", nameof(jobId));
    return StagingRoot + "/" + jobId;
  }

  /// <summary>Gives the staging file of the n-th file of a job.</summary>
  public static string StagingFile(string jobId, int number) => StagingFolder(jobId) + "/f" + number.ToString(CultureInfo.InvariantCulture);

  /// <summary>Puts a value in single quotes. A value with a quote is refused.</summary>
  public static string Quote(string value) {
    ArgumentNullException.ThrowIfNull(value);
    if (value.IndexOfAny(['\'', '"', '`', '$', '\\', '\n', '\r']) >= 0) throw new ArgumentException("The value has a character that is not permitted.", nameof(value));
    return "'" + value + "'";
  }

  /// <summary>
  /// Gives the <c>adb shell</c> arguments that run a command with root access. This is the one place of the <c>su</c> form
  /// (R-001): <c>su -c "&lt;command&gt;"</c>. The command has only safe characters, thus the double quotes are safe.
  /// </summary>
  public static IReadOnlyList<string> Su(string command) {
    ArgumentNullException.ThrowIfNull(command);
    if (command.IndexOfAny(['"', '`', '$', '\\', '\n', '\r']) >= 0) throw new ArgumentException("The command has a character that is not permitted.", nameof(command));
    return ["su", "-c", "\"" + command + "\""];
  }

  /// <summary>The command that copies a private file to the staging folder and makes it readable.</summary>
  public static string CopyToStaging(string devicePath, string stagingFile) =>
    $"cp {Quote(devicePath)} {Quote(stagingFile)} && chmod 644 {Quote(stagingFile)}";

  /// <summary>
  /// The command that copies a staging file to its private place: it makes the missing parent folders (owner
  /// <paramref name="uid"/>, rights 771, label), copies the file, and sets the owner, the rights 660, and the label (R-010).
  /// </summary>
  public static string CopyFromStaging(string stagingFile, string location, string packageName, string relativePath, int uid) {
    var baseFolder = BaseFolder(location, packageName);
    var target = FullPath(location, packageName, relativePath);
    var owner = uid.ToString(CultureInfo.InvariantCulture) + ":" + uid.ToString(CultureInfo.InvariantCulture);
    var parts = relativePath.Split('/');
    var commands = new List<string>();
    var folder = baseFolder.TrimEnd('/');
    for (var i = 0; i < parts.Length - 1; i++) {
      folder += "/" + parts[i];
      var q = Quote(folder);
      commands.Add($"( [ -d {q} ] || ( mkdir {q} && chown {owner} {q} && chmod 771 {q} && restorecon {q} ) )");
    }
    var t = Quote(target);
    commands.Add($"cp {Quote(stagingFile)} {t} && chown {owner} {t} && chmod 660 {t} && restorecon {t}");
    return string.Join(" && ", commands);
  }

  /// <summary>The command that lists the files of a folder.</summary>
  public static string ListFiles(string folder, bool recursive) =>
    recursive ? $"find {Quote(folder)} -type f" : $"find {Quote(folder)} -maxdepth 1 -type f";

  /// <summary>The command that gives the uid of the package folder.</summary>
  public static string PackageUid(string packageName) => $"stat -c %u {Quote(BaseFolder(AccountDataLocations.Private, packageName).TrimEnd('/'))}";

  /// <summary>The command that deletes a file.</summary>
  public static string Delete(string devicePath) => $"rm -f {Quote(devicePath)}";

  /// <summary>The command that gives the SHA-256 value of a file.</summary>
  public static string Sha256(string devicePath) => $"sha256sum {Quote(devicePath)}";

  /// <summary>Reads the output of <c>stat -c %u</c>.</summary>
  public static int? ParseUid(string? output) =>
    int.TryParse((output ?? string.Empty).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var uid) ? uid : null;

  /// <summary>Reads the answer of <c>pidof</c>: true when the output has a process id.</summary>
  public static bool ParsePidof(int exitCode, string? output) =>
    exitCode == 0 && (output ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Any(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out _));

  /// <summary>Reads the output of <c>sha256sum</c>.</summary>
  public static string? ParseSha256(string? output) {
    var first = (output ?? string.Empty).Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
    return first is not null && Sha256Regex().IsMatch(first) ? first.ToLowerInvariant() : null;
  }

  /// <summary>
  /// Reads the output of <c>find -type f</c> and gives the paths relative to <paramref name="baseFolder"/>. A line outside
  /// the base folder, or a path that the path rules refuse, is ignored.
  /// </summary>
  public static IReadOnlyList<string> ParseFileList(string? output, string baseFolder) {
    ArgumentNullException.ThrowIfNull(baseFolder);
    var result = new List<string>();
    foreach (var raw in (output ?? string.Empty).Split('\n')) {
      var line = raw.Trim();
      if (!line.StartsWith(baseFolder, StringComparison.Ordinal)) continue;
      var relative = line[baseFolder.Length..];
      if (AccountDataPathRules.ValidateFilePath(relative) is null && !result.Contains(relative, StringComparer.Ordinal)) result.Add(relative);
    }
    result.Sort(StringComparer.Ordinal);
    return result;
  }

  private static void CheckPackage(string packageName) {
    if (!AndroidPackageRules.IsSafePackageName(packageName)) throw new ArgumentException("The package name is not valid.", nameof(packageName));
  }

  [GeneratedRegex("^[0-9a-f]{32}$", RegexOptions.CultureInvariant, 1000)]
  private static partial Regex JobIdRegex();

  [GeneratedRegex("^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant, 1000)]
  private static partial Regex Sha256Regex();
}

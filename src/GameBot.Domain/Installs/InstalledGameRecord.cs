namespace GameBot.Domain.Installs;

/// <summary>
/// The last successful install of one game on one emulator (feature 230, research.md R-014). The key is
/// <see cref="DeviceSerial"/> and <see cref="PackageName"/>. The wizard uses <see cref="SourceType"/> to show the
/// Update action, because the Android installer value cannot tell a Play install from a file install.
/// </summary>
public sealed record InstalledGameRecord {
  public required string DeviceSerial { get; init; }
  public required string PackageName { get; init; }
  public required string SourceType { get; init; }
  public string? VersionName { get; init; }
  public long VersionCode { get; init; }
  public DateTimeOffset InstalledAtUtc { get; init; }
  public required string JobId { get; init; }
}

/// <summary>Keeps the <see cref="InstalledGameRecord"/> list (feature 230).</summary>
public interface IInstalledGameStore {
  /// <summary>Gives the record of the serial and the package, or null.</summary>
  InstalledGameRecord? Find(string deviceSerial, string packageName);

  /// <summary>Gives all records.</summary>
  IReadOnlyList<InstalledGameRecord> List();

  /// <summary>
  /// Writes the record of a job that ended with success. <c>installed</c> replaces the record.
  /// <c>alreadyCurrent</c> writes a record only when none exists. Other states change nothing.
  /// </summary>
  /// <param name="job">The job at its end state.</param>
  /// <returns>True when the store changed the list.</returns>
  bool RecordSuccess(InstallJob job);
}

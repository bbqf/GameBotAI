using System.Text.Json;
using GameBot.Domain.Logging;
using Microsoft.Extensions.Logging;

namespace GameBot.Domain.Installs;

/// <summary>
/// Keeps the saved sources in <c>&lt;data&gt;\config\install-sources.json</c>, one JSON array (feature 230). A damaged
/// file gives an empty list and a log warning. Writes are atomic and use one lock.
/// </summary>
public sealed class FileInstallSourceRepository : IInstallSourceRepository {
  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

  private static readonly Action<ILogger, string, Exception?> DamagedFile =
    LoggerMessage.Define<string>(LogLevel.Warning, new EventId(23003, nameof(DamagedFile)),
      "The saved source file {Path} is damaged. GameBot uses an empty list.");

  private readonly string _path;
  private readonly object _lock = new();
  private readonly List<InstallSource> _sources;
  private readonly TimeProvider _time;

  /// <summary>Creates the repository and reads the file.</summary>
  /// <param name="storageRoot">The data folder of the service.</param>
  /// <param name="logger">Optional. Gets the warning for a damaged file.</param>
  /// <param name="time">Optional. The clock.</param>
  public FileInstallSourceRepository(string storageRoot, ILogger<FileInstallSourceRepository>? logger = null, TimeProvider? time = null) {
    ArgumentException.ThrowIfNullOrWhiteSpace(storageRoot);
    _path = Path.Combine(storageRoot, "config", "install-sources.json");
    _time = time ?? TimeProvider.System;
    _sources = Load(_path, logger);
  }

  /// <inheritdoc />
  public IReadOnlyList<InstallSource> List() {
    lock (_lock) return _sources.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
  }

  /// <inheritdoc />
  public InstallSource? Find(string id) {
    if (string.IsNullOrWhiteSpace(id)) return null;
    lock (_lock) return _sources.Find(s => s.Id == id);
  }

  /// <inheritdoc />
  public (InstallSourceChange Result, InstallSource? Source, string? Problem) Add(InstallSourceInput input) {
    var problem = InstallSourceRules.Validate(input, out var values);
    if (problem is not null) return (InstallSourceChange.Invalid, null, problem);
    lock (_lock) {
      if (NameTaken(values.Name!, null)) return (InstallSourceChange.NameExists, null, null);
      var now = _time.GetUtcNow();
      var source = new InstallSource {
        Id = Guid.NewGuid().ToString("N"), Name = values.Name!, DownloadUrl = values.DownloadUrl!, PackageName = values.PackageName!,
        CertificateSha256 = values.CertificateSha256, CreatedAtUtc = now, UpdatedAtUtc = now
      };
      _sources.Add(source);
      Save();
      return (InstallSourceChange.Ok, source, null);
    }
  }

  /// <inheritdoc />
  public (InstallSourceChange Result, InstallSource? Source, string? Problem) Update(string id, InstallSourceInput input) {
    var problem = InstallSourceRules.Validate(input, out var values);
    lock (_lock) {
      var index = _sources.FindIndex(s => s.Id == id);
      if (index < 0) return (InstallSourceChange.Missing, null, null);
      if (problem is not null) return (InstallSourceChange.Invalid, null, problem);
      if (NameTaken(values.Name!, id)) return (InstallSourceChange.NameExists, null, null);
      var source = _sources[index] with {
        Name = values.Name!, DownloadUrl = values.DownloadUrl!, PackageName = values.PackageName!,
        CertificateSha256 = values.CertificateSha256, UpdatedAtUtc = _time.GetUtcNow()
      };
      _sources[index] = source;
      Save();
      return (InstallSourceChange.Ok, source, null);
    }
  }

  /// <inheritdoc />
  public bool Delete(string id) {
    lock (_lock) {
      if (_sources.RemoveAll(s => s.Id == id) == 0) return false;
      Save();
      return true;
    }
  }

  private bool NameTaken(string name, string? exceptId) =>
    _sources.Exists(s => s.Id != exceptId && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

  private void Save() => AtomicFileWriter.WriteAllBytesAtomic(_path, JsonSerializer.SerializeToUtf8Bytes(_sources, JsonOptions));

  private static List<InstallSource> Load(string path, ILogger? logger) {
    if (!File.Exists(path)) return [];
    try {
      var list = JsonSerializer.Deserialize<List<InstallSource>>(File.ReadAllBytes(path), JsonOptions) ?? [];
      return list.Where(s => s is not null && !string.IsNullOrWhiteSpace(s.Id)).ToList();
    }
    catch (Exception ex) when (ex is JsonException or IOException or NotSupportedException) {
      if (logger is not null) DamagedFile(logger, path, ex);
      return [];
    }
  }
}

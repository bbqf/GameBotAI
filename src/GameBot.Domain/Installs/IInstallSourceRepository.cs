namespace GameBot.Domain.Installs;

/// <summary>The result of a change of the saved sources.</summary>
public enum InstallSourceChange {
  Ok,
  Invalid,
  NameExists,
  Missing
}

/// <summary>The saved external sources (feature 230, Advanced).</summary>
public interface IInstallSourceRepository {
  /// <summary>All sources, sorted by name.</summary>
  IReadOnlyList<InstallSource> List();

  /// <summary>The source with the ID, or null.</summary>
  InstallSource? Find(string id);

  /// <summary>Adds a source.</summary>
  /// <returns>The change result, the source when it is <see cref="InstallSourceChange.Ok"/>, and the problem text when it is <see cref="InstallSourceChange.Invalid"/>.</returns>
  (InstallSourceChange Result, InstallSource? Source, string? Problem) Add(InstallSourceInput input);

  /// <summary>Changes a source.</summary>
  (InstallSourceChange Result, InstallSource? Source, string? Problem) Update(string id, InstallSourceInput input);

  /// <summary>Deletes a source. Gives false when it does not exist.</summary>
  bool Delete(string id);
}

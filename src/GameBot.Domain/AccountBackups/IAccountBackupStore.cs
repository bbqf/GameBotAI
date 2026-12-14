namespace GameBot.Domain.AccountBackups;

/// <summary>Keeps the account backups (feature 231). No call deletes a backup automatically (FR-033).</summary>
public interface IAccountBackupStore {
  /// <summary>
  /// Makes a backup from a prepared folder. The folder has the sub-folders <c>private</c> and <c>shared</c> with the files of
  /// <paramref name="backup"/>. The store moves the folder.
  /// </summary>
  /// <param name="backup">The metadata. The id must be new.</param>
  /// <param name="filesFolder">The prepared folder.</param>
  /// <returns>The saved backup.</returns>
  AccountBackup Create(AccountBackup backup, string filesFolder);

  /// <summary>Gives the backup, or null.</summary>
  /// <param name="id">The backup id.</param>
  AccountBackup? Find(string id);

  /// <summary>Gives the backups, newest first.</summary>
  /// <param name="gameId">Optional filter.</param>
  /// <param name="packageName">Optional filter.</param>
  /// <param name="instanceName">Optional filter: the source instance.</param>
  IReadOnlyList<AccountBackup> List(string? gameId = null, string? packageName = null, string? instanceName = null);

  /// <summary>Gives the full path of a backup file on this computer.</summary>
  /// <param name="id">The backup id.</param>
  /// <param name="file">The file.</param>
  string GetFilePath(string id, AccountBackupFile file);

  /// <summary>Changes the name and the note.</summary>
  /// <param name="id">The backup id.</param>
  /// <param name="name">The new name, or null for no change.</param>
  /// <param name="changeNote">True to change the note.</param>
  /// <param name="note">The new note. Null removes the note.</param>
  /// <returns>The changed backup, or null when it does not exist.</returns>
  AccountBackup? Update(string id, string? name, bool changeNote, string? note);

  /// <summary>Deletes the backup and its files.</summary>
  /// <param name="id">The backup id.</param>
  /// <returns>False when the backup does not exist.</returns>
  bool Delete(string id);
}

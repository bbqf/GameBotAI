namespace GameBot.Domain.Emulators;

/// <summary>Keeps the emulator jobs (feature 234).</summary>
public interface IEmulatorJobStore {
  /// <summary>Adds or replaces a job.</summary>
  /// <param name="job">The job.</param>
  void Save(EmulatorJob job);

  /// <summary>Finds a job.</summary>
  /// <param name="id">The job ID.</param>
  /// <returns>The job, or null.</returns>
  EmulatorJob? Find(string id);

  /// <summary>Gives the jobs, newest first.</summary>
  /// <param name="limit">The largest number of jobs.</param>
  IReadOnlyList<EmulatorJob> List(int limit);

  /// <summary>Gives the jobs in the state waiting or running, oldest first.</summary>
  IReadOnlyList<EmulatorJob> FindUnfinished();
}

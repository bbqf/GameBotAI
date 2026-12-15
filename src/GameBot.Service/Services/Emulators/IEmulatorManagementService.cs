using GameBot.Domain.Emulators;

namespace GameBot.Service.Services.Emulators;

/// <summary>Lists, changes, creates, copies, and deletes emulator instances (feature 234).</summary>
internal interface IEmulatorManagementService {
  /// <summary>Lists the instances of all available types, and the jobs that have no instance.</summary>
  Task<EmulatorListResult> ListAsync(CancellationToken ct);

  /// <summary>Gives one instance.</summary>
  Task<EmulatorResult<EmulatorRow>> GetAsync(string key, CancellationToken ct);

  /// <summary>Gives the emulator types.</summary>
  Task<EmulatorTypesResult> ListTypesAsync(CancellationToken ct);

  /// <summary>Changes the settings of one instance. The call waits for the end.</summary>
  Task<EmulatorResult<EmulatorRow>> ChangeSettingsAsync(string key, EmulatorSettings? change, bool confirmRestart, CancellationToken ct);

  /// <summary>Starts an instance. Does not wait for the boot.</summary>
  Task<EmulatorResult<EmulatorRow>> StartAsync(string key, CancellationToken ct);

  /// <summary>Stops an instance.</summary>
  Task<EmulatorResult<EmulatorRow>> StopAsync(string key, bool confirm, CancellationToken ct);

  /// <summary>Starts a create or copy job.</summary>
  Task<EmulatorResult<EmulatorJob>> StartCreateAsync(CreateEmulatorRequest? request, string? requestedBy, CancellationToken ct);

  /// <summary>Starts a delete job.</summary>
  Task<EmulatorResult<EmulatorJob>> StartDeleteAsync(string key, bool confirm, bool skipBackup, string? requestedBy, CancellationToken ct);

  /// <summary>Starts one apply-recommended job for each key.</summary>
  Task<EmulatorResult<ApplyRecommendedResult>> StartApplyRecommendedAsync(IReadOnlyList<string>? keys, bool confirmRestart, string? requestedBy, CancellationToken ct);

  /// <summary>Gives the jobs, newest first.</summary>
  IReadOnlyList<EmulatorJob> ListJobs(string? batchId, int limit);

  /// <summary>Gives one job, or null.</summary>
  EmulatorJob? FindJob(string id);

  /// <summary>Makes a new job with the input of a failed job.</summary>
  EmulatorResult<EmulatorJob> RetryJob(string id, string? requestedBy);

  /// <summary>Hides the result of a job.</summary>
  EmulatorApiError? DismissJob(string id);

  /// <summary>Gives the recommended settings of a type.</summary>
  EmulatorResult<RecommendedSettingsResult> GetRecommended(string? typeId);

  /// <summary>Saves the recommended settings of a type. No instance changes.</summary>
  Task<EmulatorResult<RecommendedSettingsResult>> SaveRecommendedAsync(string? typeId, EmulatorSettings? settings, CancellationToken ct);
}

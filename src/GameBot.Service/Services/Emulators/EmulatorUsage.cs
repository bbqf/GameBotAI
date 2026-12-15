using GameBot.Domain.Emulators;
using GameBot.Domain.Queues;
using GameBot.Emulator.Management;
using GameBot.Service.Services.AccountBackups;
using GameBot.Service.Services.GameInstall;
using GameBot.Service.Services.QueueExecution;

namespace GameBot.Service.Services.Emulators;

/// <summary>Finds who uses an emulator instance: queues, device claims, and emulator jobs (research.md R-009).</summary>
internal sealed class EmulatorUsage {
  /// <summary>The prefix of the device claims of the emulator management.</summary>
  public const string ClaimPrefix = "emulator-management:";

  /// <summary>The name of the device claims of the emulator management.</summary>
  public const string ClaimName = "Emulator management";

  private readonly IQueueRepository _queues;
  private readonly IDeviceClaimRegistry _claims;
  private readonly IQueueRunRegistry _runs;
  private readonly IEmulatorJobStore _jobs;

  public EmulatorUsage(IQueueRepository queues, IDeviceClaimRegistry claims, IQueueRunRegistry runs, IEmulatorJobStore jobs) {
    _queues = queues;
    _claims = claims;
    _runs = runs;
    _jobs = jobs;
  }

  /// <summary>Gives the queues that use an instance. A queue does not need to run for this count.</summary>
  public async Task<IReadOnlyList<QueueRef>> QueuesUsingAsync(IEmulatorProvider provider, int index, string name) {
    var all = await _queues.ListAsync().ConfigureAwait(false);
    return Select(all, provider, index, name);
  }

  /// <summary>Gives the queues that use an instance, from a list of queues that is already read.</summary>
  public IReadOnlyList<QueueRef> Select(IReadOnlyList<ExecutionQueue> all, IEmulatorProvider provider, int index, string name) {
    var serial = provider.SerialOf(index);
    return all
      .Where(q => string.Equals(q.EmulatorSerial?.Trim(), serial, StringComparison.OrdinalIgnoreCase)
        || (!string.IsNullOrWhiteSpace(q.EmulatorInstanceName) && string.Equals(q.EmulatorInstanceName.Trim(), name, StringComparison.OrdinalIgnoreCase))
        || q.EmulatorInstanceIndex == index)
      .Select(q => new QueueRef(q.Id, q.Name, _runs.IsRunning(q.Id)))
      .ToList();
  }

  /// <summary>Gives the name of the user that holds the device now, or null.</summary>
  /// <param name="serial">The ADB serial.</param>
  /// <param name="ignoreJobId">The ID of an emulator job whose own claim does not count.</param>
  public string? BusyBy(string serial, string? ignoreJobId = null) {
    if (_claims.TryGetHolder(serial, out var claim)) {
      if (ignoreJobId is not null && string.Equals(claim.QueueId, ClaimPrefix + ignoreJobId, StringComparison.Ordinal)) return null;
      return BusyName(claim);
    }
    return null;
  }

  /// <summary>Gives the busy name of an emulator job that waits or runs on the instance, or null.</summary>
  /// <param name="typeId">The type ID.</param>
  /// <param name="index">The index.</param>
  /// <param name="ignoreJobId">An emulator job that does not count.</param>
  public string? JobBusyBy(string typeId, int index, string? ignoreJobId = null) =>
    _jobs.FindUnfinished().Any(j => j.Id != ignoreJobId && j.InstanceIndex == index && string.Equals(j.TypeId, typeId, StringComparison.Ordinal))
      ? ClaimName
      : null;

  /// <summary>Gives the busy text of a device claim, from its prefix.</summary>
  /// <param name="claim">The claim.</param>
  public static string BusyName(DeviceClaim claim) =>
    claim.QueueId.StartsWith(ClaimPrefix, StringComparison.Ordinal) ? ClaimName
    : claim.QueueId.StartsWith(AccountBackupService.ClaimPrefix, StringComparison.Ordinal) ? AccountBackupService.ClaimName
    : claim.QueueId.StartsWith(GameInstallService.ClaimPrefix, StringComparison.Ordinal) ? GameInstallService.ClaimName
    : claim.QueueName;

  /// <summary>Gives the queue that runs and holds the device, or null.</summary>
  /// <param name="serial">The ADB serial.</param>
  public string? RunningQueueName(string serial) =>
    _claims.TryGetHolder(serial, out var claim)
      && !claim.QueueId.StartsWith(ClaimPrefix, StringComparison.Ordinal)
      && !claim.QueueId.StartsWith(AccountBackupService.ClaimPrefix, StringComparison.Ordinal)
      && !claim.QueueId.StartsWith(GameInstallService.ClaimPrefix, StringComparison.Ordinal)
      ? claim.QueueName
      : null;

  /// <summary>Takes a device claim for the emulator management.</summary>
  public bool TryClaim(string serial, string id) => _claims.TryClaim(serial, ClaimPrefix + id, ClaimName);

  /// <summary>Releases a claim of the emulator management.</summary>
  public void Release(string serial, string id) => _claims.Release(serial, ClaimPrefix + id);
}

using GameBot.Domain.Logging;
using GameBot.Service.Services.ExecutionLog;

namespace GameBot.UnitTests.ExecutionLogs;

/// <summary>
/// The real service with the real stores in a temp folder (feature 228). The tests change the verbose setting
/// through <see cref="Settings"/>.
/// </summary>
internal sealed class ExecutionLogRig : IDisposable {
  public ExecutionLogRig(bool verbose, IStandardLogRepository? standardOverride = null) {
    Root = Path.Combine(Path.GetTempPath(), "GameBot.UnitTests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Root);
    Verbose = new FileExecutionLogRepository(Root);
    Retention = new ExecutionLogRetentionPolicyRepository(Root);
    Standard = new FileStandardLogRepository(Root);
    Settings = new ExecutionLogSettingsRepository(Root, verbose);
    Service = new ExecutionLogService(Verbose, Retention, standardOverride ?? Standard, Settings);
  }

  public string Root { get; }
  public FileExecutionLogRepository Verbose { get; }
  public ExecutionLogRetentionPolicyRepository Retention { get; }
  public FileStandardLogRepository Standard { get; }
  public ExecutionLogSettingsRepository Settings { get; }
  public ExecutionLogService Service { get; }

  public Task SetVerboseAsync(bool value) => Settings.SaveAsync(value);

  public async Task<int> VerboseCountAsync()
    => (await Verbose.QueryAsync(new ExecutionLogQuery { PageSize = 200 }).ConfigureAwait(false)).Items.Count;

  public void Dispose() {
    Verbose.Dispose();
    Retention.Dispose();
    Standard.Dispose();
    Settings.Dispose();
  }
}

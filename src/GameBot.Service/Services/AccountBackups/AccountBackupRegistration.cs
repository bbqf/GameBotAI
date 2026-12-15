using GameBot.Domain.AccountBackups;
using GameBot.Emulator.Session;
using GameBot.Service.Services.GameInstall;

namespace GameBot.Service.Services.AccountBackups;

/// <summary>Registers the services of the account backups (feature 231).</summary>
internal static class AccountBackupRegistration {
  /// <summary>Adds the stores, the shell, the root control, the job service, and the recovery at the start.</summary>
  public static IServiceCollection AddAccountBackups(this IServiceCollection services, string storageRoot) {
    var useAdb = !string.Equals(Environment.GetEnvironmentVariable("GAMEBOT_USE_ADB"), "false", StringComparison.OrdinalIgnoreCase);
    services.AddSingleton(new AccountBackupOptions { StorageRoot = storageRoot, IsSupported = OperatingSystem.IsWindows() && useAdb });
    services.AddSingleton<IAccountDataDeclarationStore>(sp => new FileAccountDataDeclarationStore(storageRoot, sp.GetService<ILogger<FileAccountDataDeclarationStore>>()));
    services.AddSingleton<IAccountJobStore>(_ => new FileAccountJobStore(storageRoot));
    services.AddSingleton<IAccountBackupStore>(_ => new FileAccountBackupStore(storageRoot));
    services.AddSingleton<IRootChangeStore>(_ => new FileRootChangeStore(storageRoot));
    services.AddSingleton<IRestoreRecordStore>(_ => new FileRestoreRecordStore(storageRoot));
    services.AddSingleton<IAccountDeviceShellFactory, AdbAccountDeviceShellFactory>();
    services.AddSingleton<IRootConsole, ProviderRootConsole>();
    services.AddSingleton<IRootControl>(sp => new LdPlayerRootControl(
      sp.GetRequiredService<IRootConsole>(),
      sp.GetRequiredService<IRootChangeStore>(),
      sp.GetRequiredService<IInstallEmulatorLocator>(),
      sp.GetRequiredService<IAccountDeviceShellFactory>(),
      sp.GetRequiredService<ILogger<LdPlayerRootControl>>(),
      sp.GetService<TimeProvider>()));
    services.AddSingleton<IAccountJobRunner>(sp => new AccountBackupJobRunner(sp.GetRequiredService<IAccountBackupStore>()));
    services.AddSingleton<IAccountJobRunner>(sp => new AccountRestoreJobRunner(sp.GetRequiredService<IAccountBackupStore>(), sp.GetRequiredService<IRestoreRecordStore>()));
    services.AddSingleton(sp => new AccountBackupService(
      sp.GetRequiredService<IAccountJobStore>(),
      sp.GetRequiredService<IAccountBackupStore>(),
      sp.GetRequiredService<IAccountDataDeclarationStore>(),
      sp.GetRequiredService<GameBot.Domain.Games.IGameRepository>(),
      sp.GetRequiredService<IInstallEmulatorLocator>(),
      sp.GetRequiredService<IAccountDeviceShellFactory>(),
      sp.GetRequiredService<IRootControl>(),
      sp.GetRequiredService<QueueExecution.IDeviceClaimRegistry>(),
      sp.GetServices<IAccountJobRunner>(),
      sp.GetRequiredService<GameBot.Domain.Logging.IStandardLogRepository>(),
      sp.GetRequiredService<AccountBackupOptions>(),
      sp.GetRequiredService<ILogger<AccountBackupService>>(),
      sp.GetService<TimeProvider>(),
      sp.GetService<BackgroundScreenCaptureService>() is { } capture ? new CaptureActivityProbe(capture) : null));
    services.AddSingleton<IAccountBackupService>(sp => sp.GetRequiredService<AccountBackupService>());
    services.AddHostedService(sp => new AccountRecoveryHostedService(
      sp.GetRequiredService<IAccountJobStore>(),
      sp.GetRequiredService<IAccountDeviceShellFactory>(),
      sp.GetRequiredService<IAccountDataDeclarationStore>(),
      sp.GetRequiredService<IRootControl>(),
      sp.GetRequiredService<AccountBackupOptions>(),
      sp.GetRequiredService<ILogger<AccountRecoveryHostedService>>(),
      sp.GetService<TimeProvider>()));
    return services;
  }
}

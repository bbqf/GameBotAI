using GameBot.Domain.AccountBackups;
using GameBot.Domain.Emulators;
using GameBot.Domain.Games;
using GameBot.Domain.Logging;
using GameBot.Domain.Queues;
using GameBot.Emulator.LdPlayer;
using GameBot.Emulator.Management;
using GameBot.Service.Services.AccountBackups;
using GameBot.Service.Services.GameInstall;
using GameBot.Service.Services.Notifications;
using GameBot.Service.Services.QueueExecution;

namespace GameBot.Service.Services.Emulators;

/// <summary>Registers the emulator providers and the emulator management (feature 234).</summary>
internal static class EmulatorRegistration {
  /// <summary>Adds the providers, the registry, the stores, and the services.</summary>
  public static IServiceCollection AddEmulatorManagement(this IServiceCollection services, string storageRoot) {
    services.AddSingleton<IEmulatorProvider>(sp => new LdPlayerEmulatorProvider(sp.GetService<ILogger<LdPlayerEmulatorProvider>>()));
    services.AddSingleton<IEmulatorProviderRegistry>(sp => new EmulatorProviderRegistry(sp.GetServices<IEmulatorProvider>()));
    services.AddSingleton<IRecommendedSettingsStore>(sp => new FileRecommendedSettingsStore(storageRoot, sp.GetService<TimeProvider>()));
    services.AddSingleton<IIdleCloseSettingsStore>(sp => new FileIdleCloseSettingsStore(storageRoot, sp.GetService<TimeProvider>()));
    services.AddSingleton<IdleCloseSettingsService>();
    // Feature 240: a queue closes its emulator during a long idle time.
    services.AddSingleton<QueueIdleEmulatorCloser>();
    services.AddSingleton<IEmulatorJobStore>(_ => new FileEmulatorJobStore(storageRoot));
    services.AddSingleton(sp => new EmulatorUsage(
      sp.GetRequiredService<IQueueRepository>(),
      sp.GetRequiredService<IDeviceClaimRegistry>(),
      sp.GetRequiredService<IQueueRunRegistry>(),
      sp.GetRequiredService<IEmulatorJobStore>()));
    services.AddSingleton(sp => new EmulatorChangeLog(
      sp.GetRequiredService<IStandardLogRepository>(),
      sp.GetService<INotificationDispatcher>(),
      sp.GetRequiredService<ILogger<EmulatorChangeLog>>(),
      sp.GetService<TimeProvider>()));
    services.AddSingleton(sp => new EmulatorSettingsApplier(
      sp.GetRequiredService<EmulatorUsage>(),
      sp.GetRequiredService<IRootChangeStore>(),
      sp.GetRequiredService<IInstallEmulatorLocator>(),
      sp.GetRequiredService<EmulatorChangeLog>()));
    services.AddSingleton(sp => new EmulatorJobRunners(
      sp.GetRequiredService<IEmulatorProviderRegistry>(),
      sp.GetRequiredService<IEmulatorJobStore>(),
      sp.GetRequiredService<IRecommendedSettingsStore>(),
      sp.GetRequiredService<EmulatorUsage>(),
      sp.GetRequiredService<EmulatorSettingsApplier>(),
      sp.GetRequiredService<IInstallEmulatorLocator>(),
      sp.GetRequiredService<IAccountBackupService>(),
      sp.GetRequiredService<IAccountDataDeclarationStore>(),
      sp.GetRequiredService<IGameRepository>(),
      sp.GetService<TimeProvider>()));
    services.AddSingleton(sp => new EmulatorJobWorker(
      sp.GetRequiredService<IEmulatorJobStore>(),
      sp.GetRequiredService<EmulatorJobRunners>(),
      sp.GetRequiredService<EmulatorChangeLog>(),
      sp.GetService<TimeProvider>()));
    services.AddSingleton<IEmulatorJobQueue>(sp => sp.GetRequiredService<EmulatorJobWorker>());
    services.AddHostedService(sp => sp.GetRequiredService<EmulatorJobWorker>());
    services.AddSingleton<IEmulatorManagementService>(sp => new EmulatorManagementService(
      sp.GetRequiredService<IEmulatorProviderRegistry>(),
      sp.GetRequiredService<EmulatorUsage>(),
      sp.GetRequiredService<IRecommendedSettingsStore>(),
      sp.GetRequiredService<IEmulatorJobStore>(),
      sp.GetRequiredService<IRootChangeStore>(),
      sp.GetRequiredService<EmulatorSettingsApplier>(),
      sp.GetRequiredService<IEmulatorJobQueue>(),
      sp.GetRequiredService<IQueueRepository>(),
      sp.GetRequiredService<EmulatorChangeLog>(),
      sp.GetRequiredService<IInstallEmulatorLocator>(),
      sp.GetService<TimeProvider>()));
    return services;
  }
}

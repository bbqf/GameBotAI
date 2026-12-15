using GameBot.Domain.Installs;
using GameBot.Emulator.Session;

namespace GameBot.Service.Services.GameInstall;

/// <summary>The <see cref="IDeviceActivityProbe"/> that reads the activity leases of the capture loops (feature 229).</summary>
internal sealed class CaptureActivityProbe(BackgroundScreenCaptureService capture) : IDeviceActivityProbe {
  public bool HasActivity(string deviceSerial) => capture.HasActivityOnDevice(deviceSerial);
}

/// <summary>At service start, changes the jobs of the last service run to <c>interrupted</c> (research.md R-008).</summary>
internal sealed class GameInstallStartupService(GameInstallService service) : IHostedService {
  public Task StartAsync(CancellationToken cancellationToken) {
    service.InitializeAtStartup();
    return Task.CompletedTask;
  }

  public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>Registers the services of the game install (feature 230).</summary>
internal static class GameInstallRegistration {
  /// <summary>Adds the stores, the shell, the locator, the job service, and the startup step.</summary>
  public static IServiceCollection AddGameInstall(this IServiceCollection services, string storageRoot) {
    var useAdb = !string.Equals(Environment.GetEnvironmentVariable("GAMEBOT_USE_ADB"), "false", StringComparison.OrdinalIgnoreCase);
    services.AddSingleton(new GameInstallOptions { StorageRoot = storageRoot, IsSupported = OperatingSystem.IsWindows() && useAdb });
    services.AddSingleton<IInstallJobStore>(_ => new FileInstallJobStore(storageRoot));
    services.AddSingleton<IInstalledGameStore>(sp => new FileInstalledGameStore(storageRoot, sp.GetService<ILogger<FileInstalledGameStore>>()));
    services.AddSingleton<ITrustedGameCertificateStore>(sp => new FileTrustedGameCertificateStore(storageRoot, sp.GetService<ILogger<FileTrustedGameCertificateStore>>()));
    services.AddSingleton<IDeviceInstallShellFactory, AdbDeviceInstallShellFactory>();
    services.AddSingleton<IEmulatorInventory, ProviderEmulatorInventory>();
    services.AddSingleton<IInstallEmulatorLocator, InstallEmulatorLocator>();
    // One runner for each source type (US1: Google Play, US2: APKPure).
    services.AddSingleton<IInstallSourceRunner, PlayStoreInstaller>();
    services.AddSingleton(sp => new CertificateTrustEvaluator(sp.GetRequiredService<ITrustedGameCertificateStore>()));
    services.AddSingleton<PackageVerifyAndInstall>();
    services.AddSingleton<ICatalogGamepackOffer>(sp => new CatalogGamepackOffer(sp.GetRequiredService<GameBot.Domain.Gamepacks.Catalog.GamepackCatalogService>()));
    // No redirect to http: SocketsHttpHandler never follows an https to http redirect. The runner checks the final host.
    services.AddHttpClient(ApkPureInstaller.HttpClientName, client => {
      client.Timeout = TimeSpan.FromHours(2);
      client.DefaultRequestHeaders.UserAgent.ParseAdd("GameBot");
    }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 5 });
    services.AddSingleton<IInstallSourceRunner>(sp => new ApkPureInstaller(
      sp.GetRequiredService<IHttpClientFactory>(),
      sp.GetRequiredService<PackageVerifyAndInstall>(),
      sp.GetRequiredService<ITrustedGameCertificateStore>(),
      sp.GetService<ICatalogGamepackOffer>()));
    // US3 (Advanced): the package folder and the saved sources.
    services.AddSingleton(_ => new PackageFolderService(storageRoot, Environment.GetEnvironmentVariable(PackageFolderService.SettingName)));
    services.AddSingleton<IInstallSourceRepository>(sp => new FileInstallSourceRepository(storageRoot, sp.GetService<ILogger<FileInstallSourceRepository>>()));
    services.AddSingleton<IInstallSourceRunner>(sp => new LocalPackageInstaller(sp.GetRequiredService<PackageFolderService>(), sp.GetRequiredService<PackageVerifyAndInstall>()));
    // FR-050: only the saved address. The client follows no redirect.
    services.AddHttpClient(SavedSourceInstaller.HttpClientName, client => {
      client.Timeout = TimeSpan.FromHours(2);
      client.DefaultRequestHeaders.UserAgent.ParseAdd("GameBot");
    }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
    services.AddSingleton<IInstallSourceRunner>(sp => new SavedSourceInstaller(
      sp.GetRequiredService<IHttpClientFactory>(), sp.GetRequiredService<IInstallSourceRepository>(), sp.GetRequiredService<PackageVerifyAndInstall>()));
    services.AddSingleton(sp => new GameInstallService(
      sp.GetRequiredService<IInstallJobStore>(),
      sp.GetRequiredService<IInstalledGameStore>(),
      sp.GetRequiredService<GameBot.Domain.Games.IGameRepository>(),
      sp.GetRequiredService<IInstallEmulatorLocator>(),
      sp.GetRequiredService<IDeviceInstallShellFactory>(),
      sp.GetRequiredService<QueueExecution.IDeviceClaimRegistry>(),
      sp.GetServices<IInstallSourceRunner>(),
      sp.GetRequiredService<GameBot.Domain.Logging.IStandardLogRepository>(),
      sp.GetRequiredService<GameInstallOptions>(),
      sp.GetRequiredService<ILogger<GameInstallService>>(),
      sp.GetService<TimeProvider>(),
      sp.GetService<BackgroundScreenCaptureService>() is { } capture ? new CaptureActivityProbe(capture) : null,
      sp.GetService<ITrustedGameCertificateStore>()));
    services.AddSingleton<IGameInstallService>(sp => sp.GetRequiredService<GameInstallService>());
    services.AddHostedService<GameInstallStartupService>();
    return services;
  }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.AccountBackups;
using GameBot.Domain.Games;
using GameBot.Service.Services.AccountBackups;
using GameBot.Service.Services.GameInstall;
using GameBot.UnitTests.AccountBackups;
using GameBot.UnitTests.GameInstall;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

#pragma warning disable CA2007, CA2000, CA1849, CA1861

namespace GameBot.IntegrationTests.AccountBackups;

/// <summary>
/// Feature 231, T039 and T051: a backup on one instance with a root change and a restore on a different instance, through the
/// API with the real job service, the real runners, and the real stores. Only the device and LDPlayer are fakes.
/// </summary>
public sealed class AccountBackupIntegrationTests : IDisposable {
  private readonly FakeLocator _locator = new();
  private readonly FakeAccountShellFactory _shells = new();
  private readonly FakeGames _games = new();
  private readonly FakeRootControl _root = new();
  private readonly WebApplicationFactory<Program> _factory;
  private readonly HttpClient _client;
  private readonly string? _prevToken = Environment.GetEnvironmentVariable("GAMEBOT_AUTH_TOKEN");
  private readonly string? _prevAdb = Environment.GetEnvironmentVariable("GAMEBOT_USE_ADB");
  private readonly string? _prevPort = Environment.GetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT");

  public AccountBackupIntegrationTests() {
    var root = TestEnvironment.PrepareCleanDataDir();
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", "true");
    _games.Add(new GameArtifact { Id = "pns", Name = "PNS", PackageName = AccountBackupTestKit.Package });
    _root.Shells = _shells;
    _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.ConfigureServices(services => {
      services.RemoveAll<AccountBackupOptions>();
      services.AddSingleton(new AccountBackupOptions { StorageRoot = root, IsSupported = true });
      services.RemoveAll<IAccountJobStore>();
      services.AddSingleton<IAccountJobStore>(new FileAccountJobStore(root));
      services.RemoveAll<IAccountBackupStore>();
      services.AddSingleton<IAccountBackupStore>(new FileAccountBackupStore(root));
      services.RemoveAll<IRestoreRecordStore>();
      services.AddSingleton<IRestoreRecordStore>(new FileRestoreRecordStore(root));
      services.RemoveAll<IInstallEmulatorLocator>();
      services.AddSingleton<IInstallEmulatorLocator>(_locator);
      services.RemoveAll<IAccountDeviceShellFactory>();
      services.AddSingleton<IAccountDeviceShellFactory>(_shells);
      services.RemoveAll<IRootControl>();
      services.AddSingleton<IRootControl>(_root);
      services.RemoveAll<IGameRepository>();
      services.AddSingleton<IGameRepository>(_games);
      services.RemoveAll<IAccountJobRunner>();
      services.AddSingleton<IAccountJobRunner>(sp => new AccountBackupJobRunner(sp.GetRequiredService<IAccountBackupStore>(), TimeSpan.Zero, _ => long.MaxValue));
      services.AddSingleton<IAccountJobRunner>(sp => new AccountRestoreJobRunner(sp.GetRequiredService<IAccountBackupStore>(), sp.GetRequiredService<IRestoreRecordStore>(), TimeSpan.Zero));
    }));
    _client = _factory.CreateClient();
    _client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");
  }

  public void Dispose() {
    _client.Dispose();
    _factory.Dispose();
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", _prevToken);
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", _prevAdb);
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", _prevPort);
  }

  private FakeAccountShell Device(string serial, string account, bool su) {
    var shell = _shells.Get(serial);
    shell.Su = su;
    shell.Package = new InstalledPackageInfo("7.0.241", 70241, null);
    shell.Files[(AccountDataLocations.Private, AccountBackupTestKit.PrivateFile)] = System.Text.Encoding.UTF8.GetBytes("<map>" + account + "</map>");
    shell.Files[(AccountDataLocations.Shared, AccountBackupTestKit.SharedFile)] = System.Text.Encoding.UTF8.GetBytes("cache-" + account);
    return shell;
  }

  private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
    JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

  private async Task<JsonElement> RunAsync(string url, object body) {
    var response = await _client.PostAsJsonAsync(url, body);
    response.StatusCode.Should().Be(HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
    var id = (await JsonAsync(response)).GetProperty("id").GetString();
    for (var i = 0; i < 400; i++) {
      var job = await JsonAsync(await _client.GetAsync(new Uri($"/api/account-backups/jobs/{id}", UriKind.Relative)));
      if (job.GetProperty("state").GetString() is "done" or "failed" or "cancelled") return job;
      await Task.Delay(25);
    }
    throw new TimeoutException("The job did not end.");
  }

  [Fact]
  public async Task ABackupWithARootChangeAndARestoreOnAnotherInstance() {
    Device("emulator-5554", "A", su: false);
    _root.Modes[0] = false;
    var target = Device("emulator-5558", "C", su: true);

    var refused = await RunAsync("/api/account-backups", new { gameId = "pns", instanceIndex = 0 });
    refused.GetProperty("errorCode").GetString().Should().Be(AccountErrorCodes.ConfirmationRequired);
    _root.Calls.Where(c => c != "recover").Should().BeEmpty("GameBot never changes root with no confirmation");

    var backup = await RunAsync("/api/account-backups", new { gameId = "pns", instanceIndex = 0, confirmations = new[] { "rootRestart" } });
    backup.GetProperty("state").GetString().Should().Be("done", backup.ToString());
    _root.Calls.Where(c => c != "recover").Should().Equal("enable 0", "restore 0");
    _root.Modes[0].Should().BeFalse("root is set back to the value before the backup");

    var restore = await RunAsync("/api/account-backups/restores",
      new { backupId = backup.GetProperty("backupId").GetString(), instanceIndex = 2, confirmations = new[] { "replaceAccount" } });

    restore.GetProperty("state").GetString().Should().Be("done", restore.ToString());
    target.Text(AccountDataLocations.Private, AccountBackupTestKit.PrivateFile).Should().Be("<map>A</map>");
    target.Text(AccountDataLocations.Shared, AccountBackupTestKit.SharedFile).Should().Be("cache-A");
    _root.Calls.Where(c => c != "recover").Should().HaveCount(2, "root was already available on the target");
    var list = await JsonAsync(await _client.GetAsync(new Uri("/api/account-backups", UriKind.Relative)));
    list.GetProperty("items").GetArrayLength().Should().Be(1, "a restore makes no safety backup");
  }

  /// <summary>
  /// T074 (plan, performance goals): the list with 500 backups in the store. The goal is less than 500 ms. The limit of the
  /// test is larger, so a slow CI computer does not fail it. The output gives the measured time.
  /// </summary>
  [Fact]
  public async Task TheListWith500BackupsIsFast() {
    var store = _factory.Services.GetRequiredService<IAccountBackupStore>();
    var tmp = Path.Combine(Path.GetTempPath(), "gamebot-perf-" + Guid.NewGuid().ToString("N"));
    for (var i = 0; i < 500; i++) {
      var folder = Path.Combine(tmp, i.ToString(System.Globalization.CultureInfo.InvariantCulture));
      Directory.CreateDirectory(folder);
      store.Create(new AccountBackup {
        Id = Guid.NewGuid().ToString("N"), Name = $"Backup {i}", GameId = "pns", GameName = "PNS", PackageName = AccountBackupTestKit.Package,
        SourceInstanceName = $"Farm-{i % 4}", SourceInstanceIndex = i % 4, SourceDeviceSerial = "emulator-5554",
        GameVersionName = "7.0.241", GameVersionCode = 70241, CreatedAtUtc = DateTimeOffset.UtcNow.AddMinutes(-i),
        Files = [new AccountBackupFile { Location = AccountDataLocations.Private, Path = AccountBackupTestKit.PrivateFile, Size = 2048, Sha256 = new string('a', 64) }]
      }, folder);
    }
    (await _client.GetAsync(new Uri("/api/account-backups", UriKind.Relative))).EnsureSuccessStatusCode();

    var watch = System.Diagnostics.Stopwatch.StartNew();
    var response = await _client.GetAsync(new Uri("/api/account-backups", UriKind.Relative));
    var list = await JsonAsync(response);
    watch.Stop();

    list.GetProperty("items").GetArrayLength().Should().Be(500);
    Console.WriteLine($"GET /api/account-backups with 500 backups: {watch.ElapsedMilliseconds} ms");
    watch.ElapsedMilliseconds.Should().BeLessThan(2000);
    if (Directory.Exists(tmp)) Directory.Delete(tmp, recursive: true);
  }
}

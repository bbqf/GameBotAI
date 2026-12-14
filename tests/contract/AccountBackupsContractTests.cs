using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GameBot.ContractTests.Gamepacks;
using GameBot.Domain.AccountBackups;
using GameBot.Domain.Games;
using GameBot.Service.Services.AccountBackups;
using GameBot.Service.Services.GameInstall;
using GameBot.UnitTests.AccountBackups;
using GameBot.UnitTests.GameInstall;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

#pragma warning disable CA2007, CA2000, CA1849, CA1861

namespace GameBot.ContractTests;

/// <summary>Feature 231, contracts/account-backups-api.md: backup (T040), restore (T052), and manage (T062).</summary>
public sealed class AccountBackupsContractTests : IDisposable {
  private readonly FakeLocator _locator = new();
  private readonly FakeAccountShellFactory _shells = new();
  private readonly FakeGames _games = new();
  private readonly FakeRootControl _root = new();
  private readonly GamepackContractHost _host;

  public AccountBackupsContractTests() {
    _games.Add(new GameArtifact { Id = "pns", Name = "PNS", PackageName = AccountBackupTestKit.Package });
    _games.Add(new GameArtifact { Id = "nopkg", Name = "No package" });
    _root.Shells = _shells;
    _host = new GamepackContractHost(configure: (services, root) => {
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
    });
  }

  public void Dispose() => _host.Dispose();

  private HttpClient Client => _host.Client;

  private FakeAccountShell Device(string serial, string account, bool su = true) {
    var shell = _shells.Get(serial);
    shell.Su = su;
    shell.Package = new InstalledPackageInfo("7.0.241", 70241, null);
    shell.Files[(AccountDataLocations.Private, AccountBackupTestKit.PrivateFile)] = System.Text.Encoding.UTF8.GetBytes("<map>" + account + "</map>");
    shell.Files[(AccountDataLocations.Shared, AccountBackupTestKit.SharedFile)] = System.Text.Encoding.UTF8.GetBytes("cache-" + account);
    return shell;
  }

  private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
    JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

  private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string title) {
    response.StatusCode.Should().Be(status, await response.Content.ReadAsStringAsync());
    response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    var body = await JsonAsync(response);
    body.GetProperty("title").GetString().Should().Be(title);
    body.GetProperty("detail").GetString().Should().NotBeNullOrWhiteSpace();
    body.GetProperty("fixSteps").ValueKind.Should().Be(JsonValueKind.Array);
    body.GetProperty("actions").ValueKind.Should().Be(JsonValueKind.Array);
  }

  private async Task<JsonElement> WaitForJobAsync(string jobId) {
    for (var i = 0; i < 400; i++) {
      var job = await JsonAsync(await Client.GetAsync(new Uri($"/api/account-backups/jobs/{jobId}", UriKind.Relative)));
      var state = job.GetProperty("state").GetString();
      if (state is "done" or "failed" or "cancelled" or "interrupted") return job;
      await Task.Delay(25);
    }
    throw new TimeoutException("The job did not end.");
  }

  private async Task<JsonElement> BackupAsync(int index, string? name = null) {
    var response = await Client.PostAsJsonAsync("/api/account-backups", new { gameId = "pns", instanceIndex = index, name });
    response.StatusCode.Should().Be(HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
    var job = await JsonAsync(response);
    response.Headers.Location!.ToString().Should().Be($"/api/account-backups/jobs/{job.GetProperty("id").GetString()}");
    var done = await WaitForJobAsync(job.GetProperty("id").GetString()!);
    done.GetProperty("state").GetString().Should().Be("done", done.ToString());
    return done;
  }

  [Fact]
  public async Task DeclarationsAndEmulatorsAreListed() {
    _root.Modes[0] = false;
    var declarations = await JsonAsync(await Client.GetAsync(new Uri("/api/account-backups/declarations", UriKind.Relative)));
    declarations.GetProperty("items").EnumerateArray().Should().Contain(d => d.GetProperty("packageName").GetString() == AccountBackupTestKit.Package);

    var emulators = await JsonAsync(await Client.GetAsync(new Uri("/api/account-backups/emulators", UriKind.Relative)));
    emulators.GetProperty("ldPlayerFound").GetBoolean().Should().BeTrue();
    var first = emulators.GetProperty("items")[0];
    first.GetProperty("name").GetString().Should().Be("Monday");
    first.GetProperty("rootMode").GetBoolean().Should().BeFalse();
  }

  [Fact]
  public async Task ABackupIsListedAndReadable() {
    Device("emulator-5554", "A");

    var job = await BackupAsync(0, "Main");

    var id = job.GetProperty("backupId").GetString()!;
    var list = await JsonAsync(await Client.GetAsync(new Uri("/api/account-backups?gameId=pns", UriKind.Relative)));
    list.GetProperty("items").GetArrayLength().Should().Be(1);
    list.GetProperty("lastRestores").ValueKind.Should().Be(JsonValueKind.Array);
    var backup = await JsonAsync(await Client.GetAsync(new Uri($"/api/account-backups/{id}", UriKind.Relative)));
    backup.GetProperty("name").GetString().Should().Be("Main");
    backup.GetProperty("sourceInstanceName").GetString().Should().Be("Monday");
    backup.GetProperty("files").GetArrayLength().Should().Be(2);

    await AssertProblemAsync(await Client.GetAsync(new Uri("/api/account-backups/0123456789abcdef0123456789abcdef", UriKind.Relative)), HttpStatusCode.NotFound, AccountErrorCodes.AccountBackupNotFound);
  }

  [Fact]
  public async Task TheStartRefusesABadRequest() {
    await AssertProblemAsync(await Client.PostAsJsonAsync("/api/account-backups", new { gameId = "nopkg", instanceIndex = 0 }), HttpStatusCode.Conflict, AccountErrorCodes.GamePackageMissing);
    await AssertProblemAsync(await Client.PostAsJsonAsync("/api/account-backups", new { gameId = "pns" }), HttpStatusCode.BadRequest, AccountErrorCodes.ValidationError);
    await AssertProblemAsync(await Client.PostAsJsonAsync("/api/account-backups", new { gameId = "pns", instanceIndex = 0, confirmations = new[] { "x" } }), HttpStatusCode.BadRequest, AccountErrorCodes.ValidationError);
    await AssertProblemAsync(await Client.GetAsync(new Uri("/api/account-backups/jobs/nope", UriKind.Relative)), HttpStatusCode.NotFound, AccountErrorCodes.AccountJobNotFound);
  }

  [Fact]
  public async Task ThePrecheckGivesTheConfirmationsAndTheBlockingError() {
    Device("emulator-5554", "A", su: false);
    _root.Modes[0] = false;

    var response = await Client.PostAsJsonAsync("/api/account-backups/precheck", new { kind = "backup", gameId = "pns", instanceIndex = 0 });
    response.StatusCode.Should().Be(HttpStatusCode.OK);
    var body = await JsonAsync(response);
    body.GetProperty("needsConfirmation").EnumerateArray().Select(e => e.GetString()).Should().Equal("rootRestart");

    var serialOnly = await JsonAsync(await Client.PostAsJsonAsync("/api/account-backups/precheck", new { kind = "backup", gameId = "pns", deviceSerial = "emulator-5554" }));
    serialOnly.GetProperty("blockingError").GetString().Should().Be(AccountErrorCodes.RootNotAvailable);
  }

  [Fact]
  public async Task ARestoreWritesTheAccountOnAnotherInstanceAndRecordsIt() {
    Device("emulator-5554", "A");
    var target = Device("emulator-5556", "B");
    var backupId = (await BackupAsync(0)).GetProperty("backupId").GetString()!;

    var precheck = await JsonAsync(await Client.PostAsJsonAsync("/api/account-backups/precheck", new { kind = "restore", backupId, instanceIndex = 1 }));
    precheck.GetProperty("needsConfirmation").EnumerateArray().Select(e => e.GetString()).Should().Equal("replaceAccount");

    var response = await Client.PostAsJsonAsync("/api/account-backups/restores", new { backupId, instanceIndex = 1, confirmations = new[] { "replaceAccount" } });
    response.StatusCode.Should().Be(HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
    var job = await WaitForJobAsync((await JsonAsync(response)).GetProperty("id").GetString()!);

    job.GetProperty("state").GetString().Should().Be("done", job.ToString());
    target.Text(AccountDataLocations.Private, AccountBackupTestKit.PrivateFile).Should().Be("<map>A</map>");
    var list = await JsonAsync(await Client.GetAsync(new Uri("/api/account-backups", UriKind.Relative)));
    list.GetProperty("lastRestores")[0].GetProperty("instanceName").GetString().Should().Be("Exo");

    await AssertProblemAsync(await Client.PostAsJsonAsync("/api/account-backups/restores", new { backupId = "0123456789abcdef0123456789abcdef", instanceIndex = 1 }), HttpStatusCode.NotFound, AccountErrorCodes.AccountBackupNotFound);
  }

  [Fact]
  public async Task RenameNoteDeleteDownloadAndImport() {
    Device("emulator-5554", "A");
    var id = (await BackupAsync(0)).GetProperty("backupId").GetString()!;

    var patched = await Client.PatchAsJsonAsync($"/api/account-backups/{id}", new { name = "Renamed", note = "n" });
    patched.StatusCode.Should().Be(HttpStatusCode.OK);
    (await JsonAsync(patched)).GetProperty("note").GetString().Should().Be("n");
    await AssertProblemAsync(await Client.PatchAsJsonAsync($"/api/account-backups/{id}", new { name = new string('x', 101) }), HttpStatusCode.BadRequest, AccountErrorCodes.ValidationError);

    var download = await Client.GetAsync(new Uri($"/api/account-backups/{id}/download", UriKind.Relative));
    download.StatusCode.Should().Be(HttpStatusCode.OK);
    download.Content.Headers.ContentType!.MediaType.Should().Be("application/zip");
    download.Content.Headers.ContentDisposition!.FileName.Should().Contain(".gbaccount.zip");
    var zip = await download.Content.ReadAsByteArrayAsync();

    using var form = new MultipartFormDataContent();
    var file = new ByteArrayContent(zip);
    file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
    form.Add(file, "file", "a.gbaccount.zip");
    var imported = await Client.PostAsync(new Uri("/api/account-backups/import", UriKind.Relative), form);
    imported.StatusCode.Should().Be(HttpStatusCode.Created, await imported.Content.ReadAsStringAsync());
    (await JsonAsync(imported)).GetProperty("reason").GetString().Should().Be("import");

    using var bad = new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "file", "x.zip" } };
    await AssertProblemAsync(await Client.PostAsync(new Uri("/api/account-backups/import", UriKind.Relative), bad), HttpStatusCode.BadRequest, AccountErrorCodes.InvalidBackupFile);

    await AssertProblemAsync(await Client.DeleteAsync(new Uri($"/api/account-backups/{id}", UriKind.Relative)), HttpStatusCode.BadRequest, AccountErrorCodes.ConfirmationRequired);
    (await Client.DeleteAsync(new Uri($"/api/account-backups/{id}?confirm=true", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NoContent);
    await AssertProblemAsync(await Client.DeleteAsync(new Uri($"/api/account-backups/{id}?confirm=true", UriKind.Relative)), HttpStatusCode.NotFound, AccountErrorCodes.AccountBackupNotFound);
  }
}

#pragma warning disable CA2007, CA2000, CA1849 // test code
using FluentAssertions;
using GameBot.Domain.Installs;
using GameBot.Service.Services.GameInstall;
using GameBot.UnitTests.Queues;
using Xunit;

namespace GameBot.UnitTests.GameInstall;

public sealed class PlayStoreInstallerTests : IDisposable {
  private static readonly DateTimeOffset T0 = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
  private readonly string _root = Path.Combine(Path.GetTempPath(), "gb-play-" + Guid.NewGuid().ToString("N"));
  private readonly FakeTimeProvider _clock = new(T0);
  private readonly FakeShell _shell = new("emulator-5554");
  private readonly FileInstallJobStore _store;
  private Action? _onTick;

  public PlayStoreInstallerTests() {
    _store = new FileInstallJobStore(_root);
    _shell.ScreenDump = Dump("install-page.xml");
  }

  public void Dispose() {
    try { Directory.Delete(_root, recursive: true); }
    catch (IOException) { }
  }

  private static string Dump(string name) {
    var dir = AppContext.BaseDirectory;
    while (!string.IsNullOrEmpty(dir) && !Directory.Exists(Path.Combine(dir, "TestAssets"))) dir = Path.GetDirectoryName(dir);
    return File.ReadAllText(Path.Combine(dir!, "TestAssets", "playstore", name));
  }

  private PlayStoreInstaller Installer() => new() {
    Delay = (span, _, ct) => {
      ct.ThrowIfCancellationRequested();
      _clock.Advance(span);
      _onTick?.Invoke();
      return Task.CompletedTask;
    }
  };

  private InstallJobContext Context(int timeoutMinutes = 30) {
    var job = FileInstallJobStoreTests.NewJob("j1") with {
      GameName = "Puzzles", PackageName = "com.example.game", TimeoutMinutes = timeoutMinutes, State = InstallStates.Checking
    };
    _store.SaveJob(job);
    return new InstallJobContext(job, _shell, _store, new InstallRunShared(), Path.Combine(_root, "tmp"), _clock);
  }

  private void InstallOnTap(long code = 70159) => _shell.AfterTap = s => s.Package = new InstalledPackageInfo("7.0.159", code, null);

  private static async Task<InstallJobFailedException> FailsAsync(Func<Task> run) =>
    (await run.Should().ThrowAsync<InstallJobFailedException>()).Which;

  [Fact]
  public async Task NoPlayStoreGivesPlayStoreMissingWithInstallWithoutGoogle() {
    _shell.PlayStore = false;

    var error = await FailsAsync(() => Installer().RunAsync(Context(), CancellationToken.None));

    error.ErrorCode.Should().Be(InstallErrorCodes.PlayStoreMissing);
    InstallErrorCodes.Describe(error.ErrorCode).Actions.Should().Contain(InstallActions.InstallWithoutGoogle);
  }

  [Fact]
  public async Task NoAccountWaitsForTheSignInWithADeadlineAndNoTap() {
    _shell.Account = false;
    var ctx = Context();
    InstallJob? seen = null;
    var ticks = 0;
    _onTick = () => {
      ticks++;
      seen ??= ctx.Job;
      if (ticks == 1) _shell.Taps.Should().BeEmpty();
      if (ticks == 1) _shell.Account = true;
    };
    InstallOnTap();
    var start = _clock.GetUtcNow();
    DateTimeOffset? pageOpened = null;
    _shell.OnShell = args => {
      if (args[0] == "am") pageOpened ??= _clock.GetUtcNow();
      return (0, string.Empty, string.Empty);
    };

    await Installer().RunAsync(ctx, CancellationToken.None);

    seen!.State.Should().Be(InstallStates.WaitingForSignIn);
    seen.SignInDeadlineUtc.Should().Be(start + TimeSpan.FromMinutes(15));
    ctx.Job.State.Should().Be(InstallStates.Installed);
    ctx.Job.SignInDeadlineUtc.Should().BeNull();
    (pageOpened!.Value - start).Should().BeLessThan(TimeSpan.FromSeconds(5), "the account check runs every 3 s and the page opens at once");
  }

  [Fact]
  public async Task FifteenMinutesWithNoAccountGiveSignInTimedOut() {
    _shell.Account = false;

    var error = await FailsAsync(() => Installer().RunAsync(Context(), CancellationToken.None));

    error.ErrorCode.Should().Be(InstallErrorCodes.SignInTimedOut);
    error.EndState.Should().Be(InstallStates.TimedOut);
    _clock.GetUtcNow().Should().BeOnOrAfter(T0 + TimeSpan.FromMinutes(15));
    _shell.Taps.Should().BeEmpty();
  }

  [Fact]
  public async Task AnIntentThatDoesNotResolveGivesPlayStoreMissing() {
    _shell.OnShell = args => args[0] == "am" ? (0, "Error: Activity not started, unable to resolve Intent", string.Empty) : (0, string.Empty, string.Empty);

    var error = await FailsAsync(() => Installer().RunAsync(Context(), CancellationToken.None));

    error.ErrorCode.Should().Be(InstallErrorCodes.PlayStoreMissing);
  }

  [Fact]
  public async Task TheInstallButtonIsTappedOneTimeAndANewVersionCodeGivesInstalled() {
    _shell.Package = new InstalledPackageInfo("7.0.100", 70100, null);
    _shell.ScreenDump = Dump("update-page.xml");
    var ctx = Context();
    var polls = 0;
    _onTick = () => {
      polls++;
      if (polls == 3) _shell.Package = new InstalledPackageInfo("7.0.159", 70159, null);
    };

    await Installer().RunAsync(ctx, CancellationToken.None);

    _shell.Taps.Should().Equal((790, 660));
    ctx.Job.State.Should().Be(InstallStates.Installed);
    ctx.Job.InstalledVersionName.Should().Be("7.0.159");
    ctx.Job.InstalledVersionCode.Should().Be(70159);
    ctx.Job.UserMessage.Should().Be("Puzzles 7.0.159 is installed. It updates itself from Google Play.");
    _shell.ShellCalls.Should().Contain(c => c.SequenceEqual(new[] { "am", "start", "-a", "android.intent.action.VIEW", "-d", "market://details?id=com.example.game", "-p", "com.android.vending" }));
  }

  [Fact]
  public async Task OpenWithNoUpdateGivesAlreadyCurrent() {
    _shell.Package = new InstalledPackageInfo("7.0.159", 70159, null);
    _shell.ScreenDump = Dump("open-page.xml");
    var ctx = Context();

    await Installer().RunAsync(ctx, CancellationToken.None);

    ctx.Job.State.Should().Be(InstallStates.AlreadyCurrent);
    ctx.Job.InstalledVersionCode.Should().Be(70159);
    _shell.Taps.Should().BeEmpty();
  }

  [Fact]
  public async Task TheDownloadShowsTheProgressText() {
    _shell.ScreenDump = Dump("downloading.xml");
    var ctx = Context();
    string? text = null;
    _onTick = () => {
      text ??= ctx.Job.StateText;
      _shell.Package = new InstalledPackageInfo("7.0.159", 70159, null);
    };

    await Installer().RunAsync(ctx, CancellationToken.None);

    text.Should().Be("Downloading 45%");
  }

  [Theory]
  [InlineData("not-compatible.xml", InstallErrorCodes.PlayNotCompatible)]
  [InlineData("not-available-region.xml", InstallErrorCodes.PlayNotAvailableRegion)]
  [InlineData("no-network.xml", InstallErrorCodes.PlayNoNetwork)]
  [InlineData("not-enough-storage.xml", InstallErrorCodes.InsufficientStorage)]
  public async Task EachErrorScreenGivesItsCode(string dump, string code) {
    _shell.ScreenDump = Dump(dump);

    var error = await FailsAsync(() => Installer().RunAsync(Context(), CancellationToken.None));

    error.ErrorCode.Should().Be(code);
    error.EndState.Should().Be(InstallStates.Failed);
  }

  [Theory]
  [InlineData("en-US", InstallErrorCodes.PlayScreenUnknown)]
  [InlineData("", InstallErrorCodes.PlayScreenUnknown)]
  [InlineData("de-DE", InstallErrorCodes.PlayStoreLanguageNotSupported)]
  public async Task AnUnknownScreenFor60SecondsGivesTheCodeOfTheLanguage(string locale, string code) {
    _shell.Locale = locale;
    _shell.ScreenDump = Dump("unknown.xml");

    var error = await FailsAsync(() => Installer().RunAsync(Context(), CancellationToken.None));

    error.ErrorCode.Should().Be(code);
    error.Details.Should().Contain("Something new");
    _clock.GetUtcNow().Should().BeOnOrAfter(T0 + TimeSpan.FromSeconds(60)).And.BeBefore(T0 + TimeSpan.FromSeconds(70));
    _shell.ShellCalls.Should().NotContain(c => c.Any(a => a.Contains("setprop", StringComparison.Ordinal) || a.Contains("locale", StringComparison.OrdinalIgnoreCase)),
      "the service never changes the emulator language");
  }

  [Fact]
  public async Task TheTimeLimitGivesTimedOut() {
    _shell.ScreenDump = Dump("downloading.xml");

    var error = await FailsAsync(() => Installer().RunAsync(Context(timeoutMinutes: 1), CancellationToken.None));

    error.ErrorCode.Should().Be(InstallErrorCodes.TimedOut);
    error.EndState.Should().Be(InstallStates.TimedOut);
    _clock.GetUtcNow().Should().BeOnOrAfter(T0 + TimeSpan.FromMinutes(1));
  }

  [Fact]
  public async Task CancelStopsTheLoop() {
    _shell.ScreenDump = Dump("downloading.xml");
    using var cts = new CancellationTokenSource();
    var polls = 0;
    _onTick = () => { if (++polls == 3) cts.Cancel(); };

    await Installer().Invoking(i => i.RunAsync(Context(), cts.Token)).Should().ThrowAsync<OperationCanceledException>();

    polls.Should().BeLessThan(5);
  }

  [Fact]
  public async Task ARemovedAccountWaitsForANewSignInAndOpensThePageAgain() {
    _shell.ScreenDump = Dump("sign-in.xml");
    var ctx = Context();
    var sawWait = false;
    _onTick = () => {
      if (ctx.Job.State == InstallStates.WaitingForSignIn) {
        sawWait = true;
        _shell.Account = true;
        _shell.ScreenDump = Dump("install-page.xml");
      }
    };
    // The account is gone when the page asks for a sign-in.
    _shell.OnShell = args => {
      if (args[0] == "uiautomator" && _shell.ScreenDump.Contains("Sign in to find", StringComparison.Ordinal)) _shell.Account = false;
      return (0, string.Empty, string.Empty);
    };
    InstallOnTap();

    await Installer().RunAsync(ctx, CancellationToken.None);

    sawWait.Should().BeTrue();
    ctx.Job.State.Should().Be(InstallStates.Installed);
    _shell.ShellCalls.Count(c => c[0] == "am").Should().Be(2);
  }
}

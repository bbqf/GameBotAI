using System.Globalization;
using GameBot.Domain.Installs;
using GameBot.Emulator.PlayStore;

namespace GameBot.Service.Services.GameInstall;

/// <summary>
/// Installs a game through the Play Store app on the emulator (feature 230, US1, research.md R-004). The service never
/// signs in, never keeps Google credentials, and never changes the emulator language.
/// </summary>
internal sealed class PlayStoreInstaller : IInstallSourceRunner {
  internal const string PlayStorePackage = "com.android.vending";
  internal const string DumpPath = "/sdcard/gamebot-ui.xml";

  /// <summary>The time between two account checks during the wait for the sign-in.</summary>
  public TimeSpan SignInPoll { get; init; } = TimeSpan.FromSeconds(3);

  /// <summary>The longest wait for the sign-in (FR-012).</summary>
  public TimeSpan SignInLimit { get; init; } = TimeSpan.FromMinutes(15);

  /// <summary>The time between two reads of the screen.</summary>
  public TimeSpan ScreenPoll { get; init; } = TimeSpan.FromSeconds(2);

  /// <summary>The longest time with a page that the parser cannot read (FR-017).</summary>
  public TimeSpan UnknownLimit { get; init; } = TimeSpan.FromSeconds(60);

  /// <summary>The wait between two polls. Tests replace it to move a fake clock.</summary>
  internal Func<TimeSpan, TimeProvider, CancellationToken, Task> Delay { get; init; } =
    (span, time, ct) => Task.Delay(span, time, ct);

  public string SourceType => InstallSourceTypes.GooglePlay;

  public async Task RunAsync(InstallJobContext context, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(context);
    var shell = context.Shell;
    var job = context.Job;

    if (!await shell.HasPlayStoreAsync(ct).ConfigureAwait(false)) {
      throw new InstallJobFailedException(InstallErrorCodes.PlayStoreMissing, "pm path com.android.vending gave no package.");
    }

    var locale = await shell.GetLocaleAsync(ct).ConfigureAwait(false);
    var before = await shell.GetInstalledPackageAsync(job.PackageName, ct).ConfigureAwait(false);

    await WaitForSignInAsync(context, ct).ConfigureAwait(false);
    await OpenPageAsync(context, ct).ConfigureAwait(false);

    var deadline = context.UtcNow + TimeSpan.FromMinutes(Math.Clamp(job.TimeoutMinutes, 1, 180));
    var tapped = false;
    DateTimeOffset? unknownSince = null;
    var lastDump = string.Empty;

    while (true) {
      ct.ThrowIfCancellationRequested();

      var now = await shell.GetInstalledPackageAsync(job.PackageName, ct).ConfigureAwait(false);
      if (now is not null && (before is null || now.VersionCode != before.VersionCode)) {
        Finish(context, InstallStates.Installed, now);
        return;
      }

      if (context.UtcNow >= deadline) {
        throw new InstallJobFailedException(InstallErrorCodes.TimedOut, Describe(locale, lastDump)) { EndState = InstallStates.TimedOut };
      }

      lastDump = await ReadScreenAsync(shell, ct).ConfigureAwait(false);
      var screen = PlayStoreScreenParser.Parse(lastDump);
      if (screen.State != PlayStoreScreenState.Unknown) unknownSince = null;

      switch (screen.State) {
        case PlayStoreScreenState.InstallButton:
          if (!tapped && screen.TapX is { } x && screen.TapY is { } y) {
            await shell.TapAsync(x, y, ct).ConfigureAwait(false);
            tapped = true;
            context.SetState(InstallStates.WaitingForPlayStore, "Starting the download…");
          }
          break;

        case PlayStoreScreenState.AlreadyCurrent:
          if (!tapped && before is not null) {
            Finish(context, InstallStates.AlreadyCurrent, before);
            return;
          }
          break;

        case PlayStoreScreenState.Downloading:
          context.SetState(InstallStates.Downloading, screen.ProgressText is { Length: > 0 } p ? $"Downloading {p}" : "Downloading…");
          break;

        case PlayStoreScreenState.SignInRequired:
          // The account was removed during the install: wait for a new sign-in, then open the page again.
          await WaitForSignInAsync(context, ct).ConfigureAwait(false);
          await OpenPageAsync(context, ct).ConfigureAwait(false);
          tapped = false;
          break;

        case PlayStoreScreenState.NotCompatible:
          throw new InstallJobFailedException(InstallErrorCodes.PlayNotCompatible, lastDump);
        case PlayStoreScreenState.NotAvailableRegion:
          throw new InstallJobFailedException(InstallErrorCodes.PlayNotAvailableRegion, lastDump);
        case PlayStoreScreenState.NoNetwork:
          throw new InstallJobFailedException(InstallErrorCodes.PlayNoNetwork, lastDump);
        case PlayStoreScreenState.InsufficientStorage:
          throw new InstallJobFailedException(InstallErrorCodes.InsufficientStorage, lastDump);

        default:
          unknownSince ??= context.UtcNow;
          if (context.UtcNow - unknownSince >= UnknownLimit) {
            var english = string.IsNullOrWhiteSpace(locale) || locale.StartsWith("en", StringComparison.OrdinalIgnoreCase);
            var code = english ? InstallErrorCodes.PlayScreenUnknown : InstallErrorCodes.PlayStoreLanguageNotSupported;
            throw new InstallJobFailedException(code, Describe(locale, lastDump));
          }
          break;
      }

      await Delay(ScreenPoll, context.Time, ct).ConfigureAwait(false);
    }
  }

  private async Task WaitForSignInAsync(InstallJobContext context, CancellationToken ct) {
    var shell = context.Shell;
    if (await shell.HasGoogleAccountAsync(ct).ConfigureAwait(false)) return;

    var deadline = context.UtcNow + SignInLimit;
    context.Update(j => j with {
      State = InstallStates.WaitingForSignIn,
      StateText = null,
      SignInDeadlineUtc = deadline
    });

    while (true) {
      await Delay(SignInPoll, context.Time, ct).ConfigureAwait(false);
      if (await shell.HasGoogleAccountAsync(ct).ConfigureAwait(false)) break;
      if (context.UtcNow >= deadline) {
        throw new InstallJobFailedException(InstallErrorCodes.SignInTimedOut, details: null) { EndState = InstallStates.TimedOut };
      }
    }

    context.Update(j => j with { SignInDeadlineUtc = null });
  }

  private static async Task OpenPageAsync(InstallJobContext context, CancellationToken ct) {
    context.SetState(InstallStates.WaitingForPlayStore, "Opening the game page in Google Play…");
    var (code, stdout, stderr) = await context.Shell.ShellAsync(
      ["am", "start", "-a", "android.intent.action.VIEW", "-d", "market://details?id=" + context.Job.PackageName, "-p", PlayStorePackage],
      ct).ConfigureAwait(false);
    var text = stdout + "\n" + stderr;
    if (text.Contains("unable to resolve Intent", StringComparison.OrdinalIgnoreCase) || (code != 0 && text.Contains("Error", StringComparison.Ordinal))) {
      throw new InstallJobFailedException(InstallErrorCodes.PlayStoreMissing, text.Trim());
    }
  }

  private static async Task<string> ReadScreenAsync(IDeviceInstallShell shell, CancellationToken ct) {
    await shell.ShellAsync(["uiautomator", "dump", DumpPath], ct).ConfigureAwait(false);
    var (code, stdout, _) = await shell.ShellAsync(["cat", DumpPath], ct).ConfigureAwait(false);
    return code == 0 ? stdout : string.Empty;
  }

  private static void Finish(InstallJobContext context, string state, InstalledPackageInfo package) {
    var job = context.Job;
    var version = package.VersionName ?? package.VersionCode.ToString(CultureInfo.InvariantCulture);
    context.Succeed(state, package.VersionName, package.VersionCode);
    var sentence = state == InstallStates.AlreadyCurrent
      ? $"{job.GameName} {version} is already up to date. It updates itself from Google Play."
      : $"{job.GameName} {version} is installed. It updates itself from Google Play.";
    context.Update(j => j with { UserMessage = sentence });
  }

  private static string Describe(string locale, string dump) =>
    $"Emulator language: {(string.IsNullOrWhiteSpace(locale) ? "unknown" : locale)}\nLast screen:\n{dump}";
}

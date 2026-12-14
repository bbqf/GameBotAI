using System.Globalization;
using GameBot.Domain.Installs;
using GameBot.Emulator.Packages;

namespace GameBot.Service.Services.GameInstall;

/// <summary>
/// Checks a set of game files and installs them (feature 230, FR-031 to FR-038, research.md R-002, R-012 to R-014). The
/// order is: the file checks, the device checks, the certificate check with the risk warning, the install, the expansion
/// files, and the installed version. The file checks and the device checks have no override.
/// </summary>
internal sealed class PackageVerifyAndInstall {
  /// <summary>The installer package of the Play Store (research.md R-014).</summary>
  public const string PlayStoreInstaller = "com.android.vending";

  private readonly CertificateTrustEvaluator _evaluator;

  public PackageVerifyAndInstall(CertificateTrustEvaluator evaluator) {
    _evaluator = evaluator ?? throw new ArgumentNullException(nameof(evaluator));
  }

  /// <summary>The time limit of the risk warning (FR-034). Tests make it short.</summary>
  public TimeSpan DecisionLimit { get; set; } = TimeSpan.FromMinutes(30);

  /// <summary>Checks and installs the files. Ends the job with success, or throws <see cref="InstallJobFailedException"/>.</summary>
  /// <param name="context">The job.</param>
  /// <param name="files">The files of one install.</param>
  /// <param name="sourceLabel">The text for the source, for example "APKPure".</param>
  /// <param name="extraTrustedSha256">The fingerprint of a saved source, or null (FR-051).</param>
  /// <param name="ct">Cancels the install.</param>
  public async Task RunAsync(InstallJobContext context, PackageFileSet files, string sourceLabel, IReadOnlyList<string>? extraTrustedSha256, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(context);
    ArgumentNullException.ThrowIfNull(files);
    var job = context.Job;
    var shell = context.Shell;

    context.SetState(InstallStates.Verifying, "Checking the game file");
    var baseFile = CheckFiles(files, job.PackageName);
    var info = baseFile.Info;
    context.Update(j => j with { DownloadedVersionName = info.VersionName ?? j.DownloadedVersionName });

    await CheckDeviceAsync(shell, files, info, job.PackageName, ct).ConfigureAwait(false);

    var check = SharedCheck(context, job.PackageName, info, sourceLabel, extraTrustedSha256);
    context.Update(j => j with { CertificateCheck = check });
    var accepted = false;
    if (CertificateCheckResults.NeedsDecision(check.Result)) {
      await WaitForRiskDecisionAsync(context, check, ct).ConfigureAwait(false);
      accepted = true;
    }

    var installer = await shell.HasPlayStoreAsync(ct).ConfigureAwait(false) ? PlayStoreInstaller : null;
    context.SetState(InstallStates.Installing, "Installing the game");
    var ordered = files.Files.OrderBy(f => f.Info.IsBase ? 0 : 1).ThenBy(f => f.Info.SplitName, StringComparer.Ordinal).Select(f => f.Path).ToList();
    var result = await shell.InstallAsync(ordered, installer, ct).ConfigureAwait(false);
    if (!result.Success) {
      throw new InstallJobFailedException(result.ErrorCode ?? InstallErrorCodes.InstallFailed, result.AndroidText);
    }

    if (files.Expansions.Count > 0) {
      context.SetState(InstallStates.CopyingExpansions, "Copying the game data files");
      foreach (var expansion in files.Expansions) {
        var target = "/sdcard/" + expansion.DevicePath;
        if (!await shell.PushAsync(expansion.LocalPath, target, ct).ConfigureAwait(false)) {
          throw new InstallJobFailedException(InstallErrorCodes.InstallFailed, $"GameBot could not copy the file {target} to the emulator.");
        }
      }
    }

    var installed = await shell.GetInstalledPackageAsync(job.PackageName, ct).ConfigureAwait(false);
    var versionName = installed?.VersionName ?? info.VersionName;
    var versionCode = installed?.VersionCode ?? info.VersionCode;
    var gamepacks = string.Join(", ", check.Trusted.Where(t => t.Sha256 == check.FileSha256).Select(t => t.GamepackName).Distinct(StringComparer.OrdinalIgnoreCase));
    var message = accepted
      ? $"{GameName(job)} {versionName} is installed with your risk acceptance. This game does not update itself. Click Update when the game asks for a new version."
      : $"{GameName(job)} {versionName} is installed. The file is the original game: its certificate agrees with the gamepack {gamepacks}. This game does not update itself. Click Update when the game asks for a new version.";
    context.Update(j => j with { UserMessage = message });
    context.Succeed(InstallStates.Installed, versionName, versionCode);
  }

  /// <summary>The file checks of FR-042 and FR-043. Gives the base file.</summary>
  internal static PackageFile CheckFiles(PackageFileSet files, string packageName) {
    if (files.Files.Count == 0) throw new InstallJobFailedException(InstallErrorCodes.InvalidPackage, "No package file.");
    var wrong = files.Files.FirstOrDefault(f => !string.Equals(f.Info.PackageName, packageName, StringComparison.Ordinal));
    if (wrong is not null) {
      throw new InstallJobFailedException(InstallErrorCodes.PackageMismatch, $"File package: {wrong.Info.PackageName}. Game package: {packageName}.");
    }

    var bases = files.Files.Where(f => f.Info.IsBase).ToList();
    if (bases.Count != 1) {
      throw new InstallJobFailedException(InstallErrorCodes.SplitSetInvalid, bases.Count == 0 ? "The files have no base file." : "The files have more than one base file.");
    }

    var baseInfo = bases[0].Info;
    var other = files.Files.FirstOrDefault(f => f.Info.VersionCode != baseInfo.VersionCode
      || !string.Equals(f.Info.CertificateSha256, baseInfo.CertificateSha256, StringComparison.Ordinal));
    if (other is not null) {
      throw new InstallJobFailedException(InstallErrorCodes.SplitSetInvalid,
        $"{Path.GetFileName(other.Path)} has version {other.Info.VersionCode.ToString(CultureInfo.InvariantCulture)}. The base file has version {baseInfo.VersionCode.ToString(CultureInfo.InvariantCulture)}. The certificates must also agree.");
    }

    return bases[0];
  }

  /// <summary>The device checks of research.md R-002: version, Android version, processor type, and free space.</summary>
  private static async Task CheckDeviceAsync(IDeviceInstallShell shell, PackageFileSet files, PackageInfo info, string packageName, CancellationToken ct) {
    var installed = await shell.GetInstalledPackageAsync(packageName, ct).ConfigureAwait(false);
    if (installed is not null && installed.VersionCode > info.VersionCode) {
      throw new InstallJobFailedException(InstallErrorCodes.VersionDowngrade,
        $"Installed: {installed.VersionName} ({installed.VersionCode.ToString(CultureInfo.InvariantCulture)}). File: {info.VersionName} ({info.VersionCode.ToString(CultureInfo.InvariantCulture)}).");
    }

    if (info.MinSdk is { } min && await shell.GetSdkLevelAsync(ct).ConfigureAwait(false) is { } sdk && sdk < min) {
      throw new InstallJobFailedException(InstallErrorCodes.AndroidTooOld,
        $"The game needs Android SDK {min.ToString(CultureInfo.InvariantCulture)}. The emulator has SDK {sdk.ToString(CultureInfo.InvariantCulture)}.");
    }

    var fileAbis = files.Files.SelectMany(f => f.Info.NativeAbis).Distinct(StringComparer.Ordinal).ToList();
    if (fileAbis.Count > 0) {
      var deviceAbis = await shell.GetAbiListAsync(ct).ConfigureAwait(false);
      if (deviceAbis.Count > 0 && !fileAbis.Intersect(deviceAbis, StringComparer.Ordinal).Any()) {
        throw new InstallJobFailedException(InstallErrorCodes.CpuNotSupported,
          $"The game has {string.Join(", ", fileAbis)}. The emulator has {string.Join(", ", deviceAbis)}.");
      }
    }

    var size = files.Files.Sum(f => f.Info.SizeBytes) + files.Expansions.Sum(e => new FileInfo(e.LocalPath).Length);
    if (await shell.GetFreeDataBytesAsync(ct).ConfigureAwait(false) is { } free && free < size) {
      throw new InstallJobFailedException(InstallErrorCodes.InsufficientStorage,
        $"The files need {size.ToString(CultureInfo.InvariantCulture)} bytes. The emulator has {free.ToString(CultureInfo.InvariantCulture)} bytes free.");
    }
  }

  // The jobs of one run share the check of the same file (research.md R-008a).
  private CertificateCheck SharedCheck(InstallJobContext context, string packageName, PackageInfo info, string sourceLabel, IReadOnlyList<string>? extra) {
    lock (context.Run.Lock) {
      if (context.Run.SharedCertificateCheck is { } shared
          && string.Equals(shared.FileSha256, AndroidPackageRules.NormalizeSha256(info.CertificateSha256) ?? string.Empty, StringComparison.Ordinal)) {
        return shared;
      }

      var check = _evaluator.Evaluate(packageName, info.CertificateSha256, info.CertificateSha1, sourceLabel, extra);
      context.Run.SharedCertificateCheck = check;
      return check;
    }
  }

  private async Task WaitForRiskDecisionAsync(InstallJobContext context, CertificateCheck check, CancellationToken ct) {
    RiskAcceptance? earlier;
    lock (context.Run.Lock) earlier = context.Run.RiskAcceptance;
    if (earlier is not null && string.Equals(earlier.FileSha256, check.FileSha256, StringComparison.Ordinal)) {
      // A later job of the same run uses the recorded answer, with its own copy for the log.
      context.Update(j => j with { RiskAcceptance = earlier with { } });
      return;
    }

    var decision = await context.WaitForDecisionAsync(InstallStates.AwaitingRiskDecision, DecisionLimit, null, ct).ConfigureAwait(false);
    if (decision is null) {
      throw new InstallJobFailedException(InstallErrorCodes.RiskDecisionTimedOut, details: null) { EndState = InstallStates.Cancelled };
    }

    if (!decision.Accepted) throw new OperationCanceledException(ct);

    var acceptance = new RiskAcceptance {
      AcceptedBy = decision.AcceptedBy,
      AcceptedAtUtc = context.UtcNow,
      CheckResult = check.Result,
      FileSha256 = check.FileSha256,
      TrustedSha256 = check.Trusted.Select(t => t.Sha256).Distinct(StringComparer.Ordinal).ToList()
    };
    lock (context.Run.Lock) context.Run.RiskAcceptance = acceptance;
    context.Update(j => j with { RiskAcceptance = acceptance });
  }

  private static string GameName(InstallJob job) => string.IsNullOrWhiteSpace(job.GameName) ? "The game" : job.GameName;
}

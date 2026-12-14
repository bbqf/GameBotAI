namespace GameBot.Domain.Installs;

/// <summary>The states of an <see cref="InstallJob"/> (feature 230, data-model.md).</summary>
public static class InstallStates {
  public const string Queued = "queued";
  public const string StartingEmulator = "startingEmulator";
  public const string Checking = "checking";
  public const string WaitingForSignIn = "waitingForSignIn";
  public const string WaitingForPlayStore = "waitingForPlayStore";
  public const string AwaitingGamepackDecision = "awaitingGamepackDecision";
  public const string Downloading = "downloading";
  public const string Verifying = "verifying";
  public const string AwaitingRiskDecision = "awaitingRiskDecision";
  public const string Installing = "installing";
  public const string CopyingExpansions = "copyingExpansions";
  public const string Installed = "installed";
  public const string AlreadyCurrent = "alreadyCurrent";
  public const string Failed = "failed";
  public const string Cancelled = "cancelled";
  public const string TimedOut = "timedOut";
  public const string Interrupted = "interrupted";

  private static readonly HashSet<string> EndStates = new(StringComparer.Ordinal) {
    Installed, AlreadyCurrent, Failed, Cancelled, TimedOut, Interrupted
  };

  /// <summary>True for an end state: installed, already current, failed, cancelled, timed out, or interrupted.</summary>
  public static bool IsEnd(string? state) => state is not null && EndStates.Contains(state);

  /// <summary>True for each state that is not an end state.</summary>
  public static bool IsActive(string? state) => state is not null && !IsEnd(state);

  /// <summary>True for an end state that is a success: installed or already current.</summary>
  public static bool IsSuccess(string? state) => state is Installed or AlreadyCurrent;
}

/// <summary>The sources of an install (feature 230).</summary>
public static class InstallSourceTypes {
  public const string GooglePlay = "googlePlay";
  public const string ApkPure = "apkPure";
  public const string Local = "local";
  public const string SavedSource = "savedSource";

  /// <summary>All valid values.</summary>
  public static IReadOnlyList<string> All { get; } = [GooglePlay, ApkPure, Local, SavedSource];

  /// <summary>True when the value is one of <see cref="All"/>.</summary>
  public static bool IsValid(string? value) => value is GooglePlay or ApkPure or Local or SavedSource;
}

/// <summary>The results of a <see cref="CertificateCheck"/> (research.md R-012).</summary>
public static class CertificateCheckResults {
  public const string Agrees = "agrees";
  public const string NoTrustedFingerprint = "noTrustedFingerprint";
  public const string DifferentFingerprint = "differentFingerprint";

  /// <summary>True when the result needs a risk decision of the user.</summary>
  public static bool NeedsDecision(string? result) => result is NoTrustedFingerprint or DifferentFingerprint;
}

/// <summary>One install of one game on one emulator (feature 230). The service replaces the record at each change.</summary>
public sealed record InstallJob {
  public required string Id { get; init; }
  public required string RunId { get; init; }
  public int Order { get; init; } = 1;
  public required string GameId { get; init; }
  public string GameName { get; init; } = string.Empty;
  public required string PackageName { get; init; }
  public int? InstanceIndex { get; init; }
  public string? InstanceName { get; init; }
  public required string DeviceSerial { get; init; }
  public required string SourceType { get; init; }
  public IReadOnlyList<string> FileNames { get; init; } = [];
  public string? SavedSourceId { get; init; }
  public int TimeoutMinutes { get; init; } = 30;
  public string State { get; init; } = InstallStates.Queued;
  public string? StateText { get; init; }
  public string? DownloadedVersionName { get; init; }
  public string? InstalledVersionName { get; init; }
  public long? InstalledVersionCode { get; init; }
  public CertificateCheck? CertificateCheck { get; init; }
  public RiskAcceptance? RiskAcceptance { get; init; }
  public DateTimeOffset? DecisionDeadlineUtc { get; init; }
  public OfferedGamepack? OfferedGamepack { get; init; }
  public DateTimeOffset? SignInDeadlineUtc { get; init; }
  public string? ErrorCode { get; init; }
  public string? UserMessage { get; init; }
  public IReadOnlyList<string> FixSteps { get; init; } = [];
  public IReadOnlyList<string> Actions { get; init; } = [];
  public string? Details { get; init; }
  public string? StartedBy { get; init; }
  public DateTimeOffset CreatedAtUtc { get; init; }
  public DateTimeOffset? EndedAtUtc { get; init; }
}

/// <summary>The result of the compare of the file certificate with the trusted fingerprints (research.md R-012).</summary>
public sealed record CertificateCheck {
  public required string Result { get; init; }
  public required string FileSha256 { get; init; }
  public string? FileSha1 { get; init; }
  public IReadOnlyList<TrustedGameCertificate> Trusted { get; init; } = [];
  public IReadOnlyList<TrustedGameCertificate> Ignored { get; init; } = [];
  public string SourceLabel { get; init; } = string.Empty;
}

/// <summary>The decision of the user to install a file with a certificate warning (FR-034).</summary>
public sealed record RiskAcceptance {
  public string? AcceptedBy { get; init; }
  public DateTimeOffset AcceptedAtUtc { get; init; }
  public required string CheckResult { get; init; }
  public required string FileSha256 { get; init; }
  public IReadOnlyList<string> TrustedSha256 { get; init; } = [];
}

/// <summary>The catalog gamepack that the wizard offers before a download (FR-039).</summary>
public sealed record OfferedGamepack(string Name, string Version);

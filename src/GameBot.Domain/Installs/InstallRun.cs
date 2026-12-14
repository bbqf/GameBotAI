namespace GameBot.Domain.Installs;

/// <summary>The states of an <see cref="InstallRun"/>.</summary>
public static class InstallRunStates {
  public const string Running = "running";
  public const string Completed = "completed";
  public const string Cancelled = "cancelled";
  public const string Interrupted = "interrupted";
}

/// <summary>
/// One wizard run for one game on one or more emulators (feature 230, research.md R-008a). The jobs run one after another.
/// </summary>
public sealed record InstallRun {
  public required string Id { get; init; }
  public required string GameId { get; init; }
  public required string SourceType { get; init; }
  public IReadOnlyList<string> JobIds { get; init; } = [];
  public string State { get; init; } = InstallRunStates.Running;
  public string? SharedFileFolder { get; init; }
  public CertificateCheck? SharedCertificateCheck { get; init; }
  public bool? GamepackDecision { get; init; }
  public RiskAcceptance? RiskAcceptance { get; init; }
  public InstallRunSummary Summary { get; init; } = new();
  public DateTimeOffset CreatedAtUtc { get; init; }
  public DateTimeOffset? EndedAtUtc { get; init; }
}

/// <summary>The counts of a run, for the text "Installed on 2 of 3 emulators".</summary>
public sealed record InstallRunSummary {
  public int Installed { get; init; }
  public int UpToDate { get; init; }
  public int Failed { get; init; }
  public int Cancelled { get; init; }
  public int Total { get; init; }

  /// <summary>Counts the end states of the jobs. A job in an active state is not counted, except in <see cref="Total"/>.</summary>
  /// <param name="jobs">The jobs of the run.</param>
  /// <returns>The summary.</returns>
  public static InstallRunSummary From(IReadOnlyCollection<InstallJob> jobs) {
    ArgumentNullException.ThrowIfNull(jobs);
    return new InstallRunSummary {
      Installed = jobs.Count(j => j.State == InstallStates.Installed),
      UpToDate = jobs.Count(j => j.State == InstallStates.AlreadyCurrent),
      Failed = jobs.Count(j => j.State is InstallStates.Failed or InstallStates.TimedOut or InstallStates.Interrupted),
      Cancelled = jobs.Count(j => j.State == InstallStates.Cancelled),
      Total = jobs.Count
    };
  }
}

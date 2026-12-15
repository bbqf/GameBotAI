using System.Threading.Channels;
using GameBot.Domain.Emulators;
using Microsoft.Extensions.Hosting;

namespace GameBot.Service.Services.Emulators;

/// <summary>
/// Runs the emulator jobs one at a time in the order of the requests (feature 234, research.md R-008). At the start of the
/// service it sets each job that was in the state waiting or running to failed with the code <c>service_stopped</c>. It
/// does not delete any instance.
/// </summary>
internal sealed class EmulatorJobWorker : BackgroundService, IEmulatorJobQueue {
  private readonly Channel<string> _channel = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
  private readonly IEmulatorJobStore _jobs;
  private readonly EmulatorJobRunners _runners;
  private readonly EmulatorChangeLog _log;
  private readonly TimeProvider _time;

  public EmulatorJobWorker(IEmulatorJobStore jobs, EmulatorJobRunners runners, EmulatorChangeLog log, TimeProvider? time = null) {
    _jobs = jobs;
    _runners = runners;
    _log = log;
    _time = time ?? TimeProvider.System;
  }

  /// <inheritdoc />
  public void Enqueue(string jobId) => _channel.Writer.TryWrite(jobId);

  /// <inheritdoc />
  public override Task StartAsync(CancellationToken cancellationToken) {
    RecoverInterrupted();
    return base.StartAsync(cancellationToken);
  }

  /// <summary>Sets each unfinished job to failed with the code service_stopped.</summary>
  /// <returns>The number of jobs that changed.</returns>
  internal int RecoverInterrupted() {
    var count = 0;
    var info = EmulatorErrorCodes.Describe(EmulatorErrorCodes.ServiceStopped);
    foreach (var job in _jobs.FindUnfinished()) {
      _jobs.Save(job with {
        State = EmulatorJobStates.Failed,
        Step = null,
        ErrorCode = info.Code,
        ErrorText = info.UserMessage,
        EndedAtUtc = _time.GetUtcNow()
      });
      count++;
    }
    return count;
  }

  /// <summary>Runs one job and writes the log entry and the alert.</summary>
  /// <param name="jobId">The job ID.</param>
  /// <param name="ct">Cancels the work.</param>
  internal async Task ProcessAsync(string jobId, CancellationToken ct) {
    var job = _jobs.Find(jobId);
    if (job is null || job.State != EmulatorJobStates.Waiting) return;
    var final = await _runners.RunAsync(job, ct).ConfigureAwait(false);
    var action = final.Kind switch {
      EmulatorJobKinds.Create => "Create",
      EmulatorJobKinds.Copy => "Copy",
      EmulatorJobKinds.Delete => "Delete",
      _ => "Apply recommended settings"
    };
    if (final.State == EmulatorJobStates.Done) {
      await _log.WriteDoneAsync(action, final.InstanceName, final.InstanceIndex, final.BackupResult is null ? string.Empty : "backup " + final.BackupResult).ConfigureAwait(false);
    }
    else if (final.State == EmulatorJobStates.Failed) {
      await _log.WriteFailedAsync(action, final.InstanceName, final.InstanceIndex, final.ErrorCode ?? EmulatorErrorCodes.CommandFailed, final.ErrorText ?? "The work failed.", string.Empty).ConfigureAwait(false);
    }
  }

  protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
    try {
      await foreach (var id in _channel.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false)) {
        try {
          await ProcessAsync(id, stoppingToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException) {
          // The job ends in the state running. The next start of the service sets it to failed.
        }
      }
    }
    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) {
      // The host stops.
    }
  }
}

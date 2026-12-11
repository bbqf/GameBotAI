using GameBot.Service.Hosted;
using GameBot.Domain.Commands;
using GameBot.Domain.Triggers;
using GameBot.Service;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GameBot.Service.Endpoints;

/// <summary>
/// Exposes operational metrics for trigger evaluation cycles.
/// </summary>
internal static class MetricsEndpoints {
  public static IEndpointRouteBuilder MapMetricsEndpoints(this IEndpointRouteBuilder app) {
    var group = app.MapGroup(ApiRoutes.Metrics).WithTags("Metrics");

    group.MapGet("/triggers", (ITriggerEvaluationMetrics metrics) => {
      // Snapshot current counters; simple anonymous object for JSON
      return Results.Ok(new {
        evaluations = metrics.Evaluations,
        skippedNoSessions = metrics.SkippedNoSessions,
        overlapSkipped = metrics.OverlapSkipped,
        lastCycleDurationMs = metrics.LastCycleDurationMs
      });
    })
    .WithName("GetTriggerEvaluationMetrics")
    ;

    group.MapGet("/domain", async (ICommandRepository commands, ITriggerRepository triggers, CancellationToken ct) => {
      var commandList = await commands.ListAsync(ct).ConfigureAwait(false);
      var triggerList = await triggers.ListAsync(ct).ConfigureAwait(false);
      var primitiveActions = commandList.Sum(command => command.Steps.Count(step => step.Type == GameBot.Domain.Commands.CommandStepType.PrimitiveTap));
      return Results.Ok(new {
        primitiveActions,
        commands = commandList.Count,
        triggers = triggerList.Count
      });
    })
    .WithName("GetDomainObjectCounts")
    ;

    group.MapGet("/process", (IConfiguration config) => {
      // Working set and managed memory snapshot in MB
      var wsBytes = System.Diagnostics.Process.GetCurrentProcess().WorkingSet64;
      var managedBytes = GC.GetTotalMemory(forceFullCollection: false);
      var wsMb = wsBytes / (1024.0 * 1024.0);
      var managedMb = managedBytes / (1024.0 * 1024.0);

      // Optional budget from config: Service:ResourceBudget:MaxWorkingSetMB (env Service__ResourceBudget__MaxWorkingSetMB)
      var budgetStr = config["Service:ResourceBudget:MaxWorkingSetMB"];
      double? budgetMb = null;
      if (double.TryParse(budgetStr, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsed)) {
        budgetMb = parsed;
      }

      return Results.Ok(new {
        workingSetMB = Math.Round(wsMb, 2),
        managedMemoryMB = Math.Round(managedMb, 2),
        budgetMB = budgetMb
      });
    })
    .WithName("GetProcessMetrics");

    // Feature 229 (FR-011): the memory use of the service. The access gate protects the /api/metrics group.
    group.MapGet("/memory", (HttpContext ctx) => Results.Ok(ReadMemoryMetrics(ctx.RequestServices)))
    .WithName("GetMemoryMetrics")
    .WithSummary("Gets the memory use of the service.")
    .WithDescription("Gives the private memory, the working set, the managed heap size, the garbage collector mode, "
      + "the number of log items in memory, and the number of active and paused capture loops. "
      + "The call does not start a garbage collection and does not load the logs.");

    return app;
  }

  internal static MemoryMetricsResponse ReadMemoryMetrics(IServiceProvider services) {
    long privateBytes;
    long workingSet;
    using (var process = System.Diagnostics.Process.GetCurrentProcess()) {
      privateBytes = process.PrivateMemorySize64;
      workingSet = process.WorkingSet64;
    }

    var executionStats = services.GetService<GameBot.Domain.Logging.IExecutionLogRepository>() as GameBot.Domain.Logging.IExecutionLogStoreStats;
    var standardStats = services.GetService<GameBot.Domain.Logging.IStandardLogRepository>() as GameBot.Domain.Logging.IStandardLogStoreStats;
    var (active, paused) = CaptureLoopCounts(services);

    return new MemoryMetricsResponse(
      privateBytes,
      workingSet,
      GC.GetGCMemoryInfo().HeapSizeBytes,
      System.Runtime.GCSettings.IsServerGC ? "server" : "workstation",
      executionStats?.SummaryCount ?? 0,
      standardStats?.EntryCount ?? 0,
      active,
      paused,
      DateTimeOffset.UtcNow);
  }

  private static (int Active, int Paused) CaptureLoopCounts(IServiceProvider services) {
    if (!OperatingSystem.IsWindows()) return (0, 0);
    var capture = services.GetService<GameBot.Emulator.Session.BackgroundScreenCaptureService>();
    return capture?.CaptureLoopCounts ?? (0, 0);
  }
}

/// <summary>The response of <c>GET /api/metrics/memory</c> (feature 229).</summary>
/// <param name="PrivateMemoryBytes">The private memory of the service process.</param>
/// <param name="WorkingSetBytes">The working set of the service process.</param>
/// <param name="ManagedHeapBytes">The managed heap size after the last garbage collection.</param>
/// <param name="GcMode"><c>workstation</c> or <c>server</c>.</param>
/// <param name="ExecutionLogSummaryCount">The number of execution log summaries in memory.</param>
/// <param name="StandardLogEntryCount">The number of standard log entries in memory.</param>
/// <param name="ActiveCaptureLoops">The number of capture loops that capture now.</param>
/// <param name="PausedCaptureLoops">The number of capture loops that are paused because of idle time.</param>
/// <param name="CapturedAtUtc">The time of the measurement.</param>
internal sealed record MemoryMetricsResponse(
  long PrivateMemoryBytes,
  long WorkingSetBytes,
  long ManagedHeapBytes,
  string GcMode,
  int ExecutionLogSummaryCount,
  int StandardLogEntryCount,
  int ActiveCaptureLoops,
  int PausedCaptureLoops,
  DateTimeOffset CapturedAtUtc);

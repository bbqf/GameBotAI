using GameBot.Domain.Logging;
using GameBot.Service.Models;
using GameBot.Service.Services.ExecutionLog;
using Microsoft.AspNetCore.Mvc;

namespace GameBot.Service.Endpoints;

internal static class ExecutionLogsEndpoints {
  public static IEndpointRouteBuilder MapExecutionLogEndpoints(this IEndpointRouteBuilder app) {
    var group = app.MapGroup(ApiRoutes.ExecutionLogs).WithTags("ExecutionLogs");
    group.WithMetadata(new ProducesResponseTypeAttribute(StatusCodes.Status401Unauthorized));

    group.MapGet("", async (
      string? sortBy,
      string? sortDirection,
      string? filterTimestamp,
      string? filterObjectName,
      string? filterStatus,
      string? pageToken,
      DateTimeOffset? fromUtc,
      DateTimeOffset? toUtc,
      string? finalStatus,
      string? objectType,
      string? objectId,
      string? origin,
      int? pageSize,
      string? cursor,
      IExecutionLogService svc,
      CancellationToken ct) => {
        var normalizedSortBy = string.IsNullOrWhiteSpace(sortBy) ? "timestamp" : sortBy!;
        var normalizedSortDirection = string.IsNullOrWhiteSpace(sortDirection) ? "desc" : sortDirection!;

        var page = await svc.QueryAsync(new ExecutionLogQuery {
          SortBy = normalizedSortBy,
          SortDirection = normalizedSortDirection,
          FilterTimestamp = filterTimestamp,
          FilterObjectName = filterObjectName,
          FilterStatus = filterStatus,
          PageToken = pageToken,
          FromUtc = fromUtc,
          ToUtc = toUtc,
          FinalStatus = finalStatus,
          ObjectType = objectType,
          ObjectId = objectId,
          Origin = origin,
          PageSize = pageSize ?? 50,
          Cursor = cursor,
          RootsOnly = true
        }, ct).ConfigureAwait(false);

        return Results.Ok(new ExecutionLogListResponseDto {
          Items = page.Items.Select(ToDto).ToArray(),
          NextPageToken = page.NextCursor,
          NextCursor = page.NextCursor
        });
      }).WithName("ListExecutionLogs");

    group.MapGet("/standard", async (
      string? kind,
      string? filterObjectName,
      string? filterStatus,
      string? filterTimestamp,
      string? origin,
      int? pageSize,
      string? cursor,
      IExecutionLogService svc,
      CancellationToken ct) => {
        // Feature 230: the page shows the sequence runs or the game installs. The queue entries stay hidden.
        var listKind = string.IsNullOrWhiteSpace(kind) ? StandardLogKinds.Sequence : kind.Trim();
        if (!string.Equals(listKind, StandardLogKinds.Sequence, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(listKind, StandardLogKinds.Install, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(listKind, StandardLogKinds.Emulator, StringComparison.OrdinalIgnoreCase)) {
          return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "validation_error",
            detail: "The kind must be 'sequence', 'install', or 'emulator'.");
        }
        var page = await svc.QueryStandardAsync(new StandardLogQuery {
          Kind = listKind,
          FilterObjectName = filterObjectName,
          FilterStatus = filterStatus,
          FilterTimestamp = filterTimestamp,
          Origin = origin,
          PageSize = pageSize ?? 50,
          Cursor = cursor
        }, ct).ConfigureAwait(false);

        return Results.Ok(new StandardLogListResponseDto {
          Items = page.Items.Select(ToStandardDto).ToArray(),
          NextCursor = page.NextCursor
        });
      })
      .WithName("ListStandardLogs")
      .WithSummary("Lists the standard log. With kind 'sequence' (the default), each item is one sequence run, with its queue, start time, end time, result, and last error message. With kind 'install', each item is one game install on one emulator. The newest item is first.");

    group.MapGet("/settings", async (IExecutionLogService svc, CancellationToken ct) => {
      var settings = await svc.GetSettingsAsync(ct).ConfigureAwait(false);
      return Results.Ok(ToSettingsDto(settings));
    })
      .WithName("GetExecutionLogSettings")
      .WithSummary("Gives the execution log settings.");

    group.MapPut("/settings", async (HttpRequest request, IExecutionLogService svc, CancellationToken ct) => {
      // The body is read here, so a value of the wrong type gives the status 400 and not 500.
      ExecutionLogSettingsPatchDto? patch = null;
      try {
        patch = await request.ReadFromJsonAsync<ExecutionLogSettingsPatchDto>(ct).ConfigureAwait(false);
      }
      catch (System.Text.Json.JsonException) {
        // The check below gives the status 400.
      }

      if (patch?.VerboseEnabled is not { } verboseEnabled) {
        return Results.BadRequest(new {
          error = new { code = "invalid_request", message = "The field verboseEnabled must be true or false.", hint = (string?)null }
        });
      }

      var updated = await svc.UpdateSettingsAsync(verboseEnabled, ct).ConfigureAwait(false);
      return Results.Ok(ToSettingsDto(updated));
    })
      .Accepts<ExecutionLogSettingsPatchDto>("application/json")
      .WithName("UpdateExecutionLogSettings")
      .WithSummary("Sets the execution log settings. When verboseEnabled is false, GameBot writes no verbose log entries for runs that start after the change. The standard log is always on.");

    group.MapGet("/{id}", async (string id, IExecutionLogService svc, CancellationToken ct) => {
      var item = await svc.GetAsync(id, ct).ConfigureAwait(false);
      if (item is null) {
        return Results.NotFound(new {
          error = new { code = "not_found", message = "Execution log entry not found", hint = (string?)null }
        });
      }

      return Results.Ok(ToDetailResponse(item));
    }).WithName("GetExecutionLog");

    group.MapGet("/{id}/subtree", async (string id, IExecutionLogService svc, CancellationToken ct) => {
      var subtree = await svc.GetSubtreeAsync(id, ct).ConfigureAwait(false);
      if (subtree is null) {
        return Results.NotFound(new {
          error = new { code = "not_found", message = "Execution log entry not found", hint = (string?)null }
        });
      }

      return Results.Ok(new ExecutionSubtreeResponseDto {
        ExecutionId = subtree.ExecutionId,
        FinalStatus = subtree.FinalStatus,
        Root = ToTreeNodeDto(subtree.Root)
      });
    }).WithName("GetExecutionSubtree");

    group.MapGet("/retention", async (IExecutionLogService svc, CancellationToken ct) => {
      var policy = await svc.GetRetentionAsync(ct).ConfigureAwait(false);
      return Results.Ok(new ExecutionLogRetentionPolicyDto {
        Enabled = policy.Enabled,
        RetentionDays = policy.RetentionDays,
        CleanupIntervalMinutes = policy.CleanupIntervalMinutes,
        UpdatedAtUtc = policy.UpdatedAtUtc
      });
    }).WithName("GetExecutionLogRetentionPolicy");

    group.MapPut("/retention", async (ExecutionLogRetentionPolicyPatchDto patch, IExecutionLogService svc, CancellationToken ct) => {
      var updated = await svc.UpdateRetentionAsync(patch.Enabled, patch.RetentionDays, patch.CleanupIntervalMinutes, ct).ConfigureAwait(false);
      return Results.Ok(new ExecutionLogRetentionPolicyDto {
        Enabled = updated.Enabled,
        RetentionDays = updated.RetentionDays,
        CleanupIntervalMinutes = updated.CleanupIntervalMinutes,
        UpdatedAtUtc = updated.UpdatedAtUtc
      });
    }).WithName("UpdateExecutionLogRetentionPolicy");

    return app;
  }

  private static StandardLogEntryDto ToStandardDto(StandardLogEntry entry)
    => new() {
      Id = entry.Id,
      Kind = entry.Kind,
      QueueId = entry.QueueId,
      QueueName = entry.QueueName,
      SequenceId = entry.SequenceId,
      SequenceName = entry.SequenceName,
      StartedAtUtc = entry.StartedAtUtc,
      EndedAtUtc = entry.EndedAtUtc,
      Result = entry.Result,
      GoalReached = entry.GoalReached,
      Message = entry.Message,
      Origin = entry.Origin,
      HasVerboseEntry = entry.HasVerboseEntry,
      VerboseRootId = entry.VerboseRootId
    };

  private static ExecutionLogSettingsDto ToSettingsDto(ExecutionLogSettings settings)
    => new() { VerboseEnabled = settings.VerboseEnabled, UpdatedAtUtc = settings.UpdatedAtUtc };

  private static ExecutionLogEntryDto ToDto(ExecutionLogEntry entry)
    => new() {
      Id = entry.Id,
      TimestampUtc = entry.TimestampUtc,
      ExecutionType = entry.ExecutionType,
      FinalStatus = entry.FinalStatus,
      ObjectRef = new ExecutionObjectReferenceDto {
        ObjectType = entry.ObjectRef.ObjectType,
        ObjectId = entry.ObjectRef.ObjectId,
        DisplayNameSnapshot = entry.ObjectRef.DisplayNameSnapshot,
        VersionSnapshot = entry.ObjectRef.VersionSnapshot
      },
      Navigation = new ExecutionNavigationContextDto {
        DirectPath = entry.Navigation.DirectPath,
        ParentPath = entry.Navigation.ParentPath,
        PathKind = entry.Navigation.PathKind
      },
      Hierarchy = new ExecutionHierarchyContextDto {
        RootExecutionId = entry.Hierarchy.RootExecutionId,
        ParentExecutionId = entry.Hierarchy.ParentExecutionId,
        Depth = entry.Hierarchy.Depth,
        SequenceIndex = entry.Hierarchy.SequenceIndex
      },
      Summary = entry.Summary,
      Details = entry.Details.Select(d => new ExecutionDetailItemDto {
        Kind = d.Kind,
        Message = d.Message,
        Attributes = d.Attributes,
        Sensitivity = d.Sensitivity
      }).ToArray(),
      StepOutcomes = entry.StepOutcomes.Select(s => new ExecutionStepOutcomeDto {
        StepOrder = s.StepOrder,
        StepType = s.StepType,
        Outcome = s.Outcome,
        ReasonCode = s.ReasonCode,
        ReasonText = s.ReasonText,
        AppliedDelayMs = s.AppliedDelayMs
      }).ToArray(),
      ChildCount = string.Equals(entry.ExecutionType, "sequence", StringComparison.OrdinalIgnoreCase)
        ? entry.StepOutcomes.Count
        : 0,
      RotatedToExecutionId = entry.RotatedToExecutionId,
      RotatedFromExecutionId = entry.RotatedFromExecutionId,
      CancellationReason = entry.CancellationReason,
      TimeLimitMs = entry.TimeLimitMs,
      Origin = entry.Origin
    };

  private static ExecutionTreeNodeDto ToTreeNodeDto(ExecutionTreeNodeProjection node)
    => new() {
      NodeKind = node.NodeKind,
      ExecutionId = node.ExecutionId,
      Order = node.Order,
      Label = node.Label,
      Status = node.Status,
      Message = node.Message,
      TimestampUtc = node.TimestampUtc,
      AppliedDelayMs = node.AppliedDelayMs,
      CommandName = node.CommandName,
      DetailAttributes = node.DetailAttributes is null
        ? null
        : new ExecutionLogWaitForImageDetailAttributesDto {
          TimeoutMs = node.DetailAttributes.TimeoutMs,
          EffectiveTimeoutMs = node.DetailAttributes.EffectiveTimeoutMs,
          ReferenceImageId = node.DetailAttributes.ReferenceImageId,
          Confidence = node.DetailAttributes.Confidence,
          ExitCondition = node.DetailAttributes.ExitCondition,
          ImageLoadStatus = node.DetailAttributes.ImageLoadStatus,
          MatchedImageId = node.DetailAttributes.MatchedImageId,
          CaptureId = node.DetailAttributes.CaptureId,
          FrameAgeMs = node.DetailAttributes.FrameAgeMs,
          BestScore = node.DetailAttributes.BestScore,
          PassCount = node.DetailAttributes.PassCount,
          StalePassCount = node.DetailAttributes.StalePassCount,
          StaleReason = node.DetailAttributes.StaleReason,
          CaptureEvent = node.DetailAttributes.CaptureEvent,
          TransparentCaptureCount = node.DetailAttributes.TransparentCaptureCount,
          TransparentWaitMs = node.DetailAttributes.TransparentWaitMs
        },
      ConditionTrace = node.ConditionTrace is null
        ? null
        : new ConditionEvaluationTraceDto {
          FinalResult = node.ConditionTrace.FinalResult,
          SelectedBranch = node.ConditionTrace.SelectedBranch,
          FailureReason = node.ConditionTrace.FailureReason,
          OperandResults = node.ConditionTrace.OperandResults,
          OperatorSteps = node.ConditionTrace.OperatorSteps
        },
      DeepLink = node.DeepLink is null
        ? null
        : new AuthoringDeepLinkDto {
          SequenceId = node.DeepLink.SequenceId,
          StepId = node.DeepLink.StepId,
          SequenceLabel = node.DeepLink.SequenceLabel,
          StepLabel = node.DeepLink.StepLabel,
          ResolutionStatus = node.DeepLink.ResolutionStatus,
          DirectPath = node.DeepLink.DirectPath,
          FallbackRoute = node.DeepLink.FallbackRoute
        },
      CancellationReason = node.CancellationReason,
      TimeLimitMs = node.TimeLimitMs,
      Parameters = node.Parameters is null
        ? null
        : node.Parameters.Select(p => new ExecutionTreeParameterDto { Name = p.Name, Value = p.Value, Label = p.Label }).ToArray(),
      Children = node.Children.Select(ToTreeNodeDto).ToArray()
    };

  private static object ToDetailResponse(ExecutionLogEntry entry) {
    var legacy = ToDto(entry);
    var projection = ExecutionLogService.BuildDetailProjection(entry);

    var detail = new ExecutionLogDetailDto {
      ExecutionId = entry.Id,
      Summary = projection.Summary,
      RelatedObjects = projection.RelatedObjects.Select(related => new RelatedObjectLinkDto {
        Label = related.Label,
        TargetType = related.TargetType,
        TargetId = related.TargetId,
        IsAvailable = related.IsAvailable,
        UnavailableReason = related.UnavailableReason
      }).ToArray(),
      Snapshot = new SnapshotReferenceDto {
        IsAvailable = projection.HasSnapshot,
        ImageUrl = null,
        Caption = projection.SnapshotCaption
      },
      StepOutcomes = projection.StepOutcomes.Select(step => new StepOutcomeDetailDto {
        SequenceId = step.SequenceId,
        SequenceLabel = step.SequenceLabel,
        StepId = step.StepId,
        StepLabel = step.StepLabel,
        StepName = step.StepName,
        CommandName = step.CommandName,
        StepType = step.StepType,
        Status = step.Status,
        Message = step.Message,
        AppliedDelayMs = step.AppliedDelayMs,
        DetailAttributes = step.DetailAttributes is null
          ? null
          : new ExecutionLogWaitForImageDetailAttributesDto {
            TimeoutMs = step.DetailAttributes.TimeoutMs,
            EffectiveTimeoutMs = step.DetailAttributes.EffectiveTimeoutMs,
            ReferenceImageId = step.DetailAttributes.ReferenceImageId,
            Confidence = step.DetailAttributes.Confidence,
            ExitCondition = step.DetailAttributes.ExitCondition,
            ImageLoadStatus = step.DetailAttributes.ImageLoadStatus,
            MatchedImageId = step.DetailAttributes.MatchedImageId,
            CaptureId = step.DetailAttributes.CaptureId,
            FrameAgeMs = step.DetailAttributes.FrameAgeMs,
            BestScore = step.DetailAttributes.BestScore,
            PassCount = step.DetailAttributes.PassCount,
            StalePassCount = step.DetailAttributes.StalePassCount,
            StaleReason = step.DetailAttributes.StaleReason,
            CaptureEvent = step.DetailAttributes.CaptureEvent,
            TransparentCaptureCount = step.DetailAttributes.TransparentCaptureCount,
            TransparentWaitMs = step.DetailAttributes.TransparentWaitMs
          },
        DeepLink = new AuthoringDeepLinkDto {
          SequenceId = step.DeepLink.SequenceId,
          StepId = step.DeepLink.StepId,
          SequenceLabel = step.DeepLink.SequenceLabel,
          StepLabel = step.DeepLink.StepLabel,
          ResolutionStatus = step.DeepLink.ResolutionStatus,
          DirectPath = step.DeepLink.DirectPath,
          FallbackRoute = step.DeepLink.FallbackRoute
        },
        ConditionTrace = step.ConditionTrace is null
          ? null
          : new ConditionEvaluationTraceDto {
            FinalResult = step.ConditionTrace.FinalResult,
            SelectedBranch = step.ConditionTrace.SelectedBranch,
            FailureReason = step.ConditionTrace.FailureReason,
            OperandResults = step.ConditionTrace.OperandResults,
            OperatorSteps = step.ConditionTrace.OperatorSteps
          },
        StartedAtUtc = null,
        EndedAtUtc = null
      }).ToArray()
    };

    return new {
      legacy.Id,
      legacy.TimestampUtc,
      legacy.ExecutionType,
      legacy.FinalStatus,
      legacy.ObjectRef,
      legacy.Navigation,
      legacy.Hierarchy,
      legacy.Summary,
      legacy.CancellationReason,
      legacy.TimeLimitMs,
      legacy.Origin,
      legacy.Details,
      LegacyStepOutcomes = legacy.StepOutcomes,
      detail.ExecutionId,
      detail.RelatedObjects,
      detail.Snapshot,
      detail.StepOutcomes
    };
  }
}

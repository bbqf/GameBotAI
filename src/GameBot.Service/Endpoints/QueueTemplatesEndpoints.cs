using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GameBot.Domain.Commands;
using GameBot.Domain.Images;
using GameBot.Domain.Parameters;
using GameBot.Domain.Queues;
using GameBot.Domain.QueueSettings;
using GameBot.Domain.QueueTemplates;
using GameBot.Domain.Services;
using GameBot.Service.Contracts.QueueTemplates;
using GameBot.Service.Services.QueueExecution;

namespace GameBot.Service.Endpoints;

internal static class QueueTemplatesEndpoints {
  public static IEndpointRouteBuilder MapQueueTemplateEndpoints(this IEndpointRouteBuilder app) {
    var group = app.MapGroup(ApiRoutes.QueueTemplates).WithTags("QueueTemplates");

    group.MapGet("", async (IQueueTemplateRepository repo) => {
      var list = await repo.ListAsync().ConfigureAwait(false);
      var resp = list.Select(BuildSummary).ToList();
      return Results.Ok(resp);
    }).WithName("ListQueueTemplates");

    group.MapGet("{id}", async (string id, IQueueTemplateRepository repo, ISequenceRepository sequences) => {
      var template = await repo.GetAsync(id).ConfigureAwait(false);
      if (template is null) return NotFound();
      return Results.Ok(await BuildDetailAsync(template, sequences).ConfigureAwait(false));
    }).WithName("GetQueueTemplate");

    group.MapPost("", async (
        SaveQueueTemplateRequest? req,
        IQueueTemplateRepository repo,
        ISequenceRepository sequences,
        ICommandRepository commands,
        IImageRepository images,
        QueueAutoApplyService autoApply,
        CancellationToken ct) => {
      var name = req?.Name?.Trim();
      var nameError = ValidateName(name);
      if (nameError is not null) return Error(400, "invalid_request", nameError);

      // Validate each entry in the request
      var entries = req!.Entries ?? Array.Empty<TemplateEntrySaveRequest>();
      for (var i = 0; i < entries.Length; i++) {
        var entry = entries[i];
        if (string.IsNullOrWhiteSpace(entry.SequenceId))
          return Error(400, "invalid_request", $"entries[{i}].sequenceId is required and must be non-blank");

        if (!TryParseScheduleType(entry.ScheduleType, out var scheduleType))
          return Error(400, "invalid_request",
            $"entries[{i}].scheduleType '{entry.ScheduleType}' is not valid; accepted values: OncePerRun, EveryStep, Timer, AtQueueStart, BeforeEachRun");

        if (scheduleType == ScheduleType.Timer) {
          var hasTimeOfDay = !string.IsNullOrWhiteSpace(entry.TimerTimeOfDay);
          var hasRelative = !string.IsNullOrWhiteSpace(entry.TimerRelativeOffset);
          var timerError = QueueTemplateRules.ValidateTimerFields(scheduleType, hasTimeOfDay, hasRelative);
          if (timerError is not null)
            return Error(400, "invalid_request", $"entries[{i}] {timerError}");
          if (hasTimeOfDay && !TimerTimeOfDayFormat.TryParse(entry.TimerTimeOfDay, out _))
            return Error(400, "invalid_request",
              $"entries[{i}].timerTimeOfDay '{entry.TimerTimeOfDay}' is not a valid time of day; accepted format: "
              + $"{TimerTimeOfDayFormat.AcceptedFormatText}, for example '15:30' or '15:30:00'");
          if (hasRelative && !RelativeOffsetParser.TryParse(entry.TimerRelativeOffset, out _, out var offsetError))
            return Error(400, "invalid_request",
              $"entries[{i}].timerRelativeOffset {offsetError}");
        }
      }

      var idError = ValidateEntryIds(entries);
      if (idError is not null) return Error(400, "invalid_request", idError);

      var existing = await repo.FindByNameAsync(name!).ConfigureAwait(false);
      if (existing is not null && !req!.Overwrite) {
        return Error(409, "template_exists",
          $"A template named '{existing.Name}' already exists.",
          "Resend with overwrite=true to replace.");
      }

      // Read before the entries are replaced: the rule below looks at the stored template, not the new one.
      var storedNeedsUpgrade = existing is not null && existing.NeedsUpgrade;
      var target = existing ?? new QueueTemplate();
      target.Name = name!;
      target.Entries.Clear();
      foreach (var entry in entries) {
        // Schedule type already validated above; parse is guaranteed to succeed here.
        var scheduleType = string.IsNullOrWhiteSpace(entry.ScheduleType)
          ? ScheduleType.OncePerRun
          : Enum.Parse<ScheduleType>(entry.ScheduleType, ignoreCase: true);
        // The value already passed validation above, so the parse succeeds here.
        TimeOnly? timerTime = scheduleType == ScheduleType.Timer
            && !string.IsNullOrWhiteSpace(entry.TimerTimeOfDay)
            && TimerTimeOfDayFormat.TryParse(entry.TimerTimeOfDay, out var parsedTime)
          ? parsedTime
          : null;
        TimeSpan? timerOffset = scheduleType == ScheduleType.Timer
            && !string.IsNullOrWhiteSpace(entry.TimerRelativeOffset)
            && RelativeOffsetParser.TryParse(entry.TimerRelativeOffset, out var parsedOffset, out _)
          ? parsedOffset
          : null;

        var domainEntry = new QueueTemplateEntry {
          EntryId = entry.EntryId?.Trim() ?? string.Empty,
          SequenceId = entry.SequenceId!,
          ScheduleType = scheduleType,
          TimerTimeOfDay = timerTime,
          TimerRelativeOffset = timerOffset,
          // Null (omitted by older clients) means enabled; only an explicit false disables.
          Enabled = entry.Enabled ?? true
        };
        foreach (var binding in ParameterDtoMapper.ToDomainBindings(entry.ParameterValues)) {
          domainEntry.ParameterValues.Add(binding);
        }

        target.Entries.Add(domainEntry);
      }

      // Feature 171 (research R-003): a new template, or an overwrite of a template that has IDs, gives an
      // ID to each entry that has none. An overwrite of a template that needs an upgrade creates no ID: the
      // operator upgrades it with an explicit action, never in silence.
      if (!storedNeedsUpgrade) {
        QueueTemplateUpgrade.Apply(target);
      }

      // Feature 078: only a malformed or reserved value name blocks the save (FR-012b's unused-value
      // feedback and FR-021's unsatisfied-required feedback are warnings, surfaced in the response).
      var nameErrors = target.Entries
        .SelectMany((e, index) => QueueTemplateRules.ValidateParameterNames(e.ParameterValues)
          .Select(x => new ParameterValidationIssue(
            ParameterValidationCodes.InvalidValueName,
            $"Entry {index}: {x.Error}.",
            null,
            x.Name,
            index)))
        .ToList();
      if (nameErrors.Count > 0) {
        return Results.BadRequest(ParameterDtoMapper.ToErrorBody(nameErrors));
      }

      // Feature 114 (FR-010): a known value that goes to an image field must name an image.
      var imageErrors = await FindUnknownImageReferencesAsync(target, sequences, commands, images, ct).ConfigureAwait(false);
      if (imageErrors.Count > 0) {
        return Results.BadRequest(ParameterDtoMapper.ToErrorBody(imageErrors));
      }

      // Feature 168 (FR-012): a value that does not match its declaration is a warning. The save works.
      var (valueWarnings, listErrors) = await FindInvalidValueWarningsAsync(target, sequences, commands, images, ct).ConfigureAwait(false);

      // Feature 179: an empty required list or a list outside its limits blocks the save.
      if (listErrors.Count > 0) {
        return Results.BadRequest(ParameterDtoMapper.ToErrorBody(listErrors));
      }

      if (existing is null) {
        var created = await repo.CreateAsync(target).ConfigureAwait(false);
        await autoApply.RequestForTemplateAsync(created.Id, ct).ConfigureAwait(false);
        var detail = await BuildDetailAsync(created, sequences).ConfigureAwait(false);
        detail.Warnings = ParameterDtoMapper.ToResponseWarnings(valueWarnings);
        return Results.Created($"{ApiRoutes.QueueTemplates}/{created.Id}", detail);
      }

      var saved = await repo.UpdateAsync(target).ConfigureAwait(false);
      // Feature 217: a running queue that links to this template gets the change at its next safe point.
      await autoApply.RequestForTemplateAsync(saved.Id, ct).ConfigureAwait(false);
      var savedDetail = await BuildDetailAsync(saved, sequences).ConfigureAwait(false);
      savedDetail.Warnings = ParameterDtoMapper.ToResponseWarnings(valueWarnings);
      return Results.Ok(savedDetail);
    }).WithName("SaveQueueTemplate");

    group.MapDelete("{id}", async (string id, IQueueTemplateRepository repo) => {
      return await repo.DeleteAsync(id).ConfigureAwait(false)
        ? Results.NoContent()
        : NotFound();
    }).WithName("DeleteQueueTemplate");

    // Feature 171: the manual upgrade. It gives an entry ID to each entry that has none and changes nothing else.
    // For a running queue that uses the template, it first matches the running entries (dryRun), and the real call
    // needs confirm=true. A repeat call changes nothing.
    group.MapPost("{id}/upgrade", async (
        string id,
        bool? dryRun,
        bool? confirm,
        IQueueTemplateRepository repo,
        ISequenceRepository sequences,
        IQueueRepository queues,
        IQueueRunRegistry runs,
        IQueueRuntimeStore runtime,
        QueueAutoApplyService autoApply,
        CancellationToken ct) => {
      var template = await repo.GetAsync(id).ConfigureAwait(false);
      if (template is null) return NotFound();

      var running = QueueTemplateUpgradeRunner.Plan(template, await queues.ListAsync().ConfigureAwait(false), runs, runtime);
      var unmatched = running.SelectMany(r => r.Unmatched).ToList();
      var toChange = template.Entries.Count(e => string.IsNullOrEmpty(e.EntryId));

      if (dryRun == true) {
        var names = (await sequences.ListAsync().ConfigureAwait(false)).ToDictionary(s => s.Id, s => s.Name, StringComparer.Ordinal);
        var preview = new QueueTemplateUpgradePreviewResponse { EntriesToChange = toChange };
        foreach (var match in running.SelectMany(r => r.Matches)) {
          preview.RunningMatch.Add(new QueueTemplateUpgradeMatchResponse {
            QueueId = match.QueueId,
            Position = match.Position,
            SequenceName = names.TryGetValue(match.SequenceId, out var name) ? name : match.SequenceId
          });
        }
        foreach (var item in unmatched) preview.Unmatched.Add(ToUnmatchedResponse(item));
        return Results.Ok(preview);
      }

      if (unmatched.Count > 0) {
        return Results.Json(new {
          error = new {
            code = "unmatched_entries",
            message = "The upgrade cannot match some entries of a running queue to the template.",
            hint = "Stop the queue or reload the template, then upgrade again."
          },
          unmatched = unmatched.Select(ToUnmatchedResponse).ToList()
        }, statusCode: 409);
      }

      var needsRunWork = running.Count > 0 && running.Any(r => r.Schedule is not null && r.Schedule.Plan.HasIndexKeys);
      if (running.Count > 0 && confirm != true && (toChange > 0 || needsRunWork)) {
        return Error(409, "confirm_required",
          "A running queue uses this template. The upgrade gives IDs to its running entries too.",
          "Send the call with dryRun=true, read the match, then send it again with confirm=true.");
      }

      var changed = QueueTemplateUpgrade.Apply(template);
      if (changed > 0) {
        template = await repo.UpdateAsync(template).ConfigureAwait(false);
      }
      foreach (var item in running) {
        QueueTemplateUpgradeRunner.Apply(item, template, runtime);
      }
      // Feature 217: the upgrade can leave differences for a running queue. They apply at the next safe point.
      await autoApply.RequestForTemplateAsync(template.Id, ct).ConfigureAwait(false);
      return Results.Ok(new QueueTemplateUpgradeResultResponse { EntriesChanged = changed });
    }).WithName("UpgradeQueueTemplate");

    return app;
  }

  private static QueueTemplateUpgradeUnmatchedResponse ToUnmatchedResponse(UpgradeUnmatched item) => new() {
    QueueId = item.QueueId,
    Position = item.Position,
    RunningSequence = item.RunningSequenceId,
    TemplateSequence = item.TemplateSequenceId,
    Reason = item.Reason
  };

  /// <summary>
  /// Finds each known value of the template that goes to an image field and names no image
  /// (feature 114, FR-010). The check looks at each entry, also a disabled entry, because an operator
  /// can enable it later. An entry whose sequence does not exist is not checked. Each distinct image
  /// id is checked one time.
  /// </summary>
  internal static async Task<List<ParameterValidationIssue>> FindUnknownImageReferencesAsync(
      QueueTemplate template,
      ISequenceRepository sequences,
      ICommandRepository commands,
      IImageRepository images,
      CancellationToken ct) {
    var issues = new List<ParameterValidationIssue>();
    var exists = new Dictionary<string, bool>(StringComparer.Ordinal);

    for (var index = 0; index < template.Entries.Count; index++) {
      var entry = template.Entries[index];
      var sequence = await sequences.GetAsync(entry.SequenceId).ConfigureAwait(false);
      if (sequence is null) continue;

      var reachable = await QueuesEndpoints.CollectReachableCommandsAsync(sequence, commands).ConfigureAwait(false);
      foreach (var candidate in ParameterValidationService.FindImageValueCandidates(entry, index, sequence, reachable)) {
        if (!exists.TryGetValue(candidate.ImageId, out var found)) {
          found = await images.ExistsAsync(candidate.ImageId, ct).ConfigureAwait(false);
          exists[candidate.ImageId] = found;
        }

        if (found) continue;
        issues.Add(new ParameterValidationIssue(
            ParameterValidationCodes.UnknownImageReference,
            $"Entry {candidate.EntryIndex}: parameter '{candidate.ParameterName}' gives the image id '{candidate.ImageId}' to field '{candidate.FieldPath}', but no image has that id.",
            candidate.FieldPath,
            candidate.ParameterName,
            candidate.EntryIndex));
      }
    }

    return issues;
  }

  /// <summary>
  /// Finds each saved value of the template that does not match its declaration (feature 168). The
  /// check looks at each entry. An entry whose sequence does not exist is not checked.
  /// </summary>
  private static async Task<(List<ParameterValidationIssue> Warnings, List<ParameterValidationIssue> ListErrors)> FindInvalidValueWarningsAsync(
      QueueTemplate template,
      ISequenceRepository sequences,
      ICommandRepository commands,
      IImageRepository images,
      CancellationToken ct) {
    var warnings = new List<ParameterValidationIssue>();
    var listErrors = new List<ParameterValidationIssue>();
    for (var index = 0; index < template.Entries.Count; index++) {
      var entry = template.Entries[index];
      if (entry.ParameterValues.Count == 0) continue;
      var sequence = await sequences.GetAsync(entry.SequenceId).ConfigureAwait(false);
      if (sequence is null) continue;

      var reachable = await QueuesEndpoints.CollectReachableCommandsAsync(sequence, commands).ConfigureAwait(false);
      var declarations = reachable.SelectMany(c => c.Parameters).ToList();
      var imageExists = await ParameterImageLookup.BuildAsync(
          images, sequence.Parameters.Concat(declarations), entry.ParameterValues, ct).ConfigureAwait(false);

      var result = ParameterValidationService.ValidateTemplateEntry(entry, index, sequence, declarations, null, imageExists);
      warnings.AddRange(result.Warnings.Where(w => w.Code == ParameterValidationCodes.InvalidValue));
      listErrors.AddRange(result.Errors.Where(e => e.Code == ParameterValidationCodes.EmptyList
          || e.Code == ParameterValidationCodes.ListOutOfLimits));
    }

    return (warnings, listErrors);
  }

  private static string? ValidateName(string? trimmedName) => QueueTemplateRules.ValidateName(trimmedName);

  private const int MaxEntryIdLength = 64;

  /// <summary>
  /// Checks the supplied entry IDs of a save (feature 171): the format, and no ID twice in one template
  /// (compared without case). Returns the error text, or null when all are valid.
  /// </summary>
  private static string? ValidateEntryIds(TemplateEntrySaveRequest[] entries) {
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    for (var i = 0; i < entries.Length; i++) {
      var raw = entries[i].EntryId;
      if (raw is null) continue;
      var id = raw.Trim();
      if (id.Length == 0) continue;
      if (id.Length > MaxEntryIdLength || !EntryIdPattern.IsMatch(id)) {
        return $"entries[{i}].entryId must have 1 to {MaxEntryIdLength} letters, digits, '-' or '_'.";
      }
      if (!seen.Add(id)) {
        return $"entries[{i}].entryId '{id}' is used more than once in this template. Send each entryId one time.";
      }
    }
    return null;
  }

  private static readonly System.Text.RegularExpressions.Regex EntryIdPattern =
    new("^[A-Za-z0-9_-]+$", System.Text.RegularExpressions.RegexOptions.Compiled);

  private static bool TryParseScheduleType(string? raw, out ScheduleType result) {
    if (string.IsNullOrWhiteSpace(raw)) {
      result = ScheduleType.OncePerRun;
      return true;
    }
    return Enum.TryParse(raw, ignoreCase: true, out result)
           && Enum.IsDefined(result);
  }

  private static QueueTemplateSummaryResponse BuildSummary(QueueTemplate template) => new() {
    Id = template.Id,
    Name = template.Name,
    EntryCount = template.Entries.Count,
    NeedsUpgrade = template.NeedsUpgrade,
    CreatedAt = template.CreatedAt,
    UpdatedAt = template.UpdatedAt
  };

  private static async Task<QueueTemplateDetailResponse> BuildDetailAsync(QueueTemplate template, ISequenceRepository sequences) {
    var allSequences = await sequences.ListAsync().ConfigureAwait(false);
    var namesById = allSequences.ToDictionary(s => s.Id, s => s.Name, StringComparer.Ordinal);
    var detail = new QueueTemplateDetailResponse {
      Id = template.Id,
      Name = template.Name,
      EntryCount = template.Entries.Count,
      NeedsUpgrade = template.NeedsUpgrade,
      CreatedAt = template.CreatedAt,
      UpdatedAt = template.UpdatedAt
    };
    var sequencesById = allSequences.ToDictionary(s => s.Id, s => s, StringComparer.Ordinal);
    foreach (var entry in template.Entries) {
      var found = namesById.TryGetValue(entry.SequenceId, out var name);
      detail.Entries.Add(new QueueTemplateEntryResponse {
        EntryId = string.IsNullOrEmpty(entry.EntryId) ? null : entry.EntryId,
        SequenceId = entry.SequenceId,
        SequenceName = found ? name : null,
        Stale = !found,
        ScheduleType = entry.ScheduleType.ToString(),
        TimerTimeOfDay = entry.TimerTimeOfDay is { } timeOfDay ? TimerTimeOfDayFormat.Format(timeOfDay) : null,
        TimerRelativeOffset = entry.TimerRelativeOffset is { } offset ? RelativeOffsetParser.Format(offset) : null,
        Enabled = entry.Enabled,
        // Feature 078
        ParameterValues = ParameterDtoMapper.ToResponseBindings(entry.ParameterValues),
        HasParameterOverrides = entry.ParameterValues.Count > 0,
        EffectiveParameters = BuildEffectiveParameters(entry, sequencesById.GetValueOrDefault(entry.SequenceId))
      });
    }
    return detail;
  }

  /// <summary>
  /// Per-parameter effective value and originating scope for one entry (feature 078, FR-028), so the
  /// operator can see what a parameter will resolve to — and which scope wins — without running
  /// anything. Queue built-ins appear with a null value because no run is in progress.
  /// </summary>
  /// <param name="entry">The template entry.</param>
  /// <param name="sequence">The referenced sequence, or null when the reference is stale.</param>
  private static Collection<GameBot.Service.Models.ParameterScopeEntryDto>? BuildEffectiveParameters(
      QueueTemplateEntry entry,
      GameBot.Domain.Commands.CommandSequence? sequence) {
    var declarations = sequence?.Parameters
        ?? (IReadOnlyCollection<ParameterDeclaration>)Array.Empty<ParameterDeclaration>();
    if (declarations.Count == 0 && entry.ParameterValues.Count == 0) return null;

    var scope = ParameterScope.Empty
        .Child(ParameterScopeLayers.Sequence, null, declarations)
        .Child(ParameterScopeLayers.Entry, entry.ParameterValues, null);
    return ParameterDtoMapper.ToResponseScopeEntries(scope.Describe());
  }

  private static IResult NotFound() => Error(404, "not_found", "Queue template not found");

  private static IResult Error(int status, string code, string message, string? hint = null) =>
    Results.Json(new { error = new { code, message, hint } }, statusCode: status);
}

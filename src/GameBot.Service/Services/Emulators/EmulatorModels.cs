using GameBot.Domain.Emulators;
using GameBot.Emulator.Management;

namespace GameBot.Service.Services.Emulators;

/// <summary>A queue that uses an emulator instance (research.md R-009).</summary>
/// <param name="Id">The queue ID.</param>
/// <param name="Name">The queue name.</param>
/// <param name="Running">True when the queue runs now.</param>
internal sealed record QueueRef(string Id, string Name, bool Running);

/// <summary>One row of the emulator list (data-model.md, EmulatorRow).</summary>
internal sealed record EmulatorRow {
  public string? Key { get; init; }
  public required string TypeId { get; init; }
  public required string TypeName { get; init; }
  public int? Index { get; init; }
  public required string Name { get; init; }
  public required string State { get; init; }
  public string? DeviceSerial { get; init; }
  public EmulatorSettings Settings { get; init; } = new();
  public int? EffectiveFrameRate { get; init; }
  public IReadOnlyList<SettingDifference> Differences { get; init; } = [];
  public IReadOnlyList<QueueRef> Queues { get; init; } = [];
  public string? BusyBy { get; init; }
  public bool RootLocked { get; init; }
  public EmulatorJob? LastJob { get; init; }
}

/// <summary>The states of an <see cref="EmulatorRow"/>.</summary>
internal static class EmulatorRowStates {
  public const string Running = "running";
  public const string Stopped = "stopped";
  public const string Waiting = "waiting";
  public const string Creating = "creating";
  public const string Deleting = "deleting";
  public const string Failed = "failed";
}

/// <summary>The answer of the instance list.</summary>
internal sealed record EmulatorListResult(bool AnyTypeAvailable, IReadOnlyList<EmulatorRow> Items, int RecommendedCount, int NotRecommendedCount);

/// <summary>One emulator type for the UI.</summary>
internal sealed record EmulatorTypeInfo(string TypeId, string Name, bool Available, string? Version, IReadOnlyList<string> Capabilities, EmulatorLimits Limits);

/// <summary>The answer of the type list.</summary>
internal sealed record EmulatorTypesResult(IReadOnlyList<EmulatorTypeInfo> Items, int HostCpuCores, long HostMemoryMb);

/// <summary>The answer of the recommended settings.</summary>
internal sealed record RecommendedSettingsResult(string TypeId, EmulatorSettings Settings, EmulatorSettings Defaults, bool IsDefault);

/// <summary>The body of <c>POST /api/emulators</c>.</summary>
internal sealed record CreateEmulatorRequest {
  public string? TypeId { get; init; }
  public string? Name { get; init; }
  public string? CopyFromKey { get; init; }
  public bool ApplyRecommended { get; init; } = true;
}

/// <summary>The body of <c>PUT /api/emulators/{key}/settings</c>.</summary>
internal sealed record ChangeSettingsRequest {
  public EmulatorSettings? Settings { get; init; }
  public bool ConfirmRestart { get; init; }
}

/// <summary>The body of <c>POST /api/emulators/apply-recommended</c>.</summary>
internal sealed record ApplyRecommendedRequest {
  public IReadOnlyList<string>? Keys { get; init; }
  public bool ConfirmRestart { get; init; }
}

/// <summary>The answer of <c>POST /api/emulators/apply-recommended</c>.</summary>
internal sealed record ApplyRecommendedResult(string BatchId, IReadOnlyList<EmulatorJob> Jobs);

/// <summary>The body of <c>PUT /api/emulators/recommended</c>.</summary>
internal sealed record SaveRecommendedRequest {
  public string? TypeId { get; init; }
  public EmulatorSettings? Settings { get; init; }
}

/// <summary>An API error for the problem details answer.</summary>
internal sealed record EmulatorApiError(
  int StatusCode,
  string Code,
  string Detail,
  IReadOnlyList<string> FixSteps,
  IReadOnlyDictionary<string, string>? Fields = null,
  IReadOnlyList<QueueRef>? Queues = null) {
  /// <summary>Makes an error with the text of <see cref="EmulatorErrorCodes"/>.</summary>
  public static EmulatorApiError FromCode(string code, params string[] values) {
    var info = EmulatorErrorCodes.Describe(code, values);
    return new EmulatorApiError(info.HttpStatus == 0 ? 500 : info.HttpStatus, code, info.UserMessage, info.FixSteps);
  }

  /// <summary>Makes an error with a free sentence.</summary>
  public static EmulatorApiError Plain(int status, string code, string detail) => new(status, code, detail, []);
}

/// <summary>The close limit of the idle close (feature 240).</summary>
/// <param name="IdleCloseMinutes">The close limit in minutes. 0 turns the function off.</param>
/// <param name="DefaultMinutes">The value before the first save.</param>
/// <param name="MinMinutes">The smallest permitted value.</param>
/// <param name="MaxMinutes">The largest permitted value.</param>
internal sealed record IdleCloseResult(int IdleCloseMinutes, int DefaultMinutes, int MinMinutes, int MaxMinutes);

/// <summary>The request to change the close limit (feature 240).</summary>
internal sealed record SaveIdleCloseRequest {
  /// <summary>A JSON value, so that a text or a fraction also gets the answer with the range.</summary>
  public System.Text.Json.JsonElement IdleCloseMinutes { get; init; }
}

/// <summary>A result or an API error.</summary>
internal sealed record EmulatorResult<T>(T? Value, EmulatorApiError? Error) where T : class {
  public static EmulatorResult<T> Ok(T value) => new(value, null);
  public static EmulatorResult<T> Fail(EmulatorApiError error) => new(null, error);
}

/// <summary>The line of the emulator jobs. The worker owns the line.</summary>
internal interface IEmulatorJobQueue {
  /// <summary>Puts a stored job in the line.</summary>
  /// <param name="jobId">The ID of a job in the state waiting.</param>
  void Enqueue(string jobId);
}

/// <summary>Helper for the instance keys <c>&lt;typeId&gt;:&lt;index&gt;</c>.</summary>
internal static class EmulatorKey {
  /// <summary>Splits a key.</summary>
  /// <param name="key">The key.</param>
  /// <param name="typeId">The type ID.</param>
  /// <param name="index">The index.</param>
  /// <returns>False when the key has not the form <c>type:number</c>.</returns>
  public static bool TryParse(string? key, out string typeId, out int index) {
    typeId = string.Empty;
    index = -1;
    if (string.IsNullOrWhiteSpace(key)) return false;
    var at = key.LastIndexOf(':');
    if (at <= 0 || !int.TryParse(key.AsSpan(at + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out index)) return false;
    typeId = key[..at];
    return true;
  }
}

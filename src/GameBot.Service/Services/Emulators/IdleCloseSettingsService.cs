using System.Text.Json;
using GameBot.Domain.Emulators;

namespace GameBot.Service.Services.Emulators;

/// <summary>Reads and changes the close limit of the idle close (feature 240, contracts/api.md).</summary>
internal sealed partial class IdleCloseSettingsService {
  private const string Detail =
    "idleCloseMinutes must be a whole number from 0 to 1440. The value 0 turns the function off.";

  private const string FieldText = "Use a whole number from 0 to 1440.";

  private readonly IIdleCloseSettingsStore _store;
  private readonly ILogger<IdleCloseSettingsService> _logger;
  private readonly object _lock = new();

  /// <summary>Creates the service.</summary>
  /// <param name="store">The store of the close limit.</param>
  /// <param name="logger">The service log.</param>
  public IdleCloseSettingsService(IIdleCloseSettingsStore store, ILogger<IdleCloseSettingsService> logger) {
    _store = store;
    _logger = logger;
  }

  /// <summary>Gives the close limit with its default and its range.</summary>
  public IdleCloseResult Get() => Result(_store.ReadMinutes());

  /// <summary>Checks and saves a new close limit. A refused value does not change the stored value.</summary>
  /// <param name="request">The request body. Null when the request has no body.</param>
  public EmulatorResult<IdleCloseResult> Save(SaveIdleCloseRequest? request) {
    if (request is null || !TryReadMinutes(request.IdleCloseMinutes, out var minutes)) {
      return EmulatorResult<IdleCloseResult>.Fail(new EmulatorApiError(400, EmulatorErrorCodes.ValidationError, Detail, [],
        new Dictionary<string, string>(StringComparer.Ordinal) { ["idleCloseMinutes"] = FieldText }));
    }

    lock (_lock) {
      var old = _store.ReadMinutes();
      _store.SaveMinutes(minutes);
      if (old != minutes) LogLimitChanged(_logger, old, minutes);
    }
    return EmulatorResult<IdleCloseResult>.Ok(Result(minutes));
  }

  // A text, a fraction, true, null, and a missing member are not a whole number.
  private static bool TryReadMinutes(JsonElement value, out int minutes) {
    minutes = 0;
    return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out minutes) && IdleCloseSettings.IsValid(minutes);
  }

  private static IdleCloseResult Result(int minutes) =>
    new(minutes, IdleCloseSettings.DefaultMinutes, IdleCloseSettings.MinMinutes, IdleCloseSettings.MaxMinutes);

  [LoggerMessage(EventId = 1184, Level = LogLevel.Information, Message = "The close limit changed from {OldMinutes} to {NewMinutes} minutes.")]
  private static partial void LogLimitChanged(ILogger logger, int oldMinutes, int newMinutes);
}

using System;
using System.Collections.Generic;
using System.Globalization;
using GameBot.Domain.Commands;

namespace GameBot.Domain.Commands.GoalReached {
  /// <summary>
  /// The payload of a <c>goal-reached</c> action step (feature 214): the text that names what the run found.
  /// Read from <see cref="SequenceActionPayload.Parameters"/> in the same way as the <c>notify</c> payload.
  /// </summary>
  public sealed class GoalReachedPayload {
    /// <summary>Longest accepted text, in characters.</summary>
    public const int MaxMessageLength = 1000;

    /// <summary>The text of the step. It is never blank.</summary>
    public string Message { get; private set; } = string.Empty;

    /// <summary>
    /// Reads and validates a goal-reached payload.
    /// </summary>
    /// <param name="action">The action payload of the step.</param>
    /// <param name="payload">The payload on success. Null on failure.</param>
    /// <param name="error">The error text on failure. Null on success.</param>
    /// <returns>True when the payload is correct.</returns>
    public static bool TryRead(SequenceActionPayload? action, out GoalReachedPayload? payload, out string? error) {
      payload = null;
      error = null;
      if (action is null) {
        error = "action payload is missing";
        return false;
      }

      foreach (var key in action.Parameters.Keys) {
        if (!string.Equals(key, "message", StringComparison.Ordinal)) {
          error = $"unknown field '{key}'";
          return false;
        }
      }

      string? message = null;
      if (action.Parameters.TryGetValue("message", out var raw) && raw is not null) {
        message = raw as string ?? raw.ToString();
      }

      if (string.IsNullOrWhiteSpace(message)) {
        error = "requires a non-empty 'message'";
        return false;
      }

      if (message.Length > MaxMessageLength) {
        error = string.Format(
          CultureInfo.InvariantCulture,
          "'message' must be at most {0} characters (was: {1})",
          MaxMessageLength,
          message.Length);
        return false;
      }

      payload = new GoalReachedPayload { Message = message };
      return true;
    }

    /// <summary>Gives the errors of the payload. The list is empty when the payload is correct.</summary>
    public static IReadOnlyList<string> Validate(SequenceActionPayload? action) {
      return TryRead(action, out _, out var error) ? Array.Empty<string>() : new[] { error! };
    }
  }
}

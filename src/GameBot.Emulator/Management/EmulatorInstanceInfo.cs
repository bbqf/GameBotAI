namespace GameBot.Emulator.Management;

/// <summary>One row of the instance list of a provider (data-model.md).</summary>
/// <param name="Ref">The reference. Index and name are both set.</param>
/// <param name="State">The run state.</param>
/// <param name="DeviceSerial">The ADB serial of the instance, or null.</param>
public sealed record EmulatorInstanceInfo(EmulatorInstanceRef Ref, EmulatorRunState State, string? DeviceSerial);

/// <summary>The result of a command of a provider that can fail with a reason.</summary>
/// <param name="Success">True when the command did its work.</param>
/// <param name="ErrorCode">An error code of <c>EmulatorErrorCodes</c> when it failed.</param>
/// <param name="Detail">A short text for the log. It has no identity values.</param>
public sealed record EmulatorOperationResult(bool Success, string? ErrorCode = null, string? Detail = null) {
  /// <summary>A result with no error.</summary>
  public static EmulatorOperationResult Ok { get; } = new(true);

  /// <summary>Makes a failed result.</summary>
  /// <param name="code">The error code.</param>
  /// <param name="detail">The detail text.</param>
  public static EmulatorOperationResult Fail(string code, string? detail = null) => new(false, code, detail);
}

/// <summary>The result of a create or a copy.</summary>
/// <param name="Index">The index of the new instance, or null when it failed.</param>
/// <param name="ErrorCode">An error code when it failed.</param>
/// <param name="Detail">A short text for the log.</param>
public sealed record EmulatorCreateResult(int? Index, string? ErrorCode = null, string? Detail = null);

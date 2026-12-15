namespace GameBot.Emulator.Management;

/// <summary>The run state of an emulator instance (feature 234). It replaces <c>LdConsoleRunState</c> outside the LDPlayer provider.</summary>
public enum EmulatorRunState {
  /// <summary>The instance runs.</summary>
  Running,
  /// <summary>The instance is stopped.</summary>
  Stopped,
  /// <summary>The identifier matched no instance, or the tool gave an answer that GameBot does not know.</summary>
  NotFound
}

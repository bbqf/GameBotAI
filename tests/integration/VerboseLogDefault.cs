namespace GameBot.IntegrationTests;

/// <summary>
/// The existing tests read verbose log entries. The test hosts start with the verbose log on (feature 228, research R8).
/// A test that needs the default value off sets the environment variable or writes the setting file.
/// </summary>
internal static class VerboseLogDefault {
#pragma warning disable CA2255 // The module initializer sets the default value for all test hosts before the first host starts.
  [System.Runtime.CompilerServices.ModuleInitializer]
  internal static void Initialize() {
    Environment.SetEnvironmentVariable("Service__ExecutionLogs__VerboseDefault", "true");
  }
#pragma warning restore CA2255
}

namespace GameBot.Emulator.LdPlayer;

/// <summary>The seam over the <c>ldconsole.exe</c> process. Tests use a fake.</summary>
public interface ILdConsoleRunner {
  /// <summary>Runs <c>ldconsole</c> with the arguments.</summary>
  /// <param name="arguments">The command line arguments.</param>
  /// <param name="ct">Cancels the call.</param>
  /// <returns>The exit code, the standard output, and the standard error.</returns>
  Task<(int ExitCode, string StdOut, string StdErr)> RunAsync(string arguments, CancellationToken ct = default);
}

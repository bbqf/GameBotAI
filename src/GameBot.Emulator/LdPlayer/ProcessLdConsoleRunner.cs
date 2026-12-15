using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;

namespace GameBot.Emulator.LdPlayer;

/// <summary>Runs <c>ldconsole.exe</c> as a process.</summary>
public sealed class ProcessLdConsoleRunner : ILdConsoleRunner {
  private readonly string _ldconsole;
  private readonly ILogger? _logger;

  /// <summary>Creates the runner.</summary>
  /// <param name="ldconsolePath">The path of <c>ldconsole.exe</c>.</param>
  /// <param name="logger">The logger, or null.</param>
  public ProcessLdConsoleRunner(string ldconsolePath, ILogger? logger = null) {
    _ldconsole = ldconsolePath;
    _logger = logger;
  }

  /// <inheritdoc />
  public async Task<(int ExitCode, string StdOut, string StdErr)> RunAsync(string arguments, CancellationToken ct = default) {
    Log.ExecStart(_logger, _ldconsole, arguments);
    var psi = new ProcessStartInfo {
      FileName = _ldconsole,
      Arguments = arguments,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      UseShellExecute = false,
      CreateNoWindow = true,
    };
    using var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
    var stdout = new StringBuilder();
    var stderr = new StringBuilder();
    proc.OutputDataReceived += (_, e) => { if (e.Data is not null) stdout.AppendLine(e.Data); };
    proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) stderr.AppendLine(e.Data); };

    if (!proc.Start()) throw new InvalidOperationException("Failed to start ldconsole process");
    proc.BeginOutputReadLine();
    proc.BeginErrorReadLine();

    await proc.WaitForExitAsync(ct).ConfigureAwait(false);
    var so = stdout.ToString().TrimEnd();
    var se = stderr.ToString().TrimEnd();
    Log.ExecEnd(_logger, proc.ExitCode, arguments, Trunc(so));
    return (proc.ExitCode, so, se);
  }

  private static string Trunc(string s) => string.IsNullOrEmpty(s) || s.Length <= 200 ? s : string.Concat(s.AsSpan(0, 200), "...");

  private static class Log {
    private static readonly Action<ILogger, string, string, Exception?> _execStart =
        LoggerMessage.Define<string, string>(LogLevel.Debug, new EventId(1101, nameof(ExecStart)),
            "ldconsole exec start: {Tool} {Args}");

    private static readonly Action<ILogger, int, string, string, Exception?> _execEnd =
        LoggerMessage.Define<int, string, string>(LogLevel.Debug, new EventId(1102, nameof(ExecEnd)),
            "ldconsole exec end ({ExitCode}): cmd={Args} out={Stdout}");

    public static void ExecStart(ILogger? l, string tool, string args) { if (l != null) _execStart(l, tool, args, null); }
    public static void ExecEnd(ILogger? l, int exit, string args, string stdout) { if (l != null) _execEnd(l, exit, args, stdout, null); }
  }
}

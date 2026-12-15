using System.Globalization;
using GameBot.Emulator.LdPlayer;
using Microsoft.Extensions.Logging;

namespace GameBot.Emulator.Adb;

/// <summary>Run state of an LDPlayer instance as reported by <c>ldconsole isrunning</c>.</summary>
public enum LdConsoleRunState {
  /// <summary>Instance reported "running".</summary>
  Running,
  /// <summary>Instance reported "stop"/stopped.</summary>
  Stopped,
  /// <summary>The identifier matched no instance (or the tool gave an unrecognized answer).</summary>
  NotFound
}

/// <summary>
/// Windows-only wrapper over LDPlayer's <c>ldconsole.exe</c> CLI for the ensure-emulator-running
/// action (feature 070). Mirrors <see cref="AdbClient"/>: process-exec + <see cref="LoggerMessage"/>
/// logging. Instances are addressed by name (<c>--name</c>) or index (<c>--index</c>).
/// </summary>
public sealed class LdConsoleClient {
  private readonly ILdConsoleRunner _runner;

  /// <summary>Creates a client that runs <c>ldconsole.exe</c> as a process.</summary>
  /// <param name="ldconsolePath">The path of <c>ldconsole.exe</c>.</param>
  /// <param name="logger">The logger, or null.</param>
  public LdConsoleClient(string ldconsolePath, ILogger? logger = null) : this(new ProcessLdConsoleRunner(ldconsolePath, logger)) {
  }

  /// <summary>Creates a client over a runner. Tests use a fake runner.</summary>
  /// <param name="runner">The runner.</param>
  public LdConsoleClient(ILdConsoleRunner runner) {
    ArgumentNullException.ThrowIfNull(runner);
    _runner = runner;
  }

  /// <summary>Returns the run state of the addressed instance, or <see cref="LdConsoleRunState.NotFound"/>.</summary>
  public async Task<LdConsoleRunState> IsRunningAsync(string? instanceName, int? instanceIndex, CancellationToken ct = default) {
    var (code, stdout, stderr) = await ExecAsync($"isrunning {InstanceArg(instanceName, instanceIndex)}", ct).ConfigureAwait(false);
    return ParseRunState(code, stdout, stderr);
  }

  /// <summary>Launches (starts) the addressed instance.</summary>
  public Task<(int ExitCode, string StdOut, string StdErr)> LaunchAsync(string? instanceName, int? instanceIndex, CancellationToken ct = default) =>
    ExecAsync($"launch {InstanceArg(instanceName, instanceIndex)}", ct);

  /// <summary>Restarts the addressed instance in place (single <c>reboot</c> command).</summary>
  public Task<(int ExitCode, string StdOut, string StdErr)> RebootAsync(string? instanceName, int? instanceIndex, CancellationToken ct = default) =>
    ExecAsync($"reboot {InstanceArg(instanceName, instanceIndex)}", ct);

  /// <summary>Stops an instance with <c>ldconsole quit --index N</c> (feature 231).</summary>
  /// <param name="index">The LDPlayer index.</param>
  /// <param name="ct">Cancels the command.</param>
  public Task<(int ExitCode, string StdOut, string StdErr)> QuitAsync(int index, CancellationToken ct = default) =>
    ExecAsync($"quit --index {index.ToString(CultureInfo.InvariantCulture)}", ct);

  /// <summary>
  /// Changes the root setting of a stopped instance with <c>ldconsole modify --index N --root 1|0</c> (feature 231). The
  /// instance reads the setting at its next start.
  /// </summary>
  /// <param name="index">The LDPlayer index.</param>
  /// <param name="on">True for root on.</param>
  /// <param name="ct">Cancels the command.</param>
  public Task<(int ExitCode, string StdOut, string StdErr)> ModifyRootAsync(int index, bool on, CancellationToken ct = default) =>
    ExecAsync($"modify --index {index.ToString(CultureInfo.InvariantCulture)} --root {(on ? "1" : "0")}", ct);

  /// <summary>Lists all LDPlayer instances with <c>ldconsole list2</c> (feature 230).</summary>
  /// <param name="ct">Cancels the command.</param>
  /// <returns>The instances in the order of <c>list2</c>. An error gives an empty list.</returns>
  public async Task<IReadOnlyList<LdInstanceInfo>> ListInstancesAsync(CancellationToken ct = default) {
    var (code, stdout, _) = await ExecAsync("list2", ct).ConfigureAwait(false);
    return code == 0 ? ParseList2(stdout) : [];
  }

  /// <summary>
  /// Reads the output of <c>ldconsole list2</c>. Each line is
  /// <c>index,name,topWindow,bindWindow,androidStarted,pid,vboxPid[,width,height,dpi]</c>.
  /// The parser skips a line with fewer than 5 values or with an index that is not a number.
  /// </summary>
  /// <param name="stdout">The output of <c>list2</c>.</param>
  /// <returns>
  /// One item for each valid line. <c>androidStarted</c> = 1 gives <see cref="LdInstanceInfo.IsRunning"/> = true. A
  /// <c>pid</c> or <c>vboxPid</c> above 0 gives <see cref="LdInstanceInfo.HasProcess"/> = true.
  /// </returns>
  public static IReadOnlyList<LdInstanceInfo> ParseList2(string? stdout) {
    var result = new List<LdInstanceInfo>();
    if (string.IsNullOrWhiteSpace(stdout)) return result;
    foreach (var raw in stdout.Split('\n')) {
      var line = raw.Trim();
      if (line.Length == 0) continue;
      var parts = line.Split(',');
      if (parts.Length < 5) continue;
      if (!int.TryParse(parts[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var index)) continue;
      // The name can have a comma: the values after the name are numbers, so take the name from the middle.
      // LDPlayer 9 gives 8 values after the name; older versions give 5.
      var trailing = parts.Length >= 10 ? 8 : parts.Length >= 7 ? 5 : parts.Length - 2;
      var nameEnd = parts.Length - 1 - trailing;
      var name = string.Join(',', parts[1..(nameEnd + 1)]).Trim();
      var started = parts[nameEnd + 3].Trim();
      result.Add(new LdInstanceInfo(index, name, started == "1") { HasProcess = IsProcessId(parts, nameEnd + 4) || IsProcessId(parts, nameEnd + 5) });
    }
    return result;
  }

  private static bool IsProcessId(string[] parts, int at) =>
    at < parts.Length && int.TryParse(parts[at].Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var pid) && pid > 0;

  /// <summary>Builds the <c>--name</c>/<c>--index</c> selector; name wins when both are supplied.</summary>
  public static string InstanceArg(string? instanceName, int? instanceIndex) {
    if (!string.IsNullOrWhiteSpace(instanceName)) return $"--name \"{instanceName}\"";
    if (instanceIndex is not null) return $"--index {instanceIndex.Value.ToString(CultureInfo.InvariantCulture)}";
    return string.Empty;
  }

  /// <summary>
  /// Maps <c>isrunning</c> output to a run state. Recognizes only the documented "running" and "stop"
  /// answers; a non-zero exit, empty output, or any other text is treated as <see cref="LdConsoleRunState.NotFound"/>
  /// (a nonexistent instance identifier), which the handler surfaces as a step failure (FR-014).
  /// </summary>
  public static LdConsoleRunState ParseRunState(int exitCode, string? stdout, string? stderr) {
    var text = (stdout ?? string.Empty).Trim();
    if (exitCode == 0) {
      if (text.Equals("running", StringComparison.OrdinalIgnoreCase)) return LdConsoleRunState.Running;
      if (text.StartsWith("stop", StringComparison.OrdinalIgnoreCase)) return LdConsoleRunState.Stopped;
    }
    return LdConsoleRunState.NotFound;
  }

  /// <summary>Makes an empty instance with <c>ldconsole add --name</c>.</summary>
  /// <param name="name">The name. The name rules of the domain keep it free of quotes.</param>
  /// <param name="ct">Cancels the command.</param>
  public Task<(int ExitCode, string StdOut, string StdErr)> AddAsync(string name, CancellationToken ct = default) =>
    ExecAsync($"add --name {Quote(name)}", ct);

  /// <summary>Copies an instance with <c>ldconsole copy --name --from</c>.</summary>
  /// <param name="name">The name of the new instance.</param>
  /// <param name="fromIndex">The index of the source.</param>
  /// <param name="ct">Cancels the command.</param>
  public Task<(int ExitCode, string StdOut, string StdErr)> CopyAsync(string name, int fromIndex, CancellationToken ct = default) =>
    ExecAsync($"copy --name {Quote(name)} --from {fromIndex.ToString(CultureInfo.InvariantCulture)}", ct);

  /// <summary>Deletes an instance with <c>ldconsole remove --index</c>.</summary>
  /// <param name="index">The index.</param>
  /// <param name="ct">Cancels the command.</param>
  public Task<(int ExitCode, string StdOut, string StdErr)> RemoveAsync(int index, CancellationToken ct = default) =>
    ExecAsync($"remove --index {index.ToString(CultureInfo.InvariantCulture)}", ct);

  /// <summary>Runs <c>ldconsole modify --index N</c> with the given options.</summary>
  /// <param name="index">The index.</param>
  /// <param name="options">The options, for example <c>--cpu 4</c>.</param>
  /// <param name="ct">Cancels the command.</param>
  public Task<(int ExitCode, string StdOut, string StdErr)> ModifyAsync(int index, string options, CancellationToken ct = default) =>
    ExecAsync($"modify --index {index.ToString(CultureInfo.InvariantCulture)} {options}", ct);

  /// <summary>Gives the version of LDPlayer from the first line of the help text, or null.</summary>
  /// <param name="ct">Cancels the command.</param>
  public async Task<string?> GetVersionAsync(CancellationToken ct = default) {
    var (_, stdout, _) = await ExecAsync(string.Empty, ct).ConfigureAwait(false);
    return ParseVersion(stdout);
  }

  /// <summary>Reads the version from the help text of <c>ldconsole</c>.</summary>
  /// <param name="stdout">The help text.</param>
  /// <returns>The version, for example <c>9.2.6.1</c>, or null.</returns>
  public static string? ParseVersion(string? stdout) {
    var line = (stdout ?? string.Empty).Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
    if (line is null) return null;
    var match = System.Text.RegularExpressions.Regex.Match(line, @"\d+(\.\d+)+", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1));
    return match.Success ? match.Value : null;
  }

  /// <summary>Runs <c>ldconsole</c> with the arguments.</summary>
  /// <param name="arguments">The command line.</param>
  /// <param name="ct">Cancels the command.</param>
  public Task<(int ExitCode, string StdOut, string StdErr)> ExecAsync(string arguments, CancellationToken ct = default) =>
    _runner.RunAsync(arguments, ct);

  private static string Quote(string name) => "\"" + (name ?? throw new ArgumentNullException(nameof(name))).Replace("\"", string.Empty, StringComparison.Ordinal) + "\"";
}

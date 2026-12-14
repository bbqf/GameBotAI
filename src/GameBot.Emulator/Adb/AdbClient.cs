using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Extensions.Logging;

namespace GameBot.Emulator.Adb;

[SupportedOSPlatform("windows")]
public sealed class AdbClient : IAdbSessionClient {
  private readonly string _adb;
  private readonly string? _serial;
  private readonly ILogger? _logger;

  public AdbClient() : this(AdbResolver.ResolveAdbPath() ?? "adb", null, null) { }

  public AdbClient(ILogger? logger) : this(AdbResolver.ResolveAdbPath() ?? "adb", null, logger) { }

  public AdbClient(string adbPath) : this(adbPath, null, null) { }

  private AdbClient(string adbPath, string? serial, ILogger? logger) {
    _adb = adbPath;
    _serial = serial;
    _logger = logger;
  }

  public AdbClient WithSerial(string? serial) => new(_adb, serial, _logger);

  public Task<(int ExitCode, string StdOut, string StdErr)> ExecAsync(string arguments, CancellationToken ct = default) {
    var args = string.IsNullOrWhiteSpace(_serial) ? arguments : $"-s {_serial} {arguments}";
    var psi = NewStartInfo();
    AddSerialAndWords(psi, arguments);
    return ExecProcessAsync(psi, args, ct);
  }

  /// <summary>
  /// Puts <c>-s</c> and the serial, then each word of <paramref name="arguments"/>, as separate items in
  /// <see cref="ProcessStartInfo.ArgumentList"/> (feature 230). Thus a serial from a request stays one argument
  /// and cannot add other adb arguments. The words of <paramref name="arguments"/> must not contain quotes.
  /// </summary>
  private void AddSerialAndWords(ProcessStartInfo psi, string arguments) {
    if (!string.IsNullOrWhiteSpace(_serial)) {
      psi.ArgumentList.Add("-s");
      psi.ArgumentList.Add(_serial);
    }
    foreach (var word in (arguments ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) {
      psi.ArgumentList.Add(word);
    }
  }

  /// <summary>
  /// Sends <c>input text</c> for one character (feature 192 and 195). The character goes in single
  /// quotes for the device shell, and <see cref="ProcessStartInfo.ArgumentList"/> does the quotes for
  /// the Windows command line. Thus the character cannot start a shell function on the device.
  /// </summary>
  /// <param name="chunk">One character from <see cref="AdbTextEncoder.SplitCharacters"/> that is not a space.</param>
  /// <param name="ct">Cancels the command and kills the adb process.</param>
  public Task<(int ExitCode, string StdOut, string StdErr)> InputTextAsync(string chunk, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(chunk);
    Log.InputText(_logger, chunk.Length);
    var psi = NewStartInfo();
    if (!string.IsNullOrWhiteSpace(_serial)) {
      psi.ArgumentList.Add("-s");
      psi.ArgumentList.Add(_serial);
    }
    psi.ArgumentList.Add("shell");
    psi.ArgumentList.Add("input text " + AdbTextEncoder.QuoteForDeviceShell(chunk));
    return ExecProcessAsync(psi, string.Join(' ', psi.ArgumentList), ct);
  }

  /// <summary>
  /// Runs adb with each argument as one item of <see cref="ProcessStartInfo.ArgumentList"/> (feature 230).
  /// Thus a file path or a package name with spaces or quotes stays one argument.
  /// </summary>
  /// <param name="arguments">The adb arguments, with no <c>-s</c>. The method adds <c>-s</c> when the client has a serial.</param>
  /// <param name="ct">Cancels the command and kills the adb process.</param>
  /// <returns>The exit code, the standard output, and the standard error.</returns>
  public Task<(int ExitCode, string StdOut, string StdErr)> ExecArgumentsAsync(IReadOnlyList<string> arguments, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(arguments);
    var psi = NewStartInfo();
    if (!string.IsNullOrWhiteSpace(_serial)) {
      psi.ArgumentList.Add("-s");
      psi.ArgumentList.Add(_serial);
    }
    foreach (var argument in arguments) psi.ArgumentList.Add(argument);
    return ExecProcessAsync(psi, string.Join(' ', psi.ArgumentList), ct);
  }

  /// <summary>
  /// Installs one package file (<c>install -r</c>) or a split set (<c>install-multiple -r</c>) (feature 230).
  /// The method never uses <c>-d</c>, thus Android refuses an older version.
  /// </summary>
  /// <param name="files">The local paths of the package files. One file, or a base file and its splits.</param>
  /// <param name="installerPackage">The installer package for <c>-i</c>, or null for no <c>-i</c>.</param>
  /// <param name="ct">Cancels the install and kills the adb process.</param>
  /// <returns>The exit code and the outputs. <c>AdbInstallOutputParser</c> reads them.</returns>
  /// <exception cref="ArgumentException">The file list is empty.</exception>
  public Task<(int ExitCode, string StdOut, string StdErr)> InstallPackagesAsync(IReadOnlyList<string> files, string? installerPackage, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(files);
    if (files.Count == 0) throw new ArgumentException("No package file.", nameof(files));
    var args = new List<string> { files.Count == 1 ? "install" : "install-multiple", "-r" };
    if (!string.IsNullOrWhiteSpace(installerPackage)) {
      args.Add("-i");
      args.Add(installerPackage);
    }
    args.AddRange(files);
    return ExecArgumentsAsync(args, ct);
  }

  /// <summary>Copies a local file to the device with <c>adb push</c> (feature 230).</summary>
  /// <param name="localPath">The local file.</param>
  /// <param name="devicePath">The full path on the device.</param>
  /// <param name="ct">Cancels the copy and kills the adb process.</param>
  public Task<(int ExitCode, string StdOut, string StdErr)> PushFileAsync(string localPath, string devicePath, CancellationToken ct = default) {
    ArgumentException.ThrowIfNullOrWhiteSpace(localPath);
    ArgumentException.ThrowIfNullOrWhiteSpace(devicePath);
    return ExecArgumentsAsync(["push", localPath, devicePath], ct);
  }

  /// <summary>Copies a file from the device to this computer with <c>adb pull</c> (feature 231).</summary>
  /// <param name="devicePath">The full path on the device.</param>
  /// <param name="localPath">The local file.</param>
  /// <param name="ct">Cancels the copy and kills the adb process.</param>
  public Task<(int ExitCode, string StdOut, string StdErr)> PullFileAsync(string devicePath, string localPath, CancellationToken ct = default) {
    ArgumentException.ThrowIfNullOrWhiteSpace(devicePath);
    ArgumentException.ThrowIfNullOrWhiteSpace(localPath);
    return ExecArgumentsAsync(["pull", devicePath, localPath], ct);
  }

  /// <summary>Runs <c>adb shell</c> with the given arguments (feature 230).</summary>
  /// <param name="arguments">The shell command and its arguments.</param>
  /// <param name="ct">Cancels the command and kills the adb process.</param>
  public Task<(int ExitCode, string StdOut, string StdErr)> ShellAsync(IReadOnlyList<string> arguments, CancellationToken ct = default) {
    ArgumentNullException.ThrowIfNull(arguments);
    var args = new List<string>(arguments.Count + 1) { "shell" };
    args.AddRange(arguments);
    return ExecArgumentsAsync(args, ct);
  }

  private ProcessStartInfo NewStartInfo() => new() {
    FileName = _adb,
    RedirectStandardOutput = true,
    RedirectStandardError = true,
    UseShellExecute = false,
    CreateNoWindow = true,
  };

  private async Task<(int ExitCode, string StdOut, string StdErr)> ExecProcessAsync(ProcessStartInfo psi, string args, CancellationToken ct) {
    Log.ExecStart(_logger, _adb, args);
    using var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
    var stdout = new StringBuilder();
    var stderr = new StringBuilder();
    proc.OutputDataReceived += (_, e) => { if (e.Data is not null) stdout.AppendLine(e.Data); };
    proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) stderr.AppendLine(e.Data); };

    if (!proc.Start()) throw new InvalidOperationException("Failed to start adb process");
    // Feature 106 (research R-004): a cancel kills the adb process. Without this, each timed-out
    // command leaves an adb process alive, and a wedged device collects them without limit.
    using var killOnCancel = ct.Register(() => TryKill(proc));
    proc.BeginOutputReadLine();
    proc.BeginErrorReadLine();

    try {
      await proc.WaitForExitAsync(ct).ConfigureAwait(false);
    }
    catch (Exception ex) when (ex is not OperationCanceledException && ct.IsCancellationRequested) {
      throw new OperationCanceledException(ct);
    }
    var so = stdout.ToString().TrimEnd();
    var se = stderr.ToString().TrimEnd();
    Log.ExecEnd(_logger, proc.ExitCode, args, Trunc(so), Trunc(se));
    return (proc.ExitCode, so, se);
  }

  public Task<(int ExitCode, string StdOut, string StdErr)> KeyEventAsync(int keyCode, CancellationToken ct = default) {
    Log.KeyEvent(_logger, keyCode);
    return ExecAsync($"shell input keyevent {keyCode}", ct);
  }

  public Task<(int ExitCode, string StdOut, string StdErr)> TapAsync(int x, int y, CancellationToken ct = default) {
    Log.Tap(_logger, x, y);
    return ExecAsync($"shell input tap {x} {y}", ct);
  }

  public Task<(int ExitCode, string StdOut, string StdErr)> SwipeAsync(int x1, int y1, int x2, int y2, int? durationMs = null, CancellationToken ct = default) {
    Log.Swipe(_logger, x1, y1, x2, y2, durationMs);
    return ExecAsync($"shell input swipe {x1} {y1} {x2} {y2} {(durationMs is null ? string.Empty : durationMs.Value.ToString(CultureInfo.InvariantCulture))}", ct);
  }

  /// <summary>
  /// Returns the package name of the activity currently in the foreground on this device,
  /// or <c>null</c> if it cannot be determined. Parses the <c>mResumedActivity</c> line from
  /// <c>dumpsys activity activities</c>.
  /// Expected execution time: &lt;1 second under normal connected-emulator conditions.
  /// </summary>
  public async Task<string?> GetForegroundPackageAsync(CancellationToken ct = default) {
    var (_, stdout, _) = await ExecAsync("shell dumpsys activity activities", ct).ConfigureAwait(false);
    return ParseForegroundPackage(stdout);
  }

  /// <summary>
  /// Parses the foreground package name from <c>dumpsys activity activities</c> output.
  /// Looks for the line containing <c>mResumedActivity</c> and extracts the package before <c>/</c>
  /// in the segment after <c>u0 </c>.
  /// </summary>
  public static string? ParseForegroundPackage(string adbOutput) {
    ArgumentNullException.ThrowIfNull(adbOutput);
    foreach (var line in adbOutput.Split('\n')) {
      var trimmed = line.Trim();
      if (!trimmed.Contains("mResumedActivity", StringComparison.OrdinalIgnoreCase)) continue;
      var u0Index = trimmed.IndexOf("u0 ", StringComparison.Ordinal);
      if (u0Index < 0) continue;
      var afterU0 = trimmed[(u0Index + 3)..];
      var slashIndex = afterU0.IndexOf('/', StringComparison.Ordinal);
      if (slashIndex <= 0) continue;
      return afterU0[..slashIndex];
    }
    return null;
  }

  /// <summary>
  /// Launches the app with the given package name on this device using the monkey launcher.
  /// Fire-and-forget: the result is not inspected by the caller.
  /// </summary>
  public Task<(int ExitCode, string StdOut, string StdErr)> LaunchAppAsync(string packageName, CancellationToken ct = default) {
    Log.LaunchApp(_logger, packageName);
    return ExecAsync($"shell monkey -p {packageName} -c android.intent.category.LAUNCHER 1", ct);
  }

  /// <summary>
  /// Stops the app with the given package name on this device (<c>adb shell am force-stop</c>).
  /// The caller must pass a safe package name.
  /// </summary>
  public Task<(int ExitCode, string StdOut, string StdErr)> ForceStopAppAsync(string packageName, CancellationToken ct = default) {
    return ExecAsync($"shell am force-stop {packageName}", ct);
  }

  /// <summary>
  /// Asks the device if a <c>screencap</c> process still runs (<c>adb shell pidof screencap</c>), with a
  /// time limit of <paramref name="timeoutMs"/>. Returns true when the answer has a process ID. Returns
  /// false when the answer is empty and the exit is clean. Returns null (unknown) for an error, a
  /// time-out, or any other answer. This call starts no <c>screencap</c> process (feature 121, R-013).
  /// </summary>
  public async Task<bool?> HasRunningScreencapAsync(int timeoutMs, CancellationToken ct = default) {
    using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
    limit.CancelAfter(Math.Max(1, timeoutMs));
    try {
      var (exit, stdout, stderr) = await ExecAsync("shell pidof screencap", limit.Token).ConfigureAwait(false);
      return ParsePidofAnswer(exit, stdout, stderr);
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested) {
      throw;
    }
    catch (OperationCanceledException) {
      return null;
    }
    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException) {
      return null;
    }
  }

  /// <summary>
  /// Reads the answer of <c>pidof screencap</c>. See <see cref="HasRunningScreencapAsync"/> for the rules.
  /// </summary>
  public static bool? ParsePidofAnswer(int exitCode, string? stdout, string? stderr) {
    var output = (stdout ?? string.Empty).Trim();
    var error = (stderr ?? string.Empty).Trim();
    if (output.Length > 0) {
      foreach (var token in output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) {
        if (!token.All(char.IsAsciiDigit)) return null;
      }
      return true;
    }
    // The shell of the device can give exit code 1 when pidof finds no process.
    if (error.Length == 0 && exitCode is 0 or 1) return false;
    return null;
  }

  public async Task<byte[]> GetScreenshotPngAsync(CancellationToken ct = default) {
    // Use exec-out for raw PNG
    var cmdArgs = string.IsNullOrWhiteSpace(_serial) ? "exec-out screencap -p" : $"-s {_serial} exec-out screencap -p";
    Log.ScreencapStart(_logger, cmdArgs);
    var psi = new ProcessStartInfo {
      FileName = _adb,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      UseShellExecute = false,
      CreateNoWindow = true,
    };
    AddSerialAndWords(psi, "exec-out screencap -p");
    using var proc = new Process { StartInfo = psi };
    if (!proc.Start()) throw new InvalidOperationException("Failed to start adb process");
    // Feature 106 (research R-004): register the kill before the first read. On Windows the output
    // pipe is synchronous, so a cancel does not stop CopyToAsync. The kill closes the pipe, and the
    // blocked read returns.
    using var killOnCancel = ct.Register(() => TryKill(proc));
    using var ms = new MemoryStream();
    try {
      await proc.StandardOutput.BaseStream.CopyToAsync(ms, ct).ConfigureAwait(false);
      await proc.WaitForExitAsync(ct).ConfigureAwait(false);
    }
    catch (Exception ex) when (ex is not OperationCanceledException && ct.IsCancellationRequested) {
      throw new OperationCanceledException(ct);
    }
    // The kill can make the read return early with no exception.
    ct.ThrowIfCancellationRequested();
    var png = ms.ToArray();
    if (png.Length == 0) {
      var err = await proc.StandardError.ReadToEndAsync(ct).ConfigureAwait(false);
      throw new InvalidOperationException($"Failed to capture screenshot: {err}");
    }
    Log.ScreencapEnd(_logger, png.Length);
    return png;
  }

  /// <summary>Kills the process and its children when it did not exit. Ignores a process that already ended.</summary>
  private static void TryKill(Process proc) {
    try {
      if (!proc.HasExited) proc.Kill(entireProcessTree: true);
    }
    catch (InvalidOperationException) { /* the process ended or never started */ }
    catch (System.ComponentModel.Win32Exception) { /* the process ends now, or access was refused */ }
  }

  private static string Trunc(string s) {
    if (string.IsNullOrEmpty(s)) return s;
    return s.Length <= 200 ? s : string.Concat(s.AsSpan(0, 200), "...");
  }
}

internal static class Log {
  private static readonly Action<ILogger, string, string, Exception?> _execStart =
      LoggerMessage.Define<string, string>(LogLevel.Debug, new EventId(1001, nameof(ExecStart)),
          "ADB exec start: {Adb} {Args}");

  private static readonly Action<ILogger, int, string, string, Exception?> _execEnd =
      LoggerMessage.Define<int, string, string>(LogLevel.Debug, new EventId(1002, nameof(ExecEnd)),
          "ADB exec end ({ExitCode}): cmd={Args} out={Stdout}");

  private static readonly Action<ILogger, int, Exception?> _keyEvent =
      LoggerMessage.Define<int>(LogLevel.Debug, new EventId(1003, nameof(KeyEvent)),
          "ADB keyevent {Key}");

  private static readonly Action<ILogger, int, int, Exception?> _tap =
      LoggerMessage.Define<int, int>(LogLevel.Debug, new EventId(1004, nameof(Tap)),
          "ADB tap {X} {Y}");

  private static readonly Action<ILogger, int, int, int, int, int?, Exception?> _swipe =
      LoggerMessage.Define<int, int, int, int, int?>(LogLevel.Debug, new EventId(1005, nameof(Swipe)),
          "ADB swipe {X1} {Y1} {X2} {Y2} {Dur}");

  private static readonly Action<ILogger, string, Exception?> _screencapStart =
      LoggerMessage.Define<string>(LogLevel.Debug, new EventId(1006, nameof(ScreencapStart)),
          "ADB screencap start: {Args}");

  private static readonly Action<ILogger, int, Exception?> _screencapEnd =
      LoggerMessage.Define<int>(LogLevel.Debug, new EventId(1007, nameof(ScreencapEnd)),
          "ADB screencap end size={Bytes}");

  private static readonly Action<ILogger, string, Exception?> _launchApp =
      LoggerMessage.Define<string>(LogLevel.Debug, new EventId(1008, nameof(LaunchApp)),
          "ADB launch app {Package}");

  public static void ExecStart(ILogger? l, string adb, string args) { if (l != null) _execStart(l, adb, args, null); }
  public static void ExecEnd(ILogger? l, int exit, string args, string stdout, string stderr) { if (l != null) _execEnd(l, exit, args, stdout, null); }
  public static void KeyEvent(ILogger? l, int key) { if (l != null) _keyEvent(l, key, null); }
  public static void Tap(ILogger? l, int x, int y) { if (l != null) _tap(l, x, y, null); }
  public static void Swipe(ILogger? l, int x1, int y1, int x2, int y2, int? dur) { if (l != null) _swipe(l, x1, y1, x2, y2, dur, null); }
  public static void ScreencapStart(ILogger? l, string args) { if (l != null) _screencapStart(l, args, null); }
  public static void ScreencapEnd(ILogger? l, int bytes) { if (l != null) _screencapEnd(l, bytes, null); }
  public static void LaunchApp(ILogger? l, string pkg) { if (l != null) _launchApp(l, pkg, null); }
  public static void InputText(ILogger? l, int length) { if (l != null) _inputText(l, length, null); }

  // Feature 192: the log holds the length of the chunk, not the text.
  private static readonly Action<ILogger, int, Exception?> _inputText =
      LoggerMessage.Define<int>(LogLevel.Debug, new EventId(1009, nameof(InputText)),
          "ADB input text length={Length}");
}

using GameBot.Emulator.LdPlayer;

namespace GameBot.UnitTests.Emulators;

/// <summary>A fake <c>ldconsole</c>: it keeps a list of instances and answers the commands of the provider.</summary>
internal sealed class FakeLdConsoleRunner : ILdConsoleRunner {
  public List<(int Index, string Name, bool Running)> Instances { get; } = [];
  public List<string> Calls { get; } = [];
  public int ExitCode { get; set; }
  public bool IgnoreRemove { get; set; }
  public bool IgnoreAdd { get; set; }
  /// <summary>Called for each modify command: index and options.</summary>
  public Action<int, string>? OnModify { get; set; }
  /// <summary>Called after add or copy with the new index.</summary>
  public Action<int>? OnAdd { get; set; }
  /// <summary>
  /// Indexes with a VM process but no started Android: an instance that boots, or one after quit. Each list2 call
  /// takes one from the count; at 0 the process has ended. A remove while the count is above 0 does not remove.
  /// </summary>
  public Dictionary<int, int> VmProcessPolls { get; } = [];
  /// <summary>After quit, the VM process stays for this many list2 calls, like the real tool.</summary>
  public int VmProcessPollsAfterQuit { get; set; }

  public Task<(int ExitCode, string StdOut, string StdErr)> RunAsync(string arguments, CancellationToken ct = default) {
    Calls.Add(arguments);
    if (ExitCode != 0) return Task.FromResult((ExitCode, string.Empty, "error"));
    var words = arguments.Split(' ', 2);
    switch (words[0]) {
      case "list2": {
        var text = string.Join('\n', Instances.Select(i => $"{i.Index},{i.Name},0,0,{(i.Running ? 1 : 0)},{(i.Running ? 100 : -1)},{(i.Running || HasVm(i.Index) ? 200 : -1)},540,960,240"));
        foreach (var key in VmProcessPolls.Keys.ToList()) {
          if (VmProcessPolls[key] > 0) VmProcessPolls[key]--;
        }
        return Ok(text);
      }
      case "isrunning": {
        var found = Find(arguments);
        return Ok(found is null ? "unknown" : found.Value.Running ? "running" : "stop");
      }
      case "quit": {
        var i = Instances.FindIndex(x => x.Index == IndexOf(arguments));
        if (i >= 0) {
          var hadProcess = Instances[i].Running || HasVm(Instances[i].Index);
          Instances[i] = Instances[i] with { Running = false };
          VmProcessPolls[Instances[i].Index] = hadProcess ? VmProcessPollsAfterQuit : 0;
        }
        return Ok(string.Empty);
      }
      case "launch": {
        var i = Instances.FindIndex(x => x.Index == IndexOf(arguments));
        if (i >= 0) Instances[i] = Instances[i] with { Running = true };
        return Ok(string.Empty);
      }
      case "add":
      case "copy": {
        // The real tool gives the index of the new instance as the exit code (LDPlayer 9).
        var index = NextIndex();
        if (IgnoreAdd) return Ok(string.Empty);
        Instances.Add((index, NameOf(arguments), false));
        OnAdd?.Invoke(index);
        return Task.FromResult((index, string.Empty, string.Empty));
      }
      case "remove": {
        if (!IgnoreRemove && !HasVm(IndexOf(arguments))) Instances.RemoveAll(x => x.Index == IndexOf(arguments));
        return Ok(string.Empty);
      }
      case "modify":
        OnModify?.Invoke(IndexOf(arguments), arguments);
        return Ok(string.Empty);
      default:
        return Ok("ldplayer v9.9.9.9 Command Line Management Interface\nUsage:");
    }
  }

  private bool HasVm(int index) => VmProcessPolls.TryGetValue(index, out var polls) && polls > 0;

  private static Task<(int, string, string)> Ok(string text) => Task.FromResult((0, text, string.Empty));

  private (int Index, string Name, bool Running)? Find(string arguments) {
    var index = IndexOf(arguments);
    var name = NameOf(arguments);
    foreach (var i in Instances) {
      if (index >= 0 && i.Index == index) return i;
      if (index < 0 && string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase)) return i;
    }
    return null;
  }

  private int NextIndex() => Enumerable.Range(0, 256).First(n => Instances.All(i => i.Index != n));

  private static int IndexOf(string arguments) {
    var at = arguments.IndexOf("--index ", StringComparison.Ordinal);
    if (at < 0) return -1;
    var rest = arguments[(at + 8)..].Split(' ')[0];
    return int.Parse(rest, System.Globalization.CultureInfo.InvariantCulture);
  }

  private static string NameOf(string arguments) {
    var at = arguments.IndexOf("--name \"", StringComparison.Ordinal);
    if (at < 0) return string.Empty;
    var rest = arguments[(at + 8)..];
    return rest[..rest.IndexOf('"', StringComparison.Ordinal)];
  }
}

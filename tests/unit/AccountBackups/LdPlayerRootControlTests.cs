#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Domain.AccountBackups;
using GameBot.Service.Services.AccountBackups;
using GameBot.UnitTests.GameInstall;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameBot.UnitTests.AccountBackups;

public sealed class LdPlayerRootControlTests : IDisposable {
  private readonly string _root = Path.Combine(Path.GetTempPath(), "gb-acc-root-" + Guid.NewGuid().ToString("N"));
  private readonly FakeConsole _console = new();
  private readonly FakeLocator _locator = new();
  private readonly FakeAccountShellFactory _shells = new();
  private readonly FileRootChangeStore _records;

  public LdPlayerRootControlTests() => _records = new FileRootChangeStore(_root);

  public void Dispose() {
    if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
  }

  private LdPlayerRootControl Build() => new(_console, _records, _locator, _shells, NullLogger<LdPlayerRootControl>.Instance,
    TimeProvider.System, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(1));

  private sealed class FakeConsole : IRootConsole {
    public bool IsAvailable { get; set; } = true;
    public Dictionary<int, bool?> Modes { get; } = [];
    public HashSet<int> Running { get; } = [0, 1, 2];
    public bool ModifyFails { get; set; }
    public List<string> Calls { get; } = [];
    public Func<string>? RecordAtModify { get; set; }
    public string? RecordSeen { get; private set; }

    public bool? ReadRootMode(int index) => Modes.TryGetValue(index, out var v) ? v : null;

    public string SerialOf(int index) => "emulator-" + (5554 + (2 * index)).ToString(System.Globalization.CultureInfo.InvariantCulture);

    public Task<bool> QuitAsync(int index, CancellationToken ct) {
      Calls.Add("quit " + index);
      Running.Remove(index);
      return Task.FromResult(true);
    }

    public Task<bool> IsRunningAsync(int index, CancellationToken ct) => Task.FromResult(Running.Contains(index));

    public Task<bool> ModifyRootAsync(int index, bool on, CancellationToken ct) {
      Calls.Add("modify " + index + " " + on);
      RecordSeen = RecordAtModify?.Invoke();
      if (ModifyFails) return Task.FromResult(false);
      Modes[index] = on;
      return Task.FromResult(true);
    }
  }

  [Fact]
  public async Task GetStateGivesAvailableWhenSuIsFound() {
    var shell = _shells.Get("emulator-5554");
    shell.Su = true;
    var state = await Build().GetStateAsync(0, shell, CancellationToken.None);
    state.SuAvailable.Should().BeTrue();
    state.CanChange.Should().BeFalse();
  }

  [Fact]
  public async Task AnUnreadableConfigOrASerialOnlyGivesNoChange() {
    var shell = _shells.Get("emulator-5554");
    shell.Su = false;
    (await Build().GetStateAsync(0, shell, CancellationToken.None)).CanChange.Should().BeFalse("the old value is not known");
    _console.Modes[0] = false;
    (await Build().GetStateAsync(null, shell, CancellationToken.None)).CanChange.Should().BeFalse("the index is not known");
    (await Build().GetStateAsync(0, shell, CancellationToken.None)).CanChange.Should().BeTrue();
  }

  [Fact]
  public async Task EnableWritesTheRecordBeforeTheChangeAndRestartsTheInstance() {
    _console.Modes[1] = false;
    _console.RecordAtModify = () => string.Join(",", _records.List().Select(r => r.InstanceIndex));
    _shells.Get("emulator-5556").Su = true;

    var error = await Build().EnableAsync(1, "Exo", "emulator-5556", "job-1", CancellationToken.None);

    error.Should().BeNull();
    _console.RecordSeen.Should().Be("1");
    _console.Calls.Should().Equal("quit 1", "modify 1 True");
    _locator.Started.Should().Equal(1);
    _records.List().Should().ContainSingle().Which.JobId.Should().Be("job-1");
  }

  [Fact]
  public async Task RestoreRemovesTheRecordOnlyAfterTheInstanceRuns() {
    _console.Modes[1] = true;
    _records.Add(new RootChangeRecord { InstanceIndex = 1, JobId = "j" });

    (await Build().RestoreAsync(1, "emulator-5556", CancellationToken.None)).Should().BeNull();

    _console.Calls.Should().Equal("quit 1", "modify 1 False");
    _locator.Started.Should().Equal(1);
    _records.List().Should().BeEmpty();
  }

  [Fact]
  public async Task AFailedModifyGivesTheErrorCodes() {
    _console.ModifyFails = true;
    (await Build().EnableAsync(1, "Exo", "emulator-5556", "j", CancellationToken.None)).Should().Be(AccountErrorCodes.RootChangeFailed);
    _records.List().Should().BeEmpty();

    _records.Add(new RootChangeRecord { InstanceIndex = 1, JobId = "j" });
    (await Build().RestoreAsync(1, "emulator-5556", CancellationToken.None)).Should().Be(AccountErrorCodes.RootResetFailed);
    _records.List().Should().ContainSingle("a failed reset keeps the record");
  }

  [Fact]
  public async Task RecoverSetsBackEachRecord() {
    _records.Add(new RootChangeRecord { InstanceIndex = 1, JobId = "a" });
    _records.Add(new RootChangeRecord { InstanceIndex = 2, JobId = "b" });
    _console.Running.Remove(2);

    (await Build().RecoverAsync(CancellationToken.None)).Should().Be(2);

    _console.Modes[1].Should().BeFalse();
    _console.Modes[2].Should().BeFalse();
    _records.List().Should().BeEmpty();
  }
}

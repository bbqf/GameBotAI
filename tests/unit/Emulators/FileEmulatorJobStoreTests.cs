using FluentAssertions;
using GameBot.Domain.Emulators;
using Xunit;

namespace GameBot.UnitTests.Emulators;

public sealed class FileEmulatorJobStoreTests : IDisposable {
  private readonly string _root = Path.Combine(Path.GetTempPath(), "gb-ejobs-" + Guid.NewGuid().ToString("N"));
  private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

  public void Dispose() {
    if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
  }

  private static EmulatorJob Job(int n, string state = EmulatorJobStates.Done) => new() {
    Id = n.ToString("x32", System.Globalization.CultureInfo.InvariantCulture),
    Kind = EmulatorJobKinds.Create,
    InstanceName = "Farm-" + n,
    State = state,
    RequestedAtUtc = T0.AddMinutes(n)
  };

  [Fact]
  public void AddUpdateFindAndListNewestFirst() {
    var store = new FileEmulatorJobStore(_root);
    store.Save(Job(1));
    store.Save(Job(2));
    store.Save(Job(1) with { State = EmulatorJobStates.Failed });
    store.Find(Job(1).Id)!.State.Should().Be(EmulatorJobStates.Failed);
    store.List(10).Select(j => j.InstanceName).Should().Equal("Farm-2", "Farm-1");
    store.Find("nothing").Should().BeNull();
    new FileEmulatorJobStore(_root).List(10).Should().HaveCount(2);
  }

  [Fact]
  public void TheStoreKeepsOnlyTheNewest100() {
    var store = new FileEmulatorJobStore(_root);
    for (var i = 1; i <= 105; i++) store.Save(Job(i));
    store.List(100).Should().HaveCount(100);
    store.Find(Job(1).Id).Should().BeNull();
    store.Find(Job(105).Id).Should().NotBeNull();
  }

  [Fact]
  public void FindUnfinishedGivesWaitingAndRunningJobs() {
    var store = new FileEmulatorJobStore(_root);
    store.Save(Job(1, EmulatorJobStates.Waiting));
    store.Save(Job(2, EmulatorJobStates.Running));
    store.Save(Job(3, EmulatorJobStates.Done));
    store.Save(Job(4, EmulatorJobStates.Failed));
    store.FindUnfinished().Select(j => j.State).Should().Equal(EmulatorJobStates.Waiting, EmulatorJobStates.Running);
  }
}

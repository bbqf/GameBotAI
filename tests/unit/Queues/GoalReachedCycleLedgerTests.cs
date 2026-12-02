using System;
using System.Linq;
using FluentAssertions;
using GameBot.Service.Services.QueueExecution;
using Xunit;

namespace GameBot.UnitTests.Queues;

/// <summary>Feature 214: the cycle ledger marks an entry that ended with a goal.</summary>
public sealed class GoalReachedCycleLedgerTests {
  private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

  [Fact]
  public void ANoteThenAnEntryGivesAGoalEntry() {
    var ledger = new QueueCycleLedger();
    ledger.EnsureOpen(Now);

    ledger.NoteGoalReached("s1");
    ledger.RecordEntry("s1", true);
    ledger.CompleteOpen(Now);

    var entry = ledger.SnapshotCycles(1).Single().Entries.Single();
    entry.GoalReached.Should().BeTrue();
    entry.Succeeded.Should().BeTrue();
  }

  [Fact]
  public void ANoteForAnotherIdIsNotUsedAndIsCleared() {
    var ledger = new QueueCycleLedger();
    ledger.EnsureOpen(Now);

    ledger.NoteGoalReached("other");
    ledger.RecordEntry("s1", true);
    ledger.RecordEntry("other", true);
    ledger.CompleteOpen(Now);

    ledger.SnapshotCycles(1).Single().Entries.Should().OnlyContain(e => !e.GoalReached);
  }

  [Fact]
  public void ACycleWithGoalEntriesAndNoFailureIsASuccessAndResetsTheFailureCount() {
    var ledger = new QueueCycleLedger();
    ledger.EnsureOpen(Now);
    ledger.RecordEntry("s0", false);
    ledger.CompleteOpen(Now);
    ledger.SnapshotHealth().ConsecutiveFailedCycles.Should().Be(1);

    ledger.EnsureOpen(Now);
    ledger.NoteGoalReached("s1");
    ledger.RecordEntry("s1", true);
    ledger.CompleteOpen(Now);

    ledger.SnapshotCycles(1).Single().Succeeded.Should().BeTrue();
    ledger.SnapshotHealth().ConsecutiveFailedCycles.Should().Be(0);
  }
}

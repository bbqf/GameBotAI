using System;
using System.Threading;
using FluentAssertions;
using GameBot.Service.Services.QueueExecution;
using Xunit;

// Test-code analyzer relaxations (permitted by the constitution for test code).
#pragma warning disable CA2007, CA2000

namespace GameBot.UnitTests.Queues;

/// <summary>Feature 240: the idle close register of the run handle.</summary>
public sealed class QueueRunHandleIdleCloseTests {
  private static readonly DateTimeOffset Start = new(2026, 10, 30, 12, 0, 0, TimeSpan.Zero);
  private static readonly TimeSpan Gap = TimeSpan.FromMinutes(30);

  private static QueueRunHandle NewHandle() => new() { QueueId = "q1", Cts = new CancellationTokenSource() };

  [Fact]
  public void AHandleStartsWithNoIdleClose() {
    var handle = NewHandle();

    handle.IsEmulatorIdleClosed.Should().BeFalse();
    handle.IdleClosedAt.Should().BeNull();
    handle.IdleCloseGap.Should().BeNull();
    handle.NextIdleStartAt.Should().BeNull();
    handle.IdleStartAlertSent.Should().BeFalse();
  }

  [Fact]
  public void EnterIdleCloseSetsTheTimeAndTheGapAndClearsTheOtherMembers() {
    var handle = NewHandle();
    handle.EnterIdleClose(Start, Gap);
    handle.ScheduleNextIdleStart(Start.AddMinutes(10));
    handle.TryClaimIdleStartAlert();

    handle.EnterIdleClose(Start.AddHours(1), TimeSpan.FromMinutes(45));

    handle.IsEmulatorIdleClosed.Should().BeTrue();
    handle.IdleClosedAt.Should().Be(Start.AddHours(1));
    handle.IdleCloseGap.Should().Be(TimeSpan.FromMinutes(45));
    handle.NextIdleStartAt.Should().BeNull();
    handle.IdleStartAlertSent.Should().BeFalse();
  }

  [Fact]
  public void ClearIdleCloseClearsAllMembers() {
    var handle = NewHandle();
    handle.EnterIdleClose(Start, Gap);
    handle.ScheduleNextIdleStart(Start.AddMinutes(10));
    handle.TryClaimIdleStartAlert();

    handle.ClearIdleClose();

    handle.IsEmulatorIdleClosed.Should().BeFalse();
    handle.IdleClosedAt.Should().BeNull();
    handle.IdleCloseGap.Should().BeNull();
    handle.NextIdleStartAt.Should().BeNull();
    handle.IdleStartAlertSent.Should().BeFalse();
  }

  [Fact]
  public void TryClaimIdleStartAlertGivesTrueOneTimeForEachIdleClose() {
    var handle = NewHandle();
    handle.EnterIdleClose(Start, Gap);

    handle.TryClaimIdleStartAlert().Should().BeTrue();
    handle.TryClaimIdleStartAlert().Should().BeFalse();
    handle.IdleStartAlertSent.Should().BeTrue();

    handle.EnterIdleClose(Start.AddHours(1), Gap);
    handle.TryClaimIdleStartAlert().Should().BeTrue();
  }

  [Fact]
  public void ClearIdlePauseDoesNotClearTheMark() {
    var handle = NewHandle();
    handle.EnterIdlePause(Start.AddMinutes(30), Start);
    handle.EnterIdleClose(Start, Gap);

    handle.ClearIdlePause();

    handle.IsEmulatorIdleClosed.Should().BeTrue();
    handle.IdleClosedAt.Should().Be(Start);
  }
}

using System;
using System.Collections.Generic;
using System.Threading;
using FluentAssertions;
using GameBot.Domain.Commands.SelfReschedule;
using GameBot.Service.Services.QueueExecution;
using Xunit;

namespace GameBot.UnitTests.Queues;

/// <summary>The marker of the firing group and the cancel mark read (feature 239).</summary>
public sealed class QueueFiringMarkerTests {
  private static QueueRunHandle NewHandle() => new() { QueueId = "q1", Cts = new CancellationTokenSource() };

  [Fact]
  public void StateChangesFromPreparingToRunningToDoneToNone() {
    var handle = NewHandle();
    handle.BeginFiring(new QueueFiring(QueueLoopStep.SelfTimer, "A"));
    handle.Firing!.State.Should().Be(QueueFiringState.Preparing);

    handle.MarkFiringRunning();
    handle.Firing!.State.Should().Be(QueueFiringState.Running);

    handle.CompleteFiring();
    handle.Firing!.State.Should().Be(QueueFiringState.Done);

    handle.ClearFiring();
    handle.Firing.Should().BeNull();
  }

  [Fact]
  public void CallsWithNoMarkerDoNothing() {
    var handle = NewHandle();
    handle.MarkFiringRunning();
    handle.CompleteFiring();
    handle.ClearFiring();
    handle.Firing.Should().BeNull();
  }

  [Fact]
  public void NoCallRaisesChanged() {
    var handle = NewHandle();
    var raised = 0;
    handle.Changed += () => raised++;

    handle.BeginFiring(new QueueFiring(QueueLoopStep.OncePerRun, "A"));
    handle.MarkFiringRunning();
    handle.CompleteFiring();
    handle.ClearFiring();

    raised.Should().Be(0);
  }

  [Fact]
  public void CancelMarkOfAnInFlightBookingCanBeRead() {
    var handle = NewHandle();
    var entry = new SelfRescheduleEntry("id1", "A", SelfRescheduleOption.OncePerRun, null);
    handle.BeginOncePerRunDrain(new List<SelfRescheduleEntry> { entry });
    handle.RemovePendingBookings("A");

    handle.IsInFlightCancelled("id1").Should().BeTrue();
    handle.IsInFlightCancelled("id2").Should().BeFalse();

    handle.EndOncePerRunDrain();
    handle.IsInFlightCancelled("id1").Should().BeFalse();
  }
}

using System;
using System.Threading;
using FluentAssertions;
using GameBot.Service.Services.QueueExecution;
using Xunit;

#pragma warning disable CA2000

namespace GameBot.UnitTests.Queues;

// Feature 217: the register of the automatic apply on the run handle.
public sealed class QueueRunHandleAutoApplyTests {
  private static readonly DateTimeOffset T0 = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

  private static QueueRunHandle NewHandle() => new() { QueueId = "q1", Cts = new CancellationTokenSource() };

  [Fact]
  public void ARequestSetsTheFlagAndKeepsTheFirstTime() {
    using var cts = new CancellationTokenSource();
    var handle = new QueueRunHandle { QueueId = "q1", Cts = cts };

    handle.RequestAutoApply(T0);
    handle.RequestAutoApply(T0.AddMinutes(1));

    handle.AutoApplyRequested.Should().BeTrue();
    handle.AutoApplyRequestedAt.Should().Be(T0);
  }

  [Fact]
  public void TakeReturnsTrueOneTimeAndClearsTheFlag() {
    var handle = NewHandle();
    handle.RequestAutoApply(T0);

    handle.TakeAutoApplyRequest().Should().BeTrue();
    handle.TakeAutoApplyRequest().Should().BeFalse();
    handle.AutoApplyRequested.Should().BeFalse();
    handle.AutoApplyRequestedAt.Should().BeNull();
  }

  [Fact]
  public void PutBackSetsTheFlagAgain() {
    var handle = NewHandle();
    handle.RequestAutoApply(T0);
    handle.TakeAutoApplyRequest();

    handle.PutBackAutoApplyRequest(T0.AddSeconds(5));

    handle.AutoApplyRequested.Should().BeTrue();
  }

  [Fact]
  public void TheLastResultIsNullAtFirstAndKeepsTheLastRecord() {
    var handle = NewHandle();
    handle.LastAutoApply.Should().BeNull();

    handle.RecordAutoApply(new AutoApplyResult(T0, AutoApplyState.NothingToApply, 0, Array.Empty<string>()));
    handle.RecordAutoApply(new AutoApplyResult(T0.AddMinutes(1), AutoApplyState.Applied, 2, Array.Empty<string>()));

    handle.LastAutoApply!.State.Should().Be(AutoApplyState.Applied);
    handle.LastAutoApply.AppliedCount.Should().Be(2);
  }
}

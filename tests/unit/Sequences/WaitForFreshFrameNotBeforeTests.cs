using System;
using System.Drawing;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Sessions;
using GameBot.Service.Services.SequenceExecution;
using GameBot.UnitTests.Queues;
using Xunit;

#pragma warning disable CA2007

namespace GameBot.UnitTests.Sequences;

/// <summary>
/// Feature 223: the wait of the service frame gate also waits while the frame was captured before the end
/// of the previous step. The total wait stays within the limit of the scope.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WaitForFreshFrameNotBeforeTests : IDisposable {
  private static readonly DateTimeOffset T0 = new(2026, 12, 6, 2, 16, 0, TimeSpan.Zero);
  private readonly Bitmap _bitmap = new(1, 1);

  public void Dispose() => _bitmap.Dispose();

  private CachedFrame Frame(string id, double offsetMs) =>
    new(new byte[] { 1 }, _bitmap, T0.AddMilliseconds(offsetMs), 1, 1) { FrameId = id };

  [Fact]
  public async Task AFrameFromBeforeNotBeforeIsReplacedByANewerFrame() {
    var clock = new FakeTimeProvider(T0);
    var scope = new FrameReadScope(5000, clock);
    scope.MarkStepEnded();
    var calls = 0;

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        calls++;
        if (calls == 1) return Frame("old", -200);
        clock.Advance(TimeSpan.FromMilliseconds(100));
        return Frame("new", 50);
      },
      scope,
      50,
      CancellationToken.None);

    ready.Should().BeTrue();
    calls.Should().Be(2);
  }

  [Fact]
  public async Task AFrameFromBeforeNotBeforeThatNeverChangesFailsAtTheLimit() {
    var clock = new FakeTimeProvider(T0);
    var scope = new FrameReadScope(1000, clock);
    scope.MarkStepEnded();

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(
      () => {
        clock.Advance(TimeSpan.FromMilliseconds(400));
        return Frame("old", -100);
      },
      scope,
      50,
      CancellationToken.None);

    ready.Should().BeFalse();
    scope.LastRead!.FrameId.Should().Be("old");
    scope.IsBeforeNotBefore(scope.LastRead).Should().BeTrue();
    scope.LastRead.CapturedAt.Should().BeBefore(scope.NotBefore!.Value);
  }

  [Fact]
  public async Task NoFrameIsReadyAsBefore() {
    var scope = new FrameReadScope(1000, new FakeTimeProvider(T0));
    scope.MarkStepEnded();

    var ready = await SequenceExecutionService.WaitForFreshFrameAsync(() => null, scope, 50, CancellationToken.None);

    ready.Should().BeTrue();
  }
}

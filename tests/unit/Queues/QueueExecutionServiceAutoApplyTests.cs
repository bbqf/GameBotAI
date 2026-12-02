using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.QueueTemplates;
using GameBot.Service.Services.QueueExecution;
using Xunit;

#pragma warning disable CA2007, CA1861, CA1859, CA2000

namespace GameBot.UnitTests.Queues;

// Feature 217: a template save applies to the running queue at the next safe point, with no operator pause.
public sealed partial class QueueExecutionServiceTests {
  private static void KnowSequences(Harness h, params string[] ids) {
    foreach (var id in ids) h.SequenceRepository!.SetWatchdog(id, null);
  }

  private static async Task ReplaceTemplateAsync(Harness h, string queueId, params QueueTemplateEntry[] entries) {
    var template = new QueueTemplate { Id = "tpl-" + queueId, Name = "T-" + queueId };
    foreach (var e in entries) template.Entries.Add(e);
    h.Templates.Add(template);
    await h.AutoApply!.RequestForTemplateAsync(template.Id);
  }

  private static async Task<(QueueRunHandle Handle, TaskCompletionSource ReleaseA)> BlockOnFirstAsync(Harness h) {
    var aStarted = new TaskCompletionSource();
    var releaseA = new TaskCompletionSource();
    var firstRun = true;
    h.Sequences.Handler = async (id, ct) => {
      if (id == "A" && firstRun) {
        firstRun = false;
        aStarted.TrySetResult();
        await releaseA.Task.WaitAsync(ct);
      }
      return FakeSequenceExecution.Success(id);
    };
    await h.Service.StartAsync("q1");
    await aStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
    return (await WaitForHandleAsync(h, "q1"), releaseA);
  }

  [Fact]
  public async Task ASaveWhileASequenceRunsAppliesAtTheNextGateWithNoPause() {
    var h = new Harness(autoApply: true);
    KnowSequences(h, "A", "B", "D");
    AddQueueWithEntries(h, "q1", new[] { WithId(OncePerRun("A"), "1"), WithId(OncePerRun("B"), "2") });
    var (handle, releaseA) = await BlockOnFirstAsync(h);

    await ReplaceTemplateAsync(h, "q1", WithId(OncePerRun("A"), "1"), WithId(OncePerRun("D"), "4"), WithId(OncePerRun("B"), "2"));
    handle.AutoApplyRequested.Should().BeTrue("the sequence still runs");
    handle.OperatorPause.Should().Be(OperatorPauseState.None);
    releaseA.TrySetResult();
    await WaitUntilStoppedAsync(h.Service, "q1");

    h.Sequences.Executed.Should().Equal("A", "D", "B");
    handle.OperatorPause.Should().Be(OperatorPauseState.None);
    handle.LastAutoApply!.State.Should().Be(AutoApplyState.Applied);
    handle.LastAutoApply.AppliedCount.Should().Be(1);
  }

  [Fact]
  public async Task ManySavesBeforeTheGateGiveOneApplyWithTheNewestTemplate() {
    var h = new Harness(autoApply: true);
    KnowSequences(h, "A", "B", "D", "E");
    AddQueueWithEntries(h, "q1", new[] { WithId(OncePerRun("A"), "1"), WithId(OncePerRun("B"), "2") });
    var (handle, releaseA) = await BlockOnFirstAsync(h);
    var firstSeen = handle.AutoApplyRequestedAt;

    await ReplaceTemplateAsync(h, "q1", WithId(OncePerRun("A"), "1"), WithId(OncePerRun("D"), "4"), WithId(OncePerRun("B"), "2"));
    await ReplaceTemplateAsync(h, "q1", WithId(OncePerRun("A"), "1"), WithId(OncePerRun("E"), "5"), WithId(OncePerRun("B"), "2"));
    handle.AutoApplyRequestedAt.Should().NotBeNull();
    releaseA.TrySetResult();
    await WaitUntilStoppedAsync(h.Service, "q1");

    firstSeen.Should().BeNull();
    h.Sequences.Executed.Should().Equal("A", "E", "B");
    handle.LastAutoApply!.AppliedCount.Should().Be(1);
  }

  [Fact]
  public async Task ASaveWhileTheOperatorPausedAppliesAtOnceAndTheQueueStaysPaused() {
    var h = new Harness(autoApply: true);
    KnowSequences(h, "A", "B", "D");
    AddQueueWithEntries(h, "q1", new[] { WithId(OncePerRun("A"), "1"), WithId(OncePerRun("B"), "2") });
    var (handle, _) = await PauseAfterFirstAsync(h);

    await ReplaceTemplateAsync(h, "q1", WithId(OncePerRun("A"), "1"), WithId(OncePerRun("D"), "4"), WithId(OncePerRun("B"), "2"));

    handle.AutoApplyRequested.Should().BeFalse();
    handle.LastAutoApply!.State.Should().Be(AutoApplyState.Applied);
    handle.OperatorPause.Should().Be(OperatorPauseState.Paused);
    handle.Schedule!.Plan.Version.Should().Be(1);
    handle.ReleaseOperatorPause();
    await WaitUntilStoppedAsync(h.Service, "q1");
    h.Sequences.Executed.Should().Equal("A", "D", "B");
  }

  [Fact]
  public async Task APauseRequestAfterASaveAppliesFirstAndTheManualReviewHasNothingLeft() {
    var h = new Harness(autoApply: true);
    KnowSequences(h, "A", "B", "D");
    AddQueueWithEntries(h, "q1", new[] { WithId(OncePerRun("A"), "1"), WithId(OncePerRun("B"), "2") });
    var (handle, releaseA) = await BlockOnFirstAsync(h);
    await ReplaceTemplateAsync(h, "q1", WithId(OncePerRun("A"), "1"), WithId(OncePerRun("D"), "4"), WithId(OncePerRun("B"), "2"));

    handle.RequestOperatorPause(DateTimeOffset.UtcNow);
    releaseA.TrySetResult();
    await WaitForAsync(() => handle.OperatorPause == OperatorPauseState.Paused);

    handle.LastAutoApply!.State.Should().Be(AutoApplyState.Applied);
    var stored = await h.Templates.GetAsync("tpl-q1");
    var diff = QueueTemplateDiff.Compute(handle.Schedule!.Plan, stored!, new System.Collections.Generic.Dictionary<string, string>());
    diff.Differences.Should().BeEmpty();
    handle.ReleaseOperatorPause();
    await WaitUntilStoppedAsync(h.Service, "q1");
  }

  [Fact]
  public async Task ATemplateThatNeedsAnUpgradeIsNotApplied() {
    var h = new Harness(autoApply: true);
    KnowSequences(h, "A", "B", "D");
    AddQueueWithEntries(h, "q1", new[] { OncePerRun("A"), OncePerRun("B") });
    var (handle, releaseA) = await BlockOnFirstAsync(h);

    await ReplaceTemplateAsync(h, "q1", OncePerRun("A"), OncePerRun("D"), OncePerRun("B"));
    releaseA.TrySetResult();
    await WaitUntilStoppedAsync(h.Service, "q1");

    handle.LastAutoApply!.State.Should().Be(AutoApplyState.NeedsUpgrade);
    h.Sequences.Executed.Should().Equal("A", "B");
  }

  [Fact]
  public async Task AnEntryWithAMissingSequenceFailsTheApplyAndLeavesTheQueueAsItWas() {
    var h = new Harness(autoApply: true);
    KnowSequences(h, "A", "B");
    AddQueueWithEntries(h, "q1", new[] { WithId(OncePerRun("A"), "1"), WithId(OncePerRun("B"), "2") });
    var (handle, releaseA) = await BlockOnFirstAsync(h);

    await ReplaceTemplateAsync(h, "q1", WithId(OncePerRun("A"), "1"), WithId(OncePerRun("GONE"), "4"), WithId(OncePerRun("B"), "2"));
    releaseA.TrySetResult();
    await WaitUntilStoppedAsync(h.Service, "q1");

    handle.LastAutoApply!.State.Should().Be(AutoApplyState.Failed);
    handle.LastAutoApply.Errors.Should().ContainSingle().Which.Should().Contain("GONE");
    h.Sequences.Executed.Should().Equal("A", "B");
    handle.Schedule!.Plan.Version.Should().Be(0);
  }

  [Fact]
  public async Task AQueueThatIsNotRunningOrUsesAnotherTemplateGetsNoRequest() {
    var h = new Harness(autoApply: true);
    KnowSequences(h, "A");
    AddQueueWithEntries(h, "q1", new[] { WithId(OncePerRun("A"), "1") });

    await h.AutoApply!.RequestForTemplateAsync("tpl-q1");
    await h.AutoApply.RequestForTemplateAsync("other");

    h.Registry.TryGet("q1", out _).Should().BeFalse();
  }

  [Fact]
  public async Task ASaveDuringAnIdleHoldEndsTheHoldAndAppliesWithinSeconds() {
    var clock = new FakeTimeProvider(FakeStart);
    var h = new Harness(clock, autoApply: true);
    KnowSequences(h, "A", "T", "D");
    AddQueueWithEntries(h, "q1", new[] { WithId(OncePerRun("A"), "1"), WithId(RelativeTimer("T", TimeSpan.FromMinutes(10)), "2") }, pauseWhenIdle: true, idleThresholdSeconds: 30);

    await h.Service.StartAsync("q1");
    await WaitForAsync(() => h.Sessions.HomeCount >= 1, 10000);
    var handle = await WaitForHandleAsync(h, "q1");
    handle.IsIdlePaused.Should().BeTrue();

    await ReplaceTemplateAsync(h, "q1", WithId(OncePerRun("A"), "1"), WithId(RelativeTimer("T", TimeSpan.FromMinutes(10)), "2"), WithId(OncePerRun("D"), "4"));
    for (var i = 0; i < 50 && handle.LastAutoApply is null; i++) {
      clock.Advance(TimeSpan.FromMilliseconds(300));
      await Task.Delay(20);
    }

    handle.LastAutoApply.Should().NotBeNull("the hold ends at the next 250 ms poll");
    handle.LastAutoApply!.State.Should().Be(AutoApplyState.Applied);
    handle.OperatorPause.Should().Be(OperatorPauseState.None);
    handle.Schedule!.Plan.Version.Should().Be(1);
    clock.Advance(TimeSpan.FromMinutes(11));
    await WaitUntilStoppedAsync(h.Service, "q1", 10000);
  }
}

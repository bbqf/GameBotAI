using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Alerts;
using GameBot.Domain.Commands;
using GameBot.Domain.Commands.Notify;
using GameBot.Domain.Notifications;
using GameBot.Service.Services.Notifications;
using Xunit;

#pragma warning disable CA2007, CA1861, CA1707, CA2000

namespace GameBot.UnitTests.Notifications;

/// <summary>Feature 215: the record points and the record rules of the notification worker.</summary>
public sealed class QueueNotificationWorkerAlertEventTests {
  private const NotificationRunStatus Fail = NotificationRunStatus.Failure;
  private const NotificationRunStatus Ok = NotificationRunStatus.Success;

  private static QueueAlert Alert(QueueAlertKind kind, string? reason = null, int attempts = 0) =>
    new("q1", kind, reason, DateTimeOffset.Now, attempts);

  private static TextSend Text(string text, string scope = "q1") =>
    new(text, scope, "s1", new TaskCompletionSource<TextSendOutcome>(TaskCreationOptions.RunContinuationsAsynchronously));

  [Fact]
  public async Task AllRunStatusesAreRecordedWithTheNames() {
    await using var h = new NotificationHarness(NotificationLevel.SuccessAndFailure, targetCount: 0);

    await h.HandleAsync(Ok);
    await h.HandleAsync(Fail);
    await h.HandleAsync(Ok);
    await h.HandleAsync(NotificationRunStatus.Cancelled);

    var events = h.AlertEvents.Events;
    events.Select(e => e.Status).Should().Equal("success", "failure", "recovered", "cancelled");
    events.Should().OnlyContain(e => e.Kind == AlertEventKinds.Run && e.QueueId == "q1" && e.QueueName == "Farm-1"
      && e.SequenceId == "s1" && e.SequenceName == "PNS.Collect" && e.Text == null);
    events.Select(e => e.Id).Distinct().Should().HaveCount(4);
  }

  [Fact]
  public async Task GoalReachedHasTheMessageInTheText() {
    await using var h = new NotificationHarness(NotificationLevel.Failure, targetCount: 0);
    var job = new QueueNotificationJob("q1", "s1", NotificationRunStatus.GoalReached, DateTimeOffset.Now, "Level 40 reached");

    await h.Worker.HandleAsync(NotificationWork.ForJob(job));

    var e = h.AlertEvents.Events.Should().ContainSingle().Subject;
    e.Status.Should().Be("goalReached");
    e.Text.Should().Be("Level 40 reached");
  }

  [Fact]
  public async Task LevelNoneIsNotRecorded() {
    await using var h = new NotificationHarness(NotificationLevel.None, targetCount: 0);

    await h.HandleAsync(Fail);

    h.AlertEvents.Events.Should().BeEmpty();
  }

  [Fact]
  public async Task PlainSuccessWithTheExcludeOptionIsNotRecorded() {
    await using var h = new NotificationHarness(NotificationLevel.SuccessAndFailure, targetCount: 0);
    await h.Sequences.CreateAsync(new CommandSequence { Id = "s1", Name = "PNS.Collect", ExcludeFromSuccessNotifications = true });

    await h.HandleAsync(Ok);

    h.AlertEvents.Events.Should().BeEmpty();
  }

  [Fact]
  public async Task PlainSuccessAtLevelFailureIsNotRecorded() {
    await using var h = new NotificationHarness(NotificationLevel.Failure, targetCount: 0);

    await h.HandleAsync(Ok);

    h.AlertEvents.Events.Should().BeEmpty();
  }

  [Fact]
  public async Task ARepeatedFailureIsNotRecorded() {
    await using var h = new NotificationHarness(NotificationLevel.Failure, targetCount: 0);

    await h.HandleAsync(Fail);
    await h.HandleAsync(Fail);

    h.AlertEvents.Events.Should().ContainSingle();
  }

  [Fact]
  public async Task AFailureAfterAnotherRecordedMessageIsRecorded() {
    await using var h = new NotificationHarness(NotificationLevel.Failure, targetCount: 0);

    await h.HandleAsync(Fail);
    await h.HandleAsync(NotificationRunStatus.Cancelled);
    await h.HandleAsync(Fail);

    h.AlertEvents.Events.Select(e => e.Status).Should().Equal("failure", "cancelled", "failure");
  }

  [Fact]
  public async Task ANotifyTextDoesNotChangeTheLastRecordedMessage() {
    await using var h = new NotificationHarness(NotificationLevel.Failure, targetCount: 0);

    await h.HandleAsync(Fail);
    await h.Worker.HandleAsync(NotificationWork.ForText(Text("Hello")));
    await h.HandleAsync(Fail);

    h.AlertEvents.Events.Select(e => e.Status).Should().Equal("failure", "message");
  }

  [Fact]
  public async Task AJobThatTheSendCapDropsIsNotRecorded() {
    await using var h = new NotificationHarness(NotificationLevel.Failure, new NotificationDispatchLimits { MaxParallelSends = 0 }, targetCount: 1);

    await h.HandleAsync(Fail);

    h.AlertEvents.Events.Should().BeEmpty();
    h.Channel.Calls.Should().Be(0);
  }

  [Fact]
  public async Task ARunMessageIsRecordedWhenTheTargetListCannotBeRead() {
    var h = Build(out var events);

    await h.Worker.HandleAsync(NotificationWork.ForJob(NotificationHarness.Job(Fail)));

    events.Events.Should().ContainSingle().Which.Status.Should().Be("failure");
    h.Worker.Dispose();
  }

  [Fact]
  public async Task NotLiveWithAReasonIsRecordedWithNoSequence() {
    await using var h = new NotificationHarness(targetCount: 0);

    await h.Worker.HandleAsync(NotificationWork.ForAlert(Alert(QueueAlertKind.NotLive, "no ping")));

    var e = h.AlertEvents.Events.Should().ContainSingle().Subject;
    e.Kind.Should().Be(AlertEventKinds.Device);
    e.Status.Should().Be("notLive");
    e.Text.Should().Be("no ping");
    e.QueueId.Should().Be("q1");
    e.QueueName.Should().Be("Farm-1");
    e.SequenceId.Should().BeNull();
    e.SequenceName.Should().BeNull();
  }

  [Fact]
  public async Task NotLiveWithNoReasonHasTheTextUnknown() {
    await using var h = new NotificationHarness(targetCount: 0);

    await h.Worker.HandleAsync(NotificationWork.ForAlert(Alert(QueueAlertKind.NotLive)));

    h.AlertEvents.Events.Single().Text.Should().Be("unknown");
  }

  [Fact]
  public async Task LiveAgainAndRecoveryFailedAreRecorded() {
    await using var h = new NotificationHarness(targetCount: 0);

    await h.Worker.HandleAsync(NotificationWork.ForAlert(Alert(QueueAlertKind.LiveAgain)));
    await h.Worker.HandleAsync(NotificationWork.ForAlert(Alert(QueueAlertKind.RecoveryFailed, attempts: 3)));

    var events = h.AlertEvents.Events;
    events[0].Status.Should().Be("liveAgain");
    events[0].Text.Should().BeNull();
    events[1].Status.Should().Be("recoveryFailed");
    events[1].Text.Should().Be("after 3 attempts");
  }

  [Fact]
  public async Task ARepeatedFailureAfterADeviceAlertIsRecorded() {
    await using var h = new NotificationHarness(NotificationLevel.Failure, targetCount: 0);

    await h.HandleAsync(Fail);
    await h.Worker.HandleAsync(NotificationWork.ForAlert(Alert(QueueAlertKind.LiveAgain)));
    await h.HandleAsync(Fail);

    h.AlertEvents.Events.Select(e => e.Status).Should().Equal("failure", "liveAgain", "failure");
  }

  [Fact]
  public async Task ANotifyTextIsRecordedWithTheAuthorText() {
    await using var h = new NotificationHarness(targetCount: 0);

    await h.Worker.HandleAsync(NotificationWork.ForText(Text("Hello world")));

    var e = h.AlertEvents.Events.Should().ContainSingle().Subject;
    e.Kind.Should().Be(AlertEventKinds.Notify);
    e.Status.Should().Be("message");
    e.QueueId.Should().Be("q1");
    e.QueueName.Should().Be("Farm-1");
    e.SequenceId.Should().Be("s1");
    e.SequenceName.Should().Be("PNS.Collect");
    e.Text.Should().Be("Hello world");
  }

  [Fact]
  public async Task AnAdhocNotifyTextHasNoQueue() {
    await using var h = new NotificationHarness(targetCount: 0);

    await h.Worker.HandleAsync(NotificationWork.ForText(Text("Hello", NotifyPayload.AdhocScope)));

    var e = h.AlertEvents.Events.Should().ContainSingle().Subject;
    e.QueueId.Should().BeNull();
    e.QueueName.Should().BeNull();
    e.SequenceName.Should().Be("PNS.Collect");
  }

  [Fact]
  public async Task AFailedStoreAppendDoesNotStopTheSend() {
    await using var h = new NotificationHarness(NotificationLevel.Failure, targetCount: 1);
    h.AlertEvents.ThrowOnAppend = true;

    await h.HandleAsync(Fail);
    await NotificationHarness.WaitForAsync(() => h.Channel.Calls == 1);
    await h.Worker.HandleAsync(NotificationWork.ForAlert(Alert(QueueAlertKind.LiveAgain)));
    await h.Worker.HandleAsync(NotificationWork.ForText(Text("Hello")));
    await NotificationHarness.WaitForAsync(() => h.Channel.Calls == 3);

    h.Channel.Calls.Should().Be(3);
    h.WorkerLog.Lines.Count(l => l.Contains("could not be recorded", StringComparison.Ordinal)).Should().Be(3);
  }

  [Fact]
  public async Task TheEventAndTheTelegramMessageHaveTheSameData() {
    await using var h = new NotificationHarness(NotificationLevel.Failure, targetCount: 1);

    await h.RunAsync(Fail);

    h.AlertEvents.Events.Should().ContainSingle();
    h.Channel.Sent.Should().ContainSingle().Which.Text.Should().Be("Farm-1 : PNS.Collect : \U0001F534 failure");
  }

  private static NotificationHarnessLite Build(out FakeAlertEventStore events) {
    events = new FakeAlertEventStore();
    var queues = new MemoryQueueRepository();
    queues.Add(new GameBot.Domain.Queues.ExecutionQueue { Id = "q1", Name = "Farm-1", EmulatorSerial = "e", NotificationLevel = NotificationLevel.Failure });
    var sequences = new MemorySequenceRepository();
    sequences.Add("s1", "PNS.Collect");
    var dispatcher = new QueueNotificationDispatcher(new CapturingLogger<QueueNotificationDispatcher>());
    var worker = new QueueNotificationWorker(dispatcher, queues, sequences, new ThrowingTargetStore(), events,
      new INotificationChannel[] { new RecordingChannel() }, new CapturingLogger<QueueNotificationWorker>());
    return new NotificationHarnessLite(worker);
  }

  private sealed record NotificationHarnessLite(QueueNotificationWorker Worker);

  private sealed class ThrowingTargetStore : INotificationTargetStore {
    public IReadOnlyList<NotificationTarget> List() => throw new InvalidOperationException("read failed");

    public NotificationTarget? Find(string id) => null;

    public NotificationTarget Create(NotificationTarget target) => target;

    public NotificationTarget? Update(NotificationTarget target) => null;

    public bool Delete(string id) => false;
  }
}

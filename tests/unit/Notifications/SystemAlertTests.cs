using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Domain.Alerts;
using GameBot.Service.Services.Notifications;
using Xunit;

#pragma warning disable CA2007, CA2000

namespace GameBot.UnitTests.Notifications;

/// <summary>Feature 234 (FR-024): a system alert is recorded, has no queue, and goes to the enabled targets.</summary>
public sealed class SystemAlertTests {
  [Fact]
  public async Task ASystemAlertIsRecordedWithoutAQueueAndSentToTheTargets() {
    await using var h = new NotificationHarness(targetCount: 2);

    await h.Worker.HandleAsync(NotificationWork.ForSystemAlert(new SystemAlert(AlertEventKinds.Emulator, "Emulator Monday: the write failed.")));
    for (var i = 0; i < 200 && h.Channel.Calls < 2; i++) await Task.Delay(10);
    h.Channel.Calls.Should().Be(2);

    var e = h.AlertEvents.Events.Should().ContainSingle().Subject;
    e.Kind.Should().Be(AlertEventKinds.Emulator);
    e.Status.Should().Be("failure");
    e.QueueId.Should().BeNull();
    e.Text.Should().Be("Emulator Monday: the write failed.");
  }

  [Fact]
  public async Task ASystemAlertWithNoTargetOnlyRecordsTheEvent() {
    await using var h = new NotificationHarness(targetCount: 0);
    await h.Worker.HandleAsync(NotificationWork.ForSystemAlert(new SystemAlert(AlertEventKinds.Emulator, "x")));
    h.AlertEvents.Events.Should().HaveCount(1);
    h.Channel.Calls.Should().Be(0);
  }
}
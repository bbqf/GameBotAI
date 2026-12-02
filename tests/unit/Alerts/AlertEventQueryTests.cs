using FluentAssertions;
using GameBot.Domain.Alerts;
using Xunit;

namespace GameBot.UnitTests.Alerts;

public sealed class AlertEventQueryTests {
  private static readonly DateTimeOffset Start = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

  internal static AlertEvent Ev(int minute, string status = AlertEventStatuses.Success, string? queueName = "Farm A", string? queueId = "q1",
    string? sequenceName = "Daily", string? sequenceId = "s1", string? text = null) =>
    AlertEvent.Create(Start.AddMinutes(minute), AlertEventKinds.Run, status, queueId, queueName, sequenceId, sequenceName, text);

  internal static List<AlertEvent> Many(int count) {
    var list = new List<AlertEvent>();
    for (var i = 0; i < count; i++) list.Add(Ev(i));
    return list;
  }

  [Fact]
  public void DefaultOrderIsTimeNewestFirst() {
    var events = new List<AlertEvent> { Ev(1), Ev(2), Ev(3) };

    var page = AlertEventQuery.Run(events, new AlertEventQueryRequest());

    page.Items.Select(r => r.Event.Id).Should().Equal(events[2].Id, events[1].Id, events[0].Id);
    page.Total.Should().Be(3);
    page.Page.Should().Be(1);
    page.PageSize.Should().Be(25);
  }

  [Fact]
  public void LabelIsTheNameElseTheIdElseEmpty() {
    var events = new List<AlertEvent> {
      Ev(1, queueName: "Farm A", sequenceName: "Daily"),
      Ev(2, queueName: null, queueId: "q9", sequenceName: null, sequenceId: "s9"),
      Ev(3, queueName: null, queueId: null, sequenceName: null, sequenceId: null)
    };

    var rows = AlertEventQuery.Run(events, new AlertEventQueryRequest { SortDirection = "asc" }).Items;

    rows[0].QueueLabel.Should().Be("Farm A");
    rows[0].SequenceLabel.Should().Be("Daily");
    rows[1].QueueLabel.Should().Be("q9");
    rows[1].SequenceLabel.Should().Be("s9");
    rows[2].QueueLabel.Should().BeEmpty();
    rows[2].SequenceLabel.Should().BeEmpty();
  }

  [Theory]
  [InlineData(0, "2026-12-02 10:05:00")]
  [InlineData(60, "2026-12-02 11:05:00")]
  [InlineData(-300, "2026-12-02 05:05:00")]
  public void TimeTextUsesTheClientOffset(int offsetMinutes, string expected) {
    var events = new List<AlertEvent> { Ev(5) };

    var row = AlertEventQuery.Run(events, new AlertEventQueryRequest { TzOffsetMinutes = offsetMinutes }).Items.Single();

    row.TimeText.Should().Be(expected);
  }

  [Fact]
  public void RowHasTheStatusTextAndTheExtraText() {
    var events = new List<AlertEvent> { Ev(1, AlertEventStatuses.GoalReached, text: "Level 40"), Ev(2, AlertEventStatuses.Failure) };

    var rows = AlertEventQuery.Run(events, new AlertEventQueryRequest { SortDirection = "asc" }).Items;

    rows[0].StatusText.Should().Be("Goal reached");
    rows[0].Text.Should().Be("Level 40");
    rows[1].StatusText.Should().Be("Failure");
    rows[1].Text.Should().BeEmpty();
  }

  [Fact]
  public void SecondPageHasTheRestAndTheTotal() {
    var events = Many(30);

    var page = AlertEventQuery.Run(events, new AlertEventQueryRequest { Page = 2 });

    page.Items.Should().HaveCount(5);
    page.Total.Should().Be(30);
    page.Page.Should().Be(2);
    page.Items[0].Event.Id.Should().Be(events[4].Id);
  }

  [Fact]
  public void APageAfterTheLastPageIsEmptyWithTheCorrectTotal() {
    var page = AlertEventQuery.Run(Many(30), new AlertEventQueryRequest { Page = 9 });

    page.Items.Should().BeEmpty();
    page.Total.Should().Be(30);
  }
}

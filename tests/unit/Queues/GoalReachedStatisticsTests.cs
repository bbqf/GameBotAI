using System;
using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Queues;
using Xunit;

namespace GameBot.UnitTests.Queues;

/// <summary>Feature 214: the run statistics keep goal-reached runs apart from success and failure.</summary>
public sealed class GoalReachedStatisticsTests {
  private static readonly JsonSerializerOptions WebOptions = new(JsonSerializerDefaults.Web);

  private static readonly JsonSerializerOptions EnumOptions = CreateEnumOptions();

  private static JsonSerializerOptions CreateEnumOptions() {
    var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
    options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    return options;
  }

  private static readonly DateTimeOffset T0 = new(2026, 12, 2, 12, 0, 0, TimeSpan.FromHours(1));

  private static SequenceRunRecord Record(int minute, SequenceRunStatus status, string? message = null) =>
    new() { StartedAt = T0.AddMinutes(minute), EndedAt = T0.AddMinutes(minute).AddSeconds(30), Status = status, Message = message };

  [Fact]
  public void AGoalRecordSetsTheGoalValuesAndNoOtherCounter() {
    var stats = new SequenceRunStatistics();
    stats.Apply(Record(0, SequenceRunStatus.Success));
    var goal = Record(1, SequenceRunStatus.GoalReached, "Found quest-b");

    stats.Apply(goal);

    stats.GoalReachedCount.Should().Be(1);
    stats.LastGoalReachedAt.Should().Be(goal.EndedAt);
    stats.LastGoalMessage.Should().Be("Found quest-b");
    stats.LastRunStatus.Should().Be(SequenceRunStatus.GoalReached);
    stats.SuccessCount.Should().Be(1);
    stats.FailureCount.Should().Be(0);
    stats.CancelledCount.Should().Be(0);
    stats.LastSuccessAt.Should().Be(T0.AddSeconds(30));
  }

  [Fact]
  public void TheGoalMessageStaysAfter100LaterRecords() {
    var stats = new SequenceRunStatistics();
    stats.Apply(Record(0, SequenceRunStatus.GoalReached, "Found it"));
    for (var i = 1; i <= 100; i++) stats.Apply(Record(i, SequenceRunStatus.Success));

    stats.RecentRuns.Should().NotContain(r => r.Status == SequenceRunStatus.GoalReached);
    stats.LastGoalMessage.Should().Be("Found it");
    stats.GoalReachedCount.Should().Be(1);
  }

  [Fact]
  public void CloneCopiesTheGoalValues() {
    var stats = new SequenceRunStatistics();
    stats.Apply(Record(0, SequenceRunStatus.GoalReached, "Found it"));

    var copy = stats.Clone();

    copy.GoalReachedCount.Should().Be(1);
    copy.LastGoalReachedAt.Should().Be(stats.LastGoalReachedAt);
    copy.LastGoalMessage.Should().Be("Found it");
  }

  [Fact]
  public void AnOldJsonFileWithNoGoalFieldsLoadsWithZeroAndNull() {
    var json = "{\"successCount\":3,\"failureCount\":1,\"cancelledCount\":0,\"recentRuns\":[]}";
    var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);

    var stats = JsonSerializer.Deserialize<SequenceRunStatistics>(json, WebOptions)!;

    stats.SuccessCount.Should().Be(3);
    stats.GoalReachedCount.Should().Be(0);
    stats.LastGoalReachedAt.Should().BeNull();
    stats.LastGoalMessage.Should().BeNull();
  }

  [Fact]
  public void TheJsonValueOfTheStatusIsGoalReached() {

    var json = JsonSerializer.Serialize(Record(0, SequenceRunStatus.GoalReached, "x"), EnumOptions);

    json.Should().Contain("\"status\":\"goalReached\"");
    json.Should().Contain("\"message\":\"x\"");
    JsonSerializer.Serialize(Record(0, SequenceRunStatus.Success), EnumOptions).Should().NotContain("message");
  }
}

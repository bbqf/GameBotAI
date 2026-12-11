using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Config;
using GameBot.Domain.Logging;
using Xunit;

namespace GameBot.UnitTests.ExecutionLogs;

/// <summary>Feature 229: the summary of an execution log, its read type, and the capture idle setting.</summary>
public sealed class ExecutionLogSummaryTests {
  private static readonly JsonSerializerOptions WebOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

  [Fact]
  public void FromCopiesTheSummaryFields() {
    var entry = CreateEntry();

    var summary = ExecutionLogSummary.From(entry);

    summary.Should().Be(new ExecutionLogSummary(
      "child-1", entry.TimestampUtc, "failure", "command", "cmd-7", "Tap Start", "root-1", "parent-1", "step-through"));
  }

  [Fact]
  public void SummaryFileReadsAFullEntryFile() {
    var entry = CreateEntry();
    var json = JsonSerializer.Serialize(entry, WebOptions);

    var file = JsonSerializer.Deserialize<ExecutionLogSummaryFile>(json, WebOptions);

    file.Should().NotBeNull();
    file!.ToSummary().Should().Be(ExecutionLogSummary.From(entry));
  }

  [Fact]
  public void SummaryFileWithNoHierarchyGivesNull() {
    const string json = """{ "id": "x", "timestampUtc": "2026-12-10T10:00:00Z", "objectRef": { "objectType": "command", "objectId": "c", "displayNameSnapshot": "C" } }""";

    var file = JsonSerializer.Deserialize<ExecutionLogSummaryFile>(json, WebOptions);

    file!.ToSummary().Should().BeNull();
  }

  [Fact]
  public void SummaryFileWithNoIdGivesNull() {
    const string json = """{ "timestampUtc": "2026-12-10T10:00:00Z", "objectRef": {}, "hierarchy": {} }""";

    var file = JsonSerializer.Deserialize<ExecutionLogSummaryFile>(json, WebOptions);

    file!.ToSummary().Should().BeNull();
  }

  [Theory]
  [InlineData(null, 60)]
  [InlineData(-1, 60)]
  [InlineData(0, 0)]
  [InlineData(15, 15)]
  [InlineData(3600, 3600)]
  public void NormalizeCaptureIdleStopSecondsKeepsZeroAndPositiveValues(int? value, int expected) {
    AppConfig.NormalizeCaptureIdleStopSeconds(value).Should().Be(expected);
  }

  [Fact]
  public void CaptureIdleStopSecondsDefaultIsSixty() {
    new AppConfig().CaptureIdleStopSeconds.Should().Be(60);
  }

  private static ExecutionLogEntry CreateEntry() => new() {
    Id = "child-1",
    TimestampUtc = new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero),
    ExecutionType = "command",
    FinalStatus = "failure",
    ObjectRef = new ExecutionObjectReference("command", "cmd-7", "Tap Start"),
    Navigation = new ExecutionNavigationContext("/authoring/commands/cmd-7", null),
    Hierarchy = new ExecutionHierarchyContext("root-1", "parent-1", 1, 0),
    Summary = "Summary",
    Details = new[] { new ExecutionDetailItem("step", "A long message", new Dictionary<string, object?> { ["k"] = 1 }, "normal") },
    Origin = "step-through"
  };
}

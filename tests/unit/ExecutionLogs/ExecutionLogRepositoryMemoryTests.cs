using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Logging;
using Xunit;

namespace GameBot.UnitTests.ExecutionLogs;

/// <summary>
/// The tests in this collection measure memory or time. They do not run at the same time as other test
/// classes of the collection, so the measurement of one test does not include the work of another test.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class MemoryMeasurementGroup {
  /// <summary>The name of the collection.</summary>
  public const string Name = "MemoryMeasurement";
}

/// <summary>
/// Feature 229 (FR-010): the execution log store keeps a small summary for each log, not the full entry.
/// </summary>
[Collection(MemoryMeasurementGroup.Name)]
public sealed class ExecutionLogRepositoryMemoryTests {
  private const int EntryCount = 1000;
  private const int DetailItemsPerEntry = 100;
  private const int MaxBytesPerEntry = 2048;

  [Fact]
  public async Task LoadedStoreUsesLessThanTwoKilobytesForEachEntry() {
    var storageRoot = Path.Combine(Path.GetTempPath(), "GameBot.UnitTests", Guid.NewGuid().ToString("N"));
    try {
      WriteLargeEntries(storageRoot);

      using var repository = new FileExecutionLogRepository(storageRoot);
      var before = GC.GetTotalMemory(forceFullCollection: true);

      var page = await repository.QueryAsync(new ExecutionLogQuery { PageSize = 1 }).ConfigureAwait(false);
      page.Items.Should().ContainSingle();
      page = null;

      var after = GC.GetTotalMemory(forceFullCollection: true);
      GC.KeepAlive(repository);

      var perEntry = (after - before) / (double)EntryCount;
      perEntry.Should().BeLessThan(MaxBytesPerEntry,
        "the store must keep a summary of each log, not its details (feature 229, FR-002)");
    }
    finally {
      if (Directory.Exists(storageRoot)) Directory.Delete(storageRoot, recursive: true);
    }
  }

  private static void WriteLargeEntries(string storageRoot) {
    var dir = Path.Combine(storageRoot, "execution-logs");
    Directory.CreateDirectory(dir);
    var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
    var now = DateTimeOffset.UtcNow;
    // Approximately 50 KB of details on disk for each entry.
    var message = new string('x', 200);
    for (var i = 0; i < EntryCount; i++) {
      var id = $"entry-{i:D5}";
      var details = new ExecutionDetailItem[DetailItemsPerEntry];
      for (var d = 0; d < DetailItemsPerEntry; d++) {
        details[d] = new ExecutionDetailItem("step", $"{message} {d}",
          new Dictionary<string, object?> { ["index"] = d, ["text"] = message }, "normal");
      }

      var entry = new ExecutionLogEntry {
        Id = id,
        TimestampUtc = now.AddSeconds(-i),
        ExecutionType = "sequence",
        FinalStatus = i % 2 == 0 ? "success" : "failure",
        ObjectRef = new ExecutionObjectReference("sequence", "seq-1", "Daily Run"),
        Navigation = new ExecutionNavigationContext("/authoring/sequences/seq-1", null),
        Hierarchy = new ExecutionHierarchyContext(id, null, 0, null),
        Summary = "Summary",
        Details = details,
        RetentionExpiresUtc = now.AddDays(7)
      };
      File.WriteAllText(Path.Combine(dir, id + ".json"), JsonSerializer.Serialize(entry, options));
    }
  }
}

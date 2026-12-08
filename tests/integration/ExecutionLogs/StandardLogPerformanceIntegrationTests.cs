using System.Diagnostics;
using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Logging;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

#pragma warning disable CA2007, CA2000

namespace GameBot.IntegrationTests.ExecutionLogs;

/// <summary>Feature 228: the list of the standard log answers a filtered request in less than 200 ms.</summary>
[Collection("ConfigIsolation")]
public sealed class StandardLogPerformanceIntegrationTests {
  [Fact]
  public async Task ANameFilterOver10000EntriesAnswersFastAfterTheFirstLoad() {
    var dir = TestEnvironment.PrepareCleanDataDir();
    var standardDir = Path.Combine(dir, "standard-logs");
    Directory.CreateDirectory(standardDir);
    var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
    var now = DateTimeOffset.UtcNow;
    for (var i = 0; i < 10000; i++) {
      var entry = new StandardLogEntry {
        Id = $"perf-{i:D5}",
        Kind = StandardLogKinds.Sequence,
        QueueId = "q-perf",
        QueueName = "Perf queue",
        SequenceId = "s-perf",
        SequenceName = i % 100 == 0 ? "Target sequence" : "Other sequence",
        StartedAtUtc = now.AddSeconds(-i),
        EndedAtUtc = now.AddSeconds(-i + 1),
        Result = StandardLogResults.Success
      };
      await File.WriteAllTextAsync(Path.Combine(standardDir, entry.Id + ".json"), JsonSerializer.Serialize(entry, options)).ConfigureAwait(false);
    }

    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    using var app = new WebApplicationFactory<Program>();
    using var client = app.CreateClient();
    client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");
    var url = new Uri("/api/execution-logs/standard?filterObjectName=target&pageSize=50", UriKind.Relative);

    // The first request loads the 10 000 files.
    (await client.GetAsync(url).ConfigureAwait(false)).EnsureSuccessStatusCode();

    var best = long.MaxValue;
    for (var i = 0; i < 5; i++) {
      var sw = Stopwatch.StartNew();
      var response = await client.GetAsync(url).ConfigureAwait(false);
      sw.Stop();
      response.EnsureSuccessStatusCode();
      best = Math.Min(best, sw.ElapsedMilliseconds);
    }

    best.Should().BeLessThan(200);
  }
}

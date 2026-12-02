using System.Diagnostics;
using FluentAssertions;
using GameBot.Domain.Alerts;
using Xunit;

namespace GameBot.UnitTests.Alerts;

public sealed class AlertEventQueryPerformanceTests {
  private const int EventCount = 10_000;
  private const int Runs = 5;
  private const double LimitMs = 50;

  private static List<AlertEvent> Build() {
    var start = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    var list = new List<AlertEvent>(EventCount);
    for (var i = 0; i < EventCount; i++) {
      list.Add(AlertEvent.Create(start.AddSeconds(i * 7), AlertEventKinds.Run, AlertEventStatuses.All[i % 5],
        "q" + (i % 20), "Farm " + (i % 20), "s" + (i % 7), "Sequence " + (i % 7), i % 3 == 0 ? "Text number " + i : null));
    }

    return list;
  }

  private static double MedianMs(List<AlertEvent> events, AlertEventQueryRequest request) {
    AlertEventQuery.Run(events, request);
    var times = new List<double>();
    for (var i = 0; i < Runs; i++) {
      var watch = Stopwatch.StartNew();
      AlertEventQuery.Run(events, request);
      watch.Stop();
      times.Add(watch.Elapsed.TotalMilliseconds);
    }

    times.Sort();
    return times[Runs / 2];
  }

  [Fact]
  public void DefaultOrderQueryOver10000EventsEndsInLessThan50Ms() {
    var median = MedianMs(Build(), new AlertEventQueryRequest());

    median.Should().BeLessThan(LimitMs);
  }

  [Fact]
  public void FullFilterQueryWithQueueSortOver10000EventsEndsInLessThan50Ms() {
    var request = new AlertEventQueryRequest {
      SortBy = "queue",
      FilterTime = "2026-12-02",
      FilterStatus = "s",
      FilterQueue = "farm",
      FilterSequence = "sequence",
      FilterText = "text",
      TzOffsetMinutes = 60
    };

    var median = MedianMs(Build(), request);

    median.Should().BeLessThan(LimitMs);
  }
}

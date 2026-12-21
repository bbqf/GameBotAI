#pragma warning disable CA2007 // test code: no ConfigureAwait
using FluentAssertions;
using GameBot.Domain.Sessions;
using Xunit;

namespace GameBot.UnitTests.Sessions;

/// <summary>Feature 106 (FR-019): the defaults and the minimums of the liveness options.</summary>
public sealed class DeviceLivenessOptionsTests {
  [Fact]
  public void DefaultsEqualTheSpecAssumptions() {
    var o = new DeviceLivenessOptions();

    DeviceLivenessOptions.SectionName.Should().Be("Service:DeviceLiveness");
    o.StaleLimitMs.Should().Be(300000);
    o.CaptureStallLimitMs.Should().Be(60000);
    o.InputTimeoutMs.Should().Be(10000);
    o.CaptureTimeoutMs.Should().Be(10000);
    o.TransportCheckTimeoutMs.Should().Be(5000);
    o.QueueGracePeriodMs.Should().Be(120000);
    o.QueueCheckIntervalMs.Should().Be(30000);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(-5)]
  public void NormalizedClampsValuesBelowTheMinimum(int value) {
    var o = new DeviceLivenessOptions {
      StaleLimitMs = value,
      CaptureStallLimitMs = value,
      InputTimeoutMs = value,
      CaptureTimeoutMs = value,
      TransportCheckTimeoutMs = value,
      QueueGracePeriodMs = value,
      QueueCheckIntervalMs = value
    }.Normalized();

    o.StaleLimitMs.Should().Be(1000);
    o.CaptureStallLimitMs.Should().Be(1000);
    o.InputTimeoutMs.Should().Be(100);
    o.CaptureTimeoutMs.Should().Be(100);
    o.TransportCheckTimeoutMs.Should().Be(100);
    o.QueueGracePeriodMs.Should().Be(0);
    o.QueueCheckIntervalMs.Should().Be(1000);
  }

  [Fact]
  public void RecoveryOptionsHaveTheSpecDefaults() {
    var o = new DeviceLivenessOptions();

    o.AlertAfterMs.Should().Be(300000);
    o.RecoveryStaggerMs.Should().Be(180000);
    o.RebootReadyTimeoutMs.Should().Be(180000);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(-5)]
  public void RecoveryOptionsAreRaisedToTheirMinimum(int value) {
    var o = new DeviceLivenessOptions {
      AlertAfterMs = value,
      RecoveryStaggerMs = value,
      RebootReadyTimeoutMs = value
    }.Normalized();

    o.AlertAfterMs.Should().Be(1000);
    o.RecoveryStaggerMs.Should().Be(0);
    o.RebootReadyTimeoutMs.Should().Be(1000);
  }

  [Fact]
  public void NormalizedKeepsValuesAboveTheMinimum() {
    var o = new DeviceLivenessOptions { StaleLimitMs = 1234, QueueGracePeriodMs = 7 }.Normalized();

    o.StaleLimitMs.Should().Be(1234);
    o.QueueGracePeriodMs.Should().Be(7);
  }

  [Fact]
  public void FrameMaxAgeHasTheDefaultAndTheMinimum() {
    // Feature 197: default 5000 ms, minimum 1000 ms.
    new DeviceLivenessOptions().FrameMaxAgeMs.Should().Be(5000);
    new DeviceLivenessOptions { FrameMaxAgeMs = 10 }.Normalized().FrameMaxAgeMs.Should().Be(1000);
    new DeviceLivenessOptions { FrameMaxAgeMs = 7000 }.Normalized().FrameMaxAgeMs.Should().Be(7000);
  }

  [Theory]
  [InlineData(10000, 10000)]
  [InlineData(-5, 0)]
  [InlineData(70000, 60000)]
  [InlineData(0, 0)]
  public void TransparentWaitHasTheDefaultAndIsClamped(int value, int expected) {
    // Feature 232: default 10000 ms, range 0 to 60000 ms.
    new DeviceLivenessOptions().TransparentWaitMs.Should().Be(10000);
    new DeviceLivenessOptions { TransparentWaitMs = value }.Normalized().TransparentWaitMs.Should().Be(expected);
  }

  [Theory]
  [InlineData(-1, 0)]
  [InlineData(70000, 60000)]
  [InlineData(0, 0)]
  [InlineData(3000, 3000)]
  public void StaleFrameWaitHasTheDefaultAndIsClamped(int value, int expected) {
    // Feature 234: default 10000 ms, range 0 to 60000 ms.
    new DeviceLivenessOptions().StaleFrameWaitMs.Should().Be(10000);
    new DeviceLivenessOptions { StaleFrameWaitMs = value }.Normalized().StaleFrameWaitMs.Should().Be(expected);
  }

  [Theory]
  [InlineData(-1, 0)]
  [InlineData(700000, 600000)]
  [InlineData(0, 0)]
  [InlineData(30000, 30000)]
  public void TransparentClearHasTheDefaultAndIsClamped(int value, int expected) {
    // Feature 238: default 60000 ms, range 0 to 600000 ms.
    new DeviceLivenessOptions().TransparentClearMs.Should().Be(60000);
    new DeviceLivenessOptions { TransparentClearMs = value }.Normalized().TransparentClearMs.Should().Be(expected);
  }

  [Fact]
  public void NormalizedDoesNotChangeTheSource() {
    var source = new DeviceLivenessOptions { InputTimeoutMs = 1 };

    var copy = source.Normalized();

    copy.Should().NotBeSameAs(source);
    source.InputTimeoutMs.Should().Be(1);
    copy.InputTimeoutMs.Should().Be(100);
  }
}

using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.Emulator.Session;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameBot.UnitTests.Emulator;

/// <summary>Feature 230: the game install sees an open activity lease on a device.</summary>
public sealed class BackgroundScreenCaptureActivityTests : IDisposable {
  private readonly BackgroundScreenCaptureService _service =
    new(_ => new EmptyProvider(), 1000, NullLogger<BackgroundScreenCaptureService>.Instance);

  public void Dispose() => _service.Dispose();

  [Fact]
  public void NoLoopGivesNoActivity() {
    _service.HasActivity("s1").Should().BeFalse();
    _service.HasActivityOnDevice("emulator-5554").Should().BeFalse();
    _service.HasActivityOnDevice(" ").Should().BeFalse();
  }

  [Fact]
  public void OpenLeaseGivesActivityOnTheSessionAndTheDevice() {
    _service.StartCapture("s1", "emulator-5554");
    _service.StartCapture("s2", "emulator-5556");

    var lease = _service.AcquireActivity("s1");

    _service.HasActivity("s1").Should().BeTrue();
    _service.HasActivity("s2").Should().BeFalse();
    _service.HasActivityOnDevice("EMULATOR-5554").Should().BeTrue();
    _service.HasActivityOnDevice("emulator-5556").Should().BeFalse();

    lease.Dispose();

    _service.HasActivity("s1").Should().BeFalse();
    _service.HasActivityOnDevice("emulator-5554").Should().BeFalse();
  }

  private sealed class EmptyProvider : IAdbScreenCaptureProvider {
    public Task<byte[]?> CaptureScreenshotPngAsync(CancellationToken ct) => Task.FromResult<byte[]?>(null);
  }
}

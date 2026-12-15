using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Sessions;
using GameBot.UnitTests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameBot.IntegrationTests.ExecutionLogs;

/// <summary>
/// Feature 232 (contract sections 3 and 4): the run log shows the transparent captures of a step, and a
/// condition step that finds only transparent captures fails with the text <c>capture_transparent:</c>.
/// </summary>
[Collection("ConfigIsolation")]
public sealed class ExecutionLogTransparentCaptureTests : IDisposable {
  private static readonly byte[] TransparentPng = TransparentPngFactory.Transparent();
  private readonly WaitForImageCaptureTestHost _host = new(services =>
    services.PostConfigure<DeviceLivenessOptions>(o => {
      o.FrameMaxAgeMs = 1000;
      o.TransparentWaitMs = 1500;
    }));

  public void Dispose() {
    _host.Dispose();
    GC.SuppressFinalize(this);
  }

  private async Task WaitForTransparentAsync(string sessionId) {
    var sw = System.Diagnostics.Stopwatch.StartNew();
    while (sw.ElapsedMilliseconds < 5000) {
      if (_host.CaptureService.GetTransparentState(sessionId) is { CountSinceFrame: > 0 }) return;
      await Task.Delay(20).ConfigureAwait(false);
    }
  }

  private async Task<GameBot.Domain.Logging.ExecutionLogEntry> LogEntryAsync(string sequenceId) {
    var logs = _host.Services.GetRequiredService<GameBot.Service.Services.ExecutionLog.IExecutionLogService>();
    var page = await logs.QueryAsync(new GameBot.Domain.Logging.ExecutionLogQuery {
      ObjectType = "sequence",
      ObjectId = sequenceId,
      PageSize = 5,
      RootsOnly = false
    }).ConfigureAwait(false);
    return page.Items.Should().ContainSingle().Subject;
  }

  [Fact]
  public async Task AConditionStepThatFindsOnlyTransparentCapturesFailsWithCaptureTransparentAndLogsThePeriod() {
    await _host.UploadImageAsync(WaitForImageCaptureTestHost.ImageId, _host.ReferencePngBase64).ConfigureAwait(true);
    _host.Provider.SetFrame(_host.ImageFramePng);
    var sessionId = await _host.CreateSessionAsync().ConfigureAwait(true);
    (await _host.WaitForFirstFrameAsync(sessionId).ConfigureAwait(true)).Should().BeTrue();
    var sequenceId = await _host.CreateGuardedTapSequenceAsync(WaitForImageCaptureTestHost.ImageId, 0.85).ConfigureAwait(true);
    _host.Provider.SetFrame(TransparentPng);
    await WaitForTransparentAsync(sessionId).ConfigureAwait(true);

    var result = await _host.ExecuteSequenceAsync(sequenceId, sessionId).ConfigureAwait(true);

    var step = result.GetProperty("steps")[0];
    step.GetProperty("message").GetString().Should().Contain("capture_transparent:");
    step.GetProperty("transparentCaptureCount").GetInt32().Should().BeGreaterThan(0);
    step.GetProperty("transparentWaitMs").GetInt64().Should().BeGreaterThan(0);

    var entry = await LogEntryAsync(sequenceId).ConfigureAwait(true);
    var item = entry.Details.First(d => d.Attributes is not null && d.Attributes.ContainsKey("transparentCaptureCount"));
    item.Attributes!["captureEvent"]!.ToString().Should().Be("capture_transparent");
    var outcome = entry.StepOutcomes.First(o => o.DetailAttributes?.TransparentCaptureCount > 0);
    outcome.DetailAttributes!.CaptureEvent.Should().Be("capture_transparent");
    outcome.DetailAttributes.TransparentWaitMs.Should().BeGreaterThan(0);
  }

  [Fact]
  public async Task AWaitStepThatTimedOutInATransparentPeriodHasTheReasonAndTheLastNormalFrame() {
    await _host.UploadImageAsync(WaitForImageCaptureTestHost.ImageId, _host.ReferencePngBase64).ConfigureAwait(true);
    _host.Provider.SetFrame(_host.NoImageFramePng);
    var sessionId = await _host.CreateSessionAsync().ConfigureAwait(true);
    (await _host.WaitForFirstFrameAsync(sessionId).ConfigureAwait(true)).Should().BeTrue();
    var sequenceId = await _host.CreateInlineWaitSequenceAsync(WaitForImageCaptureTestHost.ImageId, 2500, 0.85).ConfigureAwait(true);
    _host.Provider.SetFrame(TransparentPng);
    await WaitForTransparentAsync(sessionId).ConfigureAwait(true);

    var (step, _) = await _host.ExecuteSequenceFirstStepAsync(sequenceId, sessionId).ConfigureAwait(true);

    step.GetProperty("waitForImageDetails").GetProperty("staleReason").GetString().Should().Be("capture_transparent");
    var entry = await LogEntryAsync(sequenceId).ConfigureAwait(true);
    var outcome = entry.StepOutcomes.Single(o => o.StepType == "waitForImage");
    outcome.DetailAttributes!.StaleReason.Should().Be("capture_transparent");
    outcome.DetailAttributes.CaptureEvent.Should().Be("capture_transparent");
    outcome.DetailAttributes.TransparentCaptureCount.Should().BeGreaterThan(0);
  }

  [Fact]
  public async Task ARunWithNoTransparentCaptureHasNoSuchAttributes() {
    await _host.UploadImageAsync(WaitForImageCaptureTestHost.ImageId, _host.ReferencePngBase64).ConfigureAwait(true);
    _host.Provider.SetFrame(_host.ImageFramePng);
    var sessionId = await _host.CreateSessionAsync().ConfigureAwait(true);
    (await _host.WaitForFirstFrameAsync(sessionId).ConfigureAwait(true)).Should().BeTrue();
    var sequenceId = await _host.CreateInlineWaitSequenceAsync(WaitForImageCaptureTestHost.ImageId, 3000, 0.85).ConfigureAwait(true);

    var (step, _) = await _host.ExecuteSequenceFirstStepAsync(sequenceId, sessionId).ConfigureAwait(true);

    step.TryGetProperty("transparentCaptureCount", out _).Should().BeFalse();
    step.TryGetProperty("transparentWaitMs", out _).Should().BeFalse();
    var entry = await LogEntryAsync(sequenceId).ConfigureAwait(true);
    entry.Details.Where(d => d.Attributes is not null).Should().OnlyContain(d =>
      !d.Attributes!.ContainsKey("captureEvent") || d.Attributes["captureEvent"] == null);
    entry.Details.Where(d => d.Attributes is not null).Should().OnlyContain(d =>
      !d.Attributes!.ContainsKey("transparentCaptureCount") || d.Attributes["transparentCaptureCount"] == null);
    entry.StepOutcomes.Should().OnlyContain(o => o.DetailAttributes == null || o.DetailAttributes.CaptureEvent == null);
  }
}

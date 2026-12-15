using System.Net;
using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Sessions;
using GameBot.UnitTests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameBot.IntegrationTests;

/// <summary>
/// Feature 232 (contract section 1): <c>GET /api/emulator/screenshot</c> never returns a fully transparent frame.
/// A normal frame has the header <c>X-Capture-Transparent</c>. With no normal frame in <c>TransparentWaitMs</c>,
/// the answer is 503 <c>capture_transparent</c>.
/// </summary>
[Collection("ConfigIsolation")]
public sealed class TransparentScreenshotEndpointTests : IDisposable {
  private static readonly byte[] TransparentPng = TransparentPngFactory.Transparent();
  private readonly WaitForImageCaptureTestHost _host = new(services =>
    services.PostConfigure<DeviceLivenessOptions>(o => o.TransparentWaitMs = 800));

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

  private Task<HttpResponseMessage> GetScreenshotAsync(string sessionId) =>
    _host.Client.GetAsync(new Uri($"/api/emulator/screenshot?sessionId={sessionId}", UriKind.Relative));

  [Fact]
  public async Task ANewestTransparentCaptureGivesTheNormalFrameAndTheHeaderTrue() {
    _host.Provider.SetFrame(_host.ImageFramePng);
    var sessionId = await _host.CreateSessionAsync().ConfigureAwait(true);
    (await _host.WaitForFirstFrameAsync(sessionId).ConfigureAwait(true)).Should().BeTrue();
    _host.Provider.SetFrame(TransparentPng);
    await WaitForTransparentAsync(sessionId).ConfigureAwait(true);

    var resp = await GetScreenshotAsync(sessionId).ConfigureAwait(true);

    resp.StatusCode.Should().Be(HttpStatusCode.OK);
    resp.Headers.GetValues("X-Capture-Transparent").Single().Should().Be("true");
    (await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(true)).Should().Equal(_host.ImageFramePng);
  }

  [Fact]
  public async Task ANormalNewestCaptureHasTheHeaderFalse() {
    _host.Provider.SetFrame(_host.ImageFramePng);
    var sessionId = await _host.CreateSessionAsync().ConfigureAwait(true);
    (await _host.WaitForFirstFrameAsync(sessionId).ConfigureAwait(true)).Should().BeTrue();

    var resp = await GetScreenshotAsync(sessionId).ConfigureAwait(true);

    resp.StatusCode.Should().Be(HttpStatusCode.OK);
    resp.Headers.GetValues("X-Capture-Transparent").Single().Should().Be("false");
  }

  [Fact]
  public async Task OnlyTransparentCapturesGive503CaptureTransparentAfterTheWait() {
    _host.Provider.SetFrame(TransparentPng);
    var sessionId = await _host.CreateSessionAsync().ConfigureAwait(true);
    await WaitForTransparentAsync(sessionId).ConfigureAwait(true);

    var resp = await GetScreenshotAsync(sessionId).ConfigureAwait(true);

    resp.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    var body = JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(true)).RootElement;
    body.GetProperty("error").GetString().Should().Be("capture_transparent");
    body.GetProperty("hint").GetString().Should().NotBeNullOrWhiteSpace();
  }

  [Fact]
  public async Task ANormalFrameThatComesInTheWaitIsReturned() {
    _host.Provider.SetFrame(TransparentPng);
    var sessionId = await _host.CreateSessionAsync().ConfigureAwait(true);
    await WaitForTransparentAsync(sessionId).ConfigureAwait(true);

    var request = GetScreenshotAsync(sessionId);
    await Task.Delay(250).ConfigureAwait(true);
    _host.Provider.SetFrame(_host.ImageFramePng);
    var resp = await request.ConfigureAwait(true);

    resp.StatusCode.Should().Be(HttpStatusCode.OK);
    (await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(true)).Should().Equal(_host.ImageFramePng);
  }

  [Fact]
  public async Task TheDirectPathCapturesAgainAfterATransparentCapture() {
    var calls = 0;
    _host.Sessions.SnapshotSource = () => ++calls < 3 ? TransparentPng : _host.ImageFramePng;
    var session = _host.Sessions.CreateSession("game-232");
    _host.CaptureService.StopCapture(session.Id);

    var resp = await GetScreenshotAsync(session.Id).ConfigureAwait(true);

    resp.StatusCode.Should().Be(HttpStatusCode.OK);
    resp.Headers.GetValues("X-Capture-Transparent").Single().Should().Be("false");
    (await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(true)).Should().Equal(_host.ImageFramePng);
    calls.Should().Be(3);
  }

  [Fact]
  public async Task TheDirectPathGives503WhenAllCapturesAreTransparent() {
    _host.Sessions.SnapshotSource = () => TransparentPng;
    var session = _host.Sessions.CreateSession("game-232");
    _host.CaptureService.StopCapture(session.Id);

    var resp = await GetScreenshotAsync(session.Id).ConfigureAwait(true);

    resp.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(true)).RootElement
      .GetProperty("error").GetString().Should().Be("capture_transparent");
  }
}

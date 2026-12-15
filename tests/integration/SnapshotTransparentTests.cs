using System.Net;
using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Sessions;
using GameBot.UnitTests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameBot.IntegrationTests;

/// <summary>
/// Feature 232 (contract section 2): <c>GET /api/sessions/{id}/snapshot</c> discards a fully transparent capture
/// and captures again. When all captures stay transparent, the answer is 503 <c>capture_transparent</c>.
/// </summary>
[Collection("ConfigIsolation")]
public sealed class SnapshotTransparentTests : IDisposable {
  private static readonly byte[] TransparentPng = TransparentPngFactory.Transparent();
  private readonly WaitForImageCaptureTestHost _host = new(services =>
    services.PostConfigure<DeviceLivenessOptions>(o => o.TransparentWaitMs = 800));

  public void Dispose() {
    _host.Dispose();
    GC.SuppressFinalize(this);
  }

  [Fact]
  public async Task ATransparentCaptureThenANormalCaptureGivesTheNormalCapture() {
    var calls = 0;
    _host.Sessions.SnapshotSource = () => ++calls < 3 ? TransparentPng : _host.ImageFramePng;
    var session = _host.Sessions.CreateSession("game-232");

    var resp = await _host.Client.GetAsync(new Uri($"/api/sessions/{session.Id}/snapshot", UriKind.Relative)).ConfigureAwait(true);

    resp.StatusCode.Should().Be(HttpStatusCode.OK);
    resp.Headers.GetValues("X-Capture-Transparent").Single().Should().Be("false");
    (await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(true)).Should().Equal(_host.ImageFramePng);
    calls.Should().Be(3);
  }

  [Fact]
  public async Task OnlyTransparentCapturesGive503CaptureTransparent() {
    _host.Sessions.SnapshotSource = () => TransparentPng;
    var session = _host.Sessions.CreateSession("game-232");

    var resp = await _host.Client.GetAsync(new Uri($"/api/sessions/{session.Id}/snapshot", UriKind.Relative)).ConfigureAwait(true);

    resp.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    var error = JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(true)).RootElement.GetProperty("error");
    error.GetProperty("code").GetString().Should().Be("capture_transparent");
    error.GetProperty("message").GetString().Should().Contain("800 ms");
    error.GetProperty("hint").GetString().Should().NotBeNullOrWhiteSpace();
  }
}

#pragma warning disable CA2007 // test code: no ConfigureAwait
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GameBot.ContractTests.Sessions;
using GameBot.Domain.Sessions;
using GameBot.Emulator.Session;
using GameBot.UnitTests.Helpers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameBot.ContractTests;

/// <summary>
/// Feature 232 (contract <c>transparent-capture.md</c>, sections 1 and 2): the header <c>X-Capture-Transparent</c>
/// on each 200 response of the screenshot endpoint, the CORS exposure of the header, and the 503 body.
/// </summary>
public sealed class EmulatorScreenshotTransparentContractTests : IDisposable {
  private const int TransparentWaitMs = 400;
  private static readonly byte[] TransparentPng = TransparentPngFactory.Transparent(8, 8);
  private static readonly byte[] NormalPng = TransparentPngFactory.Opaque(System.Drawing.Color.Red, 8, 8);

  private readonly string? _prevAuthToken;
  private readonly string? _prevUseAdb;
  private readonly string? _prevDynamicPort;

  public EmulatorScreenshotTransparentContractTests() {
    _prevAuthToken = Environment.GetEnvironmentVariable("GAMEBOT_AUTH_TOKEN");
    _prevUseAdb = Environment.GetEnvironmentVariable("GAMEBOT_USE_ADB");
    _prevDynamicPort = Environment.GetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT");
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", "test-token");
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", "false");
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", "true");
  }

  public void Dispose() {
    Environment.SetEnvironmentVariable("GAMEBOT_AUTH_TOKEN", _prevAuthToken);
    Environment.SetEnvironmentVariable("GAMEBOT_USE_ADB", _prevUseAdb);
    Environment.SetEnvironmentVariable("GAMEBOT_DYNAMIC_PORT", _prevDynamicPort);
    GC.SuppressFinalize(this);
  }

  private static HttpClient Client(WebApplicationFactory<Program> app) {
    var client = app.CreateClient();
    client.DefaultRequestHeaders.Add("Authorization", "Bearer test-token");
    return client;
  }

  private static WebApplicationFactory<Program> WithSessions(
      WebApplicationFactory<Program> baseFactory, LivenessFakeSessionManager sessions, Func<IAdbScreenCaptureProvider>? provider = null) =>
    baseFactory.WithWebHostBuilder(b => b.ConfigureTestServices(services => {
      services.RemoveAll<ISessionManager>();
      services.AddSingleton<ISessionManager>(sessions);
      services.PostConfigure<DeviceLivenessOptions>(o => {
        o.CaptureTimeoutMs = 2000;
        o.TransparentWaitMs = TransparentWaitMs;
      });
      if (provider is not null) {
        services.RemoveAll<BackgroundScreenCaptureService>();
        services.AddSingleton(sp => new BackgroundScreenCaptureService(
          _ => provider(), 50, NullLogger<BackgroundScreenCaptureService>.Instance,
          sp.GetRequiredService<IDeviceLivenessTracker>(), new DeviceLivenessOptions { CaptureTimeoutMs = 2000 }));
      }
    }));

  private static async Task WaitForAsync(Func<bool> condition) {
    var sw = System.Diagnostics.Stopwatch.StartNew();
    while (!condition() && sw.ElapsedMilliseconds < 5000) await Task.Delay(20);
  }

  private sealed class FixedProvider : IAdbScreenCaptureProvider {
    private byte[] _png;

    public FixedProvider(byte[] png) => _png = png;

    public void Set(byte[] png) => Volatile.Write(ref _png, png);

    public Task<byte[]?> CaptureScreenshotPngAsync(CancellationToken ct) => Task.FromResult<byte[]?>(Volatile.Read(ref _png));
  }

  [Fact]
  public async Task ADirectCaptureHasTheHeaderFalse() {
    var sessions = new LivenessFakeSessionManager();
    var session = sessions.Add("emu-tr-1");
    using var baseFactory = new WebApplicationFactory<Program>();
    using var app = WithSessions(baseFactory, sessions);

    var resp = await Client(app).GetAsync(new Uri($"/api/emulator/screenshot?sessionId={session.Id}", UriKind.Relative));

    resp.StatusCode.Should().Be(HttpStatusCode.OK);
    resp.Headers.GetValues("X-Capture-Transparent").Single().Should().Be("false");
  }

  [Fact]
  public async Task ACachedFrameHasTheHeaderTrueOrFalse() {
    var sessions = new LivenessFakeSessionManager();
    var session = sessions.Add("emu-tr-2");
    var provider = new FixedProvider(NormalPng);
    using var baseFactory = new WebApplicationFactory<Program>();
    using var app = WithSessions(baseFactory, sessions, () => provider);
    var client = Client(app);
    var capture = app.Services.GetRequiredService<BackgroundScreenCaptureService>();
    capture.StartCapture(session.Id, "emu-tr-2");
    try {
      await WaitForAsync(() => capture.GetCachedFrame(session.Id) is not null);
      var normal = await client.GetAsync(new Uri($"/api/emulator/screenshot?sessionId={session.Id}", UriKind.Relative));
      normal.StatusCode.Should().Be(HttpStatusCode.OK);
      normal.Headers.GetValues("X-Capture-Transparent").Single().Should().Be("false");

      provider.Set(TransparentPng);
      await WaitForAsync(() => capture.GetTransparentState(session.Id) is { CountSinceFrame: > 0 });
      var transparent = await client.GetAsync(new Uri($"/api/emulator/screenshot?sessionId={session.Id}", UriKind.Relative));
      transparent.StatusCode.Should().Be(HttpStatusCode.OK);
      transparent.Headers.GetValues("X-Capture-Transparent").Single().Should().Be("true");
    }
    finally {
      capture.StopCapture(session.Id);
    }
  }

  [Fact]
  public async Task CorsExposesTheTransparentHeader() {
    var sessions = new LivenessFakeSessionManager();
    var session = sessions.Add("emu-tr-3");
    using var baseFactory = new WebApplicationFactory<Program>();
    using var app = WithSessions(baseFactory, sessions);
    using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"/api/emulator/screenshot?sessionId={session.Id}", UriKind.Relative));
    request.Headers.Add("Origin", "http://localhost:5173");

    var resp = await Client(app).SendAsync(request);

    resp.StatusCode.Should().Be(HttpStatusCode.OK);
    string.Join(",", resp.Headers.GetValues("Access-Control-Expose-Headers")).Should().Contain("X-Capture-Transparent");
  }

  [Fact]
  public async Task ABodyWithOnlyTransparentCapturesHasTheForm503() {
    var sessions = new LivenessFakeSessionManager { SnapshotSource = () => TransparentPng };
    var session = sessions.Add("emu-tr-4");
    using var baseFactory = new WebApplicationFactory<Program>();
    using var app = WithSessions(baseFactory, sessions);

    var resp = await Client(app).GetAsync(new Uri($"/api/emulator/screenshot?sessionId={session.Id}", UriKind.Relative));

    resp.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    var body = JsonDocument.Parse(await resp.Content.ReadAsStringAsync()).RootElement;
    body.GetProperty("error").GetString().Should().Be("capture_transparent");
    body.GetProperty("hint").GetString().Should().Be(
      "The emulator returns only fully transparent screenshots. Wait some seconds and retry, or restart the emulator.");
  }

  [Fact]
  public async Task TheSnapshotBodyHasTheForm503() {
    var sessions = new LivenessFakeSessionManager { SnapshotSource = () => TransparentPng };
    var session = sessions.Add("emu-tr-5");
    using var baseFactory = new WebApplicationFactory<Program>();
    using var app = WithSessions(baseFactory, sessions);

    var resp = await Client(app).GetAsync(new Uri($"/api/sessions/{session.Id}/snapshot", UriKind.Relative));

    resp.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    var error = JsonDocument.Parse(await resp.Content.ReadAsStringAsync()).RootElement.GetProperty("error");
    error.GetProperty("code").GetString().Should().Be("capture_transparent");
    error.GetProperty("message").GetString().Should().Contain($"{TransparentWaitMs} ms");
    error.GetProperty("hint").GetString().Should().Be("Wait some seconds and retry, or restart the emulator.");
  }
}

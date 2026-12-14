#pragma warning disable CA2007, CA2000, CA1849
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;

namespace GameBot.UnitTests.ApkPure;

/// <summary>
/// A fake HTTP handler for the APKPure tests (feature 230). The version request gives the answer. The download address
/// gives the file. A test can set a status, a content type, or an error.
/// </summary>
internal sealed class FakeApkPureHandler : HttpMessageHandler {
  public byte[] Answer { get; set; } = [];
  public byte[] File { get; set; } = [];
  public HttpStatusCode AnswerStatus { get; set; } = HttpStatusCode.OK;
  public string AnswerType { get; set; } = "application/octet-stream";
  public string FileType { get; set; } = "application/vnd.android.package-archive";
  public long? FileLength { get; set; }
  public bool FailDownload { get; set; }
  public bool FailAnswer { get; set; }
  public ConcurrentQueue<HttpRequestMessage> Requests { get; } = new();
  public int Downloads;

  protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
    Requests.Enqueue(request);
    var uri = request.RequestUri!;
    if (uri.Host == "api.pureapk.com") {
      if (FailAnswer) throw new HttpRequestException("No connection.");
      var answer = new HttpResponseMessage(AnswerStatus) { Content = new ByteArrayContent(Answer), RequestMessage = request };
      answer.Content.Headers.ContentType = new MediaTypeHeaderValue(AnswerType);
      return Task.FromResult(answer);
    }

    Interlocked.Increment(ref Downloads);
    if (FailDownload) throw new HttpRequestException("The connection closed.");
    var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(File), RequestMessage = request };
    response.Content.Headers.ContentType = new MediaTypeHeaderValue(FileType);
    response.Content.Headers.ContentLength = FileLength ?? File.Length;
    return Task.FromResult(response);
  }
}

/// <summary>A client factory that gives clients with the fake handler.</summary>
internal sealed class FakeHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory {
  public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
}

/// <summary>A fake site for the saved source tests.</summary>
internal sealed class FakeSiteHandler : HttpMessageHandler {
  public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
  public string Type { get; set; } = "application/vnd.android.package-archive";
  public byte[] File { get; set; } = [];
  public Uri? FinalAddress { get; set; }
  public List<Uri> Requests { get; } = [];

  protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
    Requests.Add(request.RequestUri!);
    if (FinalAddress is not null) request.RequestUri = FinalAddress;
    var response = new HttpResponseMessage(Status) { Content = new ByteArrayContent(File), RequestMessage = request };
    response.Content.Headers.ContentType = new MediaTypeHeaderValue(Type);
    return Task.FromResult(response);
  }
}

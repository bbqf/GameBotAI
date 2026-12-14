using System.Globalization;
using GameBot.Domain.Installs;

namespace GameBot.Service.Services.GameInstall;

/// <summary>
/// The streamed download of a game file to disk, with the percent text and the size limit (feature 230, research.md R-011).
/// The caller checks the answer before the copy starts.
/// </summary>
internal static class StreamedDownload {
  /// <summary>Downloads the address to the path.</summary>
  /// <param name="context">The job. Gets the percent text.</param>
  /// <param name="client">The HTTP client.</param>
  /// <param name="address">The address.</param>
  /// <param name="path">The target file.</param>
  /// <param name="maxBytes">The largest size.</param>
  /// <param name="check">Gives an error for an answer that the caller refuses, or null.</param>
  /// <param name="knownSize">The size that the caller knows, or null.</param>
  /// <param name="ct">Cancels the download.</param>
  public static async Task RunAsync(
      InstallJobContext context, HttpClient client, Uri address, string path, long maxBytes,
      Func<HttpResponseMessage, InstallJobFailedException?> check, long? knownSize, CancellationToken ct) {
    if (knownSize > maxBytes) throw TooLarge(knownSize.Value);
    context.SetState(InstallStates.Downloading, "Downloading");
    try {
      using var response = await client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
      if (check(response) is { } refused) throw refused;

      var total = response.Content.Headers.ContentLength ?? knownSize;
      if (total > maxBytes) throw TooLarge(total.Value);

      var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
      await using (input.ConfigureAwait(false)) {
        var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await using (output.ConfigureAwait(false)) {
          var buffer = new byte[81920];
          long done = 0;
          var lastPercent = -1;
          int n;
          while ((n = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0) {
            done += n;
            if (done > maxBytes) throw TooLarge(done);
            await output.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
            if (total is > 0) {
              var percent = (int)(done * 100 / total.Value);
              if (percent != lastPercent) {
                lastPercent = percent;
                context.SetStateText($"Downloading {percent.ToString(CultureInfo.InvariantCulture)}%");
              }
            }
          }
        }
      }
    }
    catch (HttpRequestException ex) {
      throw new InstallJobFailedException(InstallErrorCodes.DownloadFailed, ex.Message);
    }
    catch (IOException ex) {
      throw new InstallJobFailedException(InstallErrorCodes.DownloadFailed, ex.Message);
    }
    catch (TaskCanceledException ex) when (!ct.IsCancellationRequested) {
      throw new InstallJobFailedException(InstallErrorCodes.DownloadFailed, "The download stopped: " + ex.Message);
    }
  }

  /// <summary>True when the answer is a web page and not a file.</summary>
  public static bool IsWebPage(HttpResponseMessage response) =>
    response?.Content.Headers.ContentType?.MediaType is { } type && type.Contains("html", StringComparison.OrdinalIgnoreCase);

  /// <summary>The HTTP status as text.</summary>
  public static string Status(HttpResponseMessage response) => ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);

  private static InstallJobFailedException TooLarge(long size) =>
    new(InstallErrorCodes.DownloadTooLarge, $"The download has {size.ToString(CultureInfo.InvariantCulture)} bytes.");
}

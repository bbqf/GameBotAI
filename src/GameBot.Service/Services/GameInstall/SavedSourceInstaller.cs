using GameBot.Domain.Installs;
using GameBot.Emulator.ApkPure;
using GameBot.Emulator.Packages;

namespace GameBot.Service.Services.GameInstall;

/// <summary>
/// Advanced: the install from a saved external source (feature 230, US3, FR-050 to FR-052). The runner downloads only
/// from the saved address: its HTTP client follows no redirect. The fingerprint of the source is trusted for this
/// source only.
/// </summary>
internal sealed class SavedSourceInstaller(IHttpClientFactory http, IInstallSourceRepository sources, PackageVerifyAndInstall verify) : IInstallSourceRunner {
  /// <summary>The name of the HTTP client. It follows no redirect.</summary>
  public const string HttpClientName = "saved-source";

  public string SourceType => InstallSourceTypes.SavedSource;

  /// <summary>The largest download. Tests make it small.</summary>
  public long MaxDownloadBytes { get; set; } = ApkPureApi.MaxDownloadBytes;

  public Task<InstallApiError?> ValidateRequestAsync(StartInstallRequest request, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(request);
    return Task.FromResult(sources.Find(request.SavedSourceId ?? string.Empty) is null
      ? InstallApiError.FromCode(404, InstallErrorCodes.SavedSourceMissing)
      : null);
  }

  public async Task RunAsync(InstallJobContext context, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(context);
    // The job reads the source at start. A later change or delete does not change this job.
    var source = sources.Find(context.Job.SavedSourceId ?? string.Empty)
      ?? throw new InstallJobFailedException(InstallErrorCodes.SavedSourceMissing, context.Job.SavedSourceId);
    var address = new Uri(source.DownloadUrl);

    Directory.CreateDirectory(context.TempFolder);
    var isArchive = address.AbsolutePath.EndsWith(".xapk", StringComparison.OrdinalIgnoreCase)
      || address.AbsolutePath.EndsWith(".apkm", StringComparison.OrdinalIgnoreCase);
    var path = Path.Combine(context.TempFolder, isArchive ? "download" + Path.GetExtension(address.AbsolutePath) : "download.apk");

    using (var client = http.CreateClient(HttpClientName)) {
      await StreamedDownload.RunAsync(context, client, address, path, MaxDownloadBytes, response => Check(response, address), null, ct).ConfigureAwait(false);
    }

    PackageFileSet files;
    try {
      files = PackageArchiveExtractor.IsArchive(path)
        ? await PackageArchiveExtractor.ExtractAsync(path, Path.Combine(context.TempFolder, "files"), ct).ConfigureAwait(false)
        : new PackageFileSet { Files = [new PackageFile(path, ApkReader.Read(path))] };
    }
    catch (PackageReadException ex) {
      throw new InstallJobFailedException(ex.ErrorCode, ex.Message);
    }

    var extra = source.CertificateSha256 is { } sha ? new[] { sha } : null;
    await verify.RunAsync(context, files, "Saved source: " + source.Name, extra, ct).ConfigureAwait(false);
  }

  private static InstallJobFailedException? Check(HttpResponseMessage response, Uri saved) {
    var final = response.RequestMessage?.RequestUri ?? saved;
    if (final.Scheme != Uri.UriSchemeHttps || !string.Equals(final.Host, saved.Host, StringComparison.OrdinalIgnoreCase)) {
      return Refused($"The download moved to {final.Scheme}://{final.Host}. GameBot downloads only from the saved address.");
    }

    if ((int)response.StatusCode is >= 300 and < 400) {
      return Refused($"HTTP {StreamedDownload.Status(response)}: the site sends the download to another address. GameBot downloads only from the saved address.");
    }

    if (!response.IsSuccessStatusCode) return Refused($"HTTP {StreamedDownload.Status(response)}");
    if (StreamedDownload.IsWebPage(response)) return Refused("The site gave a web page, not a game file.");
    return null;
  }

  private static InstallJobFailedException Refused(string details) => new(InstallErrorCodes.DownloadRefused, details);
}

using System.Globalization;
using GameBot.Domain.Installs;
using GameBot.Emulator.ApkPure;
using GameBot.Emulator.Packages;

namespace GameBot.Service.Services.GameInstall;

/// <summary>
/// "Install without Google" (feature 230, US2, research.md R-011, R-008a): the catalog gamepack offer, the download from
/// APKPure, the archive extraction, then <see cref="PackageVerifyAndInstall"/>. The jobs of one run share one download,
/// one gamepack answer, and one risk answer.
/// </summary>
internal sealed class ApkPureInstaller : IInstallSourceRunner {
  /// <summary>The name of the HTTP client. It follows no redirect to <c>http</c>.</summary>
  public const string HttpClientName = "apkpure";

  /// <summary>The source text of the certificate check.</summary>
  public const string SourceLabel = "APKPure";

  private readonly IHttpClientFactory _http;
  private readonly PackageVerifyAndInstall _verify;
  private readonly ITrustedGameCertificateStore _trust;
  private readonly ICatalogGamepackOffer? _offer;

  public ApkPureInstaller(IHttpClientFactory http, PackageVerifyAndInstall verify, ITrustedGameCertificateStore trust, ICatalogGamepackOffer? offer = null) {
    _http = http ?? throw new ArgumentNullException(nameof(http));
    _verify = verify ?? throw new ArgumentNullException(nameof(verify));
    _trust = trust ?? throw new ArgumentNullException(nameof(trust));
    _offer = offer;
  }

  public string SourceType => InstallSourceTypes.ApkPure;

  /// <summary>The time limit of the gamepack offer (FR-039). Tests make it short.</summary>
  public TimeSpan GamepackDecisionLimit { get; set; } = TimeSpan.FromMinutes(30);

  /// <summary>The largest download. Tests make it small.</summary>
  public long MaxDownloadBytes { get; set; } = ApkPureApi.MaxDownloadBytes;

  public async Task RunAsync(InstallJobContext context, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(context);
    var packageName = context.Job.PackageName;

    await OfferGamepackAsync(context, packageName, ct).ConfigureAwait(false);
    var files = await GetFilesAsync(context, packageName, ct).ConfigureAwait(false);
    await _verify.RunAsync(context, files, SourceLabel, null, ct).ConfigureAwait(false);
  }

  // FR-039: with no trusted fingerprint for the package, offer the catalog gamepack first. One answer for the run.
  private async Task OfferGamepackAsync(InstallJobContext context, string packageName, CancellationToken ct) {
    if (_offer is null || _trust.List(packageName).Any(e => e.IsTrusted)) return;
    lock (context.Run.Lock) {
      if (context.Run.GamepackDecision is not null) return;
    }

    context.SetState(InstallStates.Checking, "Looking for the game data in the catalog");
    var offered = await _offer.FindAsync(packageName, ct).ConfigureAwait(false);
    if (offered is null) return;

    var decision = await context.WaitForDecisionAsync(InstallStates.AwaitingGamepackDecision, GamepackDecisionLimit, j => j with { OfferedGamepack = offered }, ct).ConfigureAwait(false);
    if (decision is null) {
      throw new InstallJobFailedException(InstallErrorCodes.GamepackDecisionTimedOut, details: null) { EndState = InstallStates.Cancelled };
    }

    lock (context.Run.Lock) context.Run.GamepackDecision = decision.Accepted;
    if (!decision.Accepted) return;

    context.SetState(InstallStates.Checking, $"Getting the gamepack {offered.Name} {offered.Version} from the catalog");
    var failure = await _offer.InstallAsync(offered, ct).ConfigureAwait(false);
    if (failure is not null) throw new InstallJobFailedException(InstallErrorCodes.GamepackInstallFailed, failure);
  }

  private sealed record SharedDownload(PackageFileSet Files, ApkPureDownload Download);

  // R-008a: the first job of the run downloads to <data>\installs\tmp\run-<runId>. The next jobs use the same files.
  private async Task<PackageFileSet> GetFilesAsync(InstallJobContext context, string packageName, CancellationToken ct) {
    lock (context.Run.Lock) {
      if (context.Run.RunnerState is SharedDownload shared) {
        context.Update(j => j with { DownloadedVersionName = shared.Download.VersionName ?? shared.Files.Base.Info.VersionName });
        return shared.Files;
      }
    }

    var folder = Path.Combine(Path.GetDirectoryName(context.TempFolder) ?? context.TempFolder, "run-" + context.Job.RunId);
    lock (context.Run.Lock) context.Run.SharedFileFolder = folder;
    Directory.CreateDirectory(folder);

    context.SetState(InstallStates.Downloading, "Asking the download service");
    var abis = await context.Shell.GetAbiListAsync(ct).ConfigureAwait(false);
    var client = _http.CreateClient(HttpClientName);
    var download = await AskAsync(client, packageName, abis.Count > 0 ? string.Join(',', abis) : ApkPureApi.DefaultAbis, ct).ConfigureAwait(false);
    context.Update(j => j with { DownloadedVersionName = download.VersionName });

    var path = Path.Combine(folder, download.FileName);
    await DownloadAsync(context, client, download, path, ct).ConfigureAwait(false);

    PackageFileSet files;
    try {
      files = download.IsXapk
        ? await PackageArchiveExtractor.ExtractAsync(path, Path.Combine(folder, "files"), ct).ConfigureAwait(false)
        : new PackageFileSet { Files = [new PackageFile(path, ApkReader.Read(path))] };
    }
    catch (PackageReadException ex) {
      throw new InstallJobFailedException(ex.ErrorCode, ex.Message);
    }

    lock (context.Run.Lock) context.Run.RunnerState = new SharedDownload(files, download);
    return files;
  }

  private static async Task<ApkPureDownload> AskAsync(HttpClient client, string packageName, string abis, CancellationToken ct) {
    using var request = new HttpRequestMessage(HttpMethod.Get, ApkPureApi.VersionRequest(packageName));
    request.Headers.TryAddWithoutValidation(ApkPureApi.ClientVersionHeader, ApkPureApi.ClientVersion);
    request.Headers.TryAddWithoutValidation(ApkPureApi.SdkHeader, ApkPureApi.Sdk);
    request.Headers.TryAddWithoutValidation(ApkPureApi.AbisHeader, abis);
    request.Headers.TryAddWithoutValidation(ApkPureApi.GooglePlayHeader, ApkPureApi.GooglePlay);
    try {
      using var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
      if (!response.IsSuccessStatusCode) {
        throw Unavailable($"The download service gave HTTP {((int)response.StatusCode).ToString(CultureInfo.InvariantCulture)}.");
      }

      if (response.Content.Headers.ContentType?.MediaType is { } type && type.Contains("html", StringComparison.OrdinalIgnoreCase)) {
        throw Unavailable("The download service gave a web page, not an answer.");
      }

      var bytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
      return ApkPureAnswerParser.Parse(bytes, out var reason) ?? throw Unavailable(reason);
    }
    catch (HttpRequestException ex) {
      throw Unavailable("The download service did not answer: " + ex.Message);
    }
    catch (TaskCanceledException ex) when (!ct.IsCancellationRequested) {
      throw Unavailable("The download service did not answer in time: " + ex.Message);
    }
  }

  private Task DownloadAsync(InstallJobContext context, HttpClient client, ApkPureDownload download, string path, CancellationToken ct) =>
    StreamedDownload.RunAsync(context, client, download.Address, path, MaxDownloadBytes, response => {
      var final = response.RequestMessage?.RequestUri ?? download.Address;
      if (!ApkPureApi.IsAllowedDownload(final)) {
        return Unavailable($"The download moved to {final.Scheme}://{final.Host}, which is not an allowed https host.");
      }

      if (!response.IsSuccessStatusCode) return Unavailable($"The download gave HTTP {StreamedDownload.Status(response)}.");
      return StreamedDownload.IsWebPage(response) ? Unavailable("The download gave a web page, not a game file.") : null;
    }, download.SizeBytes, ct);

  private static InstallJobFailedException Unavailable(string details) => new(InstallErrorCodes.DownloadServiceUnavailable, details);

}

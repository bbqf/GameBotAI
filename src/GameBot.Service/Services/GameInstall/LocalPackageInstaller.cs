using GameBot.Domain.Installs;
using GameBot.Emulator.Packages;

namespace GameBot.Service.Services.GameInstall;

/// <summary>
/// Advanced: the install from the package folder (feature 230, US3, FR-041 to FR-048). One file, a split set, or one
/// <c>.apkm</c> or <c>.xapk</c> archive. Then <see cref="PackageVerifyAndInstall"/>.
/// </summary>
internal sealed class LocalPackageInstaller(PackageFolderService folder, PackageVerifyAndInstall verify) : IInstallSourceRunner {
  public string SourceType => InstallSourceTypes.Local;

  /// <summary>The source text of the certificate check.</summary>
  public static string SourceLabel(IReadOnlyList<string> names) => "Package folder: " + string.Join(", ", names);

  public Task<InstallApiError?> ValidateRequestAsync(StartInstallRequest request, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(request);
    var bad = (request.FileNames ?? []).FirstOrDefault(n => !folder.IsInFolder(n));
    return Task.FromResult(bad is null && request.FileNames is not null
      ? null
      : InstallApiError.FromCode(400, InstallErrorCodes.FileOutsideFolder));
  }

  public async Task RunAsync(InstallJobContext context, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(context);
    var names = context.Job.FileNames;
    context.SetState(InstallStates.Verifying, "Reading the game files");
    var paths = names.Select(folder.ResolveFile).ToList();
    var archives = paths.Where(PackageArchiveExtractor.IsArchive).ToList();
    if (archives.Count > 0 && paths.Count > 1) {
      throw new InstallJobFailedException(InstallErrorCodes.SplitSetInvalid, "Select one archive, or package files with no archive.");
    }

    PackageFileSet files;
    try {
      if (archives.Count == 1) {
        files = await PackageArchiveExtractor.ExtractAsync(archives[0], Path.Combine(context.TempFolder, "files"), ct).ConfigureAwait(false);
      }
      else {
        files = new PackageFileSet { Files = paths.Select(p => new PackageFile(p, ApkReader.Read(p))).ToList() };
      }
    }
    catch (PackageReadException ex) {
      throw new InstallJobFailedException(ex.ErrorCode, ex.Message);
    }

    await verify.RunAsync(context, files, SourceLabel(names), null, ct).ConfigureAwait(false);
  }
}

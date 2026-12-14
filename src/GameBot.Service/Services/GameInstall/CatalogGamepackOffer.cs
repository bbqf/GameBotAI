using GameBot.Domain.Gamepacks;
using GameBot.Domain.Gamepacks.Catalog;
using GameBot.Domain.Installs;

namespace GameBot.Service.Services.GameInstall;

/// <summary>The catalog gamepack offer of "Install without Google" (feature 230, FR-039, research.md R-012).</summary>
internal interface ICatalogGamepackOffer {
  /// <summary>
  /// Gives the catalog gamepack for the package that is not installed at its newest version, or null. A catalog that is
  /// not configured, not available, or an old index with no <c>gamePackages</c> gives null.
  /// </summary>
  Task<OfferedGamepack?> FindAsync(string packageName, CancellationToken ct);

  /// <summary>Installs the gamepack from the catalog, with the origin <c>catalog</c>. Gives null, or the reason of the failure.</summary>
  Task<string?> InstallAsync(OfferedGamepack gamepack, CancellationToken ct);
}

/// <summary>The offer with the catalog service of feature 147.</summary>
internal sealed class CatalogGamepackOffer(GamepackCatalogService catalog) : ICatalogGamepackOffer {
  public async Task<OfferedGamepack?> FindAsync(string packageName, CancellationToken ct) {
    try {
      var match = await catalog.FindGamepackForPackageAsync(packageName, ct).ConfigureAwait(false);
      return match is null ? null : new OfferedGamepack(match.Name, match.Version);
    }
    catch (CatalogException) {
      return null;
    }
  }

  public async Task<string?> InstallAsync(OfferedGamepack gamepack, CancellationToken ct) {
    ArgumentNullException.ThrowIfNull(gamepack);
    try {
      var outcome = await catalog.InstallAsync(gamepack.Name, gamepack.Version, new GamepackInstallOptions(DryRun: false), ct).ConfigureAwait(false);
      if (outcome.Status == GamepackInstallStatus.Ok) return null;
      var problems = string.Join("\n", outcome.Problems.Select(p => p.Message));
      return $"The gamepack install gave the status {outcome.Status}. {outcome.ErrorMessage}\n{problems}".Trim();
    }
    catch (CatalogException ex) {
      return $"The catalog gave the error {ex.Code}: {ex.Message}";
    }
  }
}

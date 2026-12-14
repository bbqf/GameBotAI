#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Domain.Gamepacks;
using GameBot.Domain.Gamepacks.Catalog;
using GameBot.Domain.Installs;
using GameBot.Service.Services.GameInstall;
using Xunit;

namespace GameBot.UnitTests.Gamepacks;

/// <summary>Feature 230: the catalog index member <c>gamePackages</c> and the search for the gamepack of a game.</summary>
public sealed class GamepackCatalogGamePackagesTests : IDisposable {
  private const string Pkg = "com.global.ztmslg";
  private readonly GamepackTestKit _kit = new();
  private readonly FileTrustedGameCertificateStore _trust;
  private readonly GamepackService _service;
  private readonly GamepackCatalogSettingsStore _settings;
  private readonly GamepackCatalogService _catalog;
  private readonly string _folder;

  public GamepackCatalogGamePackagesTests() {
    _trust = new FileTrustedGameCertificateStore(_kit.Root);
    _service = new GamepackService(_kit.Sequences, _kit.Commands, _kit.Images, _kit.Store, _kit.Validator, _kit.Applier, trustedCertificates: _trust);
    _settings = new GamepackCatalogSettingsStore(_kit.Root);
    var options = new CatalogOptions();
    _catalog = new GamepackCatalogService(new GamepackCatalogSourceFactory(_settings, () => new HttpClient(), options), _service, options);
    _folder = Path.Combine(_kit.Root, "catalog");
  }

  public void Dispose() {
    _service.Dispose();
    _kit.Dispose();
  }

  private static string PackWithGame(string name, string version) =>
    GamepackGamesMemberTests.PackWithGames(name, version, new[] { new { packageName = Pkg, trustedCertificateSha256 = new[] { string.Join(':', Enumerable.Repeat("AA", 32)) } } });

  private void Publish(CatalogFixture fixture) {
    fixture.WriteTo(_folder);
    _settings.Save(_folder, allowInsecure: false, token: null);
  }

  private static IReadOnlyList<string> PackagesOf(string index) => GamepackCatalogIndexParser.Parse(index).Single().GamePackages ?? [];

  private static string Index(object? gamePackages) {
    var pack = new Dictionary<string, object?> { ["name"] = "pns", ["versions"] = new[] { new { version = "1.0", file = "pns/1.0/pns.gamepack.json" } } };
    if (gamePackages is not null) pack["gamePackages"] = gamePackages;
    return System.Text.Json.JsonSerializer.Serialize(new { formatVersion = 1, gamepacks = new[] { pack } });
  }

  [Fact]
  public void AnIndexWithNoMemberStaysValid() {
    PackagesOf(Index(null)).Should().BeEmpty();
  }

  [Fact]
  public void ReadsTheValidValues() {
    PackagesOf(Index(new[] { Pkg, "com.other.game" })).Should().Equal(Pkg, "com.other.game");
  }

  [Fact]
  public void IgnoresABadValue() {
    PackagesOf(Index(new object[] { Pkg, "bad name; rm", 42 })).Should().Equal(Pkg);
  }

  [Fact]
  public void IgnoresMoreThanTwentyValues() {
    PackagesOf(Index(Enumerable.Range(0, 21).Select(i => $"com.game.g{i}").ToArray())).Should().BeEmpty();
  }

  [Fact]
  public async Task TheListShowsTheMember() {
    Publish(new CatalogFixture().Add("pns", "1.0", PackWithGame("pns", "1.0")).WithGamePackages("pns", Pkg));

    var item = (await _catalog.ListAsync()).Single();

    item.GamePackages.Should().Equal(Pkg);
  }

  [Fact]
  public async Task FindsTheNewestVersionOfAGamepackThatIsNotInstalled() {
    Publish(new CatalogFixture()
      .Add("pns", "1.0", PackWithGame("pns", "1.0"))
      .Add("pns", "1.2", PackWithGame("pns", "1.2"))
      .WithGamePackages("pns", Pkg)
      .Add("other", "1.0", PackWithGame("other", "1.0")));

    var match = await _catalog.FindGamepackForPackageAsync(Pkg);

    match.Should().Be(new CatalogGamepackMatch("pns", "1.2", null));
    (await _catalog.FindGamepackForPackageAsync("com.unknown.game")).Should().BeNull();
  }

  [Fact]
  public async Task GivesNoMatchWhenTheNewestVersionIsInstalled() {
    Publish(new CatalogFixture().Add("pns", "1.0", PackWithGame("pns", "1.0")).WithGamePackages("pns", Pkg));
    await _catalog.InstallAsync("pns", "1.0", dryRun: false);

    (await _catalog.FindGamepackForPackageAsync(Pkg)).Should().BeNull();
  }

  [Fact]
  public async Task TheOfferInstallsWithTheOriginCatalog() {
    Publish(new CatalogFixture().Add("pns", "1.0", PackWithGame("pns", "1.0")).WithGamePackages("pns", Pkg));
    var offer = new CatalogGamepackOffer(_catalog);

    var offered = await offer.FindAsync(Pkg, CancellationToken.None);
    var failure = await offer.InstallAsync(offered!, CancellationToken.None);

    offered.Should().Be(new OfferedGamepack("pns", "1.0"));
    failure.Should().BeNull();
    var entry = _trust.List(Pkg).Should().ContainSingle().Subject;
    entry.Origin.Should().Be(TrustedCertificateOrigins.Catalog);
    entry.IsTrusted.Should().BeTrue();
  }

  [Fact]
  public async Task TheOfferGivesNothingWhenTheCatalogIsNotConfigured() {
    (await new CatalogGamepackOffer(_catalog).FindAsync(Pkg, CancellationToken.None)).Should().BeNull();
  }

  [Fact]
  public async Task TheOfferGivesTheReasonOfAFailedInstall() {
    Publish(new CatalogFixture().Add("pns", "1.0", PackWithGame("pns", "1.0")).WithGamePackages("pns", Pkg));
    var offer = new CatalogGamepackOffer(_catalog);

    var failure = await offer.InstallAsync(new OfferedGamepack("pns", "9.9"), CancellationToken.None);

    failure.Should().Contain("entry_not_listed");
  }
}

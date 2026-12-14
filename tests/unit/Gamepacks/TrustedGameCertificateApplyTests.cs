#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Domain.Gamepacks;
using GameBot.Domain.Installs;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GameBot.UnitTests.Gamepacks;

/// <summary>Feature 230: the trusted fingerprint store and the hook after each gamepack apply.</summary>
public sealed class TrustedGameCertificateApplyTests : IDisposable {
  private const string Pkg = "com.global.ztmslg";
  private static readonly string ShaA = string.Join(':', Enumerable.Repeat("AA", 32));
  private static readonly string ShaB = string.Join(':', Enumerable.Repeat("BB", 32));
  private readonly GamepackTestKit _kit = new();
  private readonly FileTrustedGameCertificateStore _store;
  private readonly GamepackService _service;

  public TrustedGameCertificateApplyTests() {
    _store = new FileTrustedGameCertificateStore(_kit.Root);
    _service = new GamepackService(_kit.Sequences, _kit.Commands, _kit.Images, _kit.Store, _kit.Validator, _kit.Applier, trustedCertificates: _store);
  }

  public void Dispose() {
    _service.Dispose();
    _kit.Dispose();
  }

  private static string Pack(string name, string version, params string[] shas) =>
    GamepackGamesMemberTests.PackWithGames(name, version, shas.Length == 0 ? null : new[] { new { packageName = Pkg, trustedCertificateSha256 = shas } });

  private async Task Install(string json, string? origin = null) {
    var outcome = await _service.InstallAsync(json, new GamepackInstallOptions(Origin: origin));
    outcome.Status.Should().Be(GamepackInstallStatus.Ok, string.Join("; ", outcome.Problems.Select(p => p.Message)));
  }

  [Fact]
  public async Task AnInstallWritesTheEntriesWithTheStatusAndTheOrigin() {
    await Install(Pack("pns", "1.0", ShaA));

    var entry = _store.List(Pkg).Should().ContainSingle().Subject;
    entry.Sha256.Should().Be(ShaA);
    entry.GamepackName.Should().Be("pns");
    entry.GamepackVersion.Should().Be("1.0");
    entry.SignatureStatus.Should().Be("not_checked");
    entry.Origin.Should().Be(TrustedCertificateOrigins.File);
    entry.IsTrusted.Should().BeFalse();
    File.Exists(Path.Combine(_kit.Root, "config", "trusted-game-certificates.json")).Should().BeTrue();
  }

  [Fact]
  public async Task TheCatalogInstallRecordsTheOriginCatalog() {
    await Install(Pack("pns", "1.0", ShaA), TrustedCertificateOrigins.Catalog);

    var entry = _store.List(Pkg).Single();
    entry.Origin.Should().Be(TrustedCertificateOrigins.Catalog);
    entry.IsTrusted.Should().BeTrue();
  }

  [Fact]
  public async Task ADryRunWritesNothing() {
    await _service.InstallAsync(Pack("pns", "1.0", ShaA), new GamepackInstallOptions(DryRun: true));

    _store.List().Should().BeEmpty();
  }

  [Fact]
  public async Task AnUpdateReplacesTheEntriesOfTheSameGamepackOnly() {
    await Install(Pack("pns", "1.0", ShaA));
    await Install(GamepackGamesMemberTests.PackWithGames("other", "1.0", new[] { new { packageName = "com.other.game", trustedCertificateSha256 = new[] { ShaA } } }));

    await Install(Pack("pns", "2.0", ShaB));

    _store.List(Pkg).Should().ContainSingle().Which.Sha256.Should().Be(ShaB);
    _store.List("com.other.game").Should().ContainSingle().Which.GamepackName.Should().Be("other");
  }

  [Fact]
  public async Task ARollbackWritesTheEntriesOfTheRestoredVersionWithItsOrigin() {
    await Install(Pack("pns", "1.0", ShaA), TrustedCertificateOrigins.Catalog);
    await Install(Pack("pns", "2.0", ShaB));

    var rolled = await _service.RollbackAsync("pns");

    rolled.Status.Should().Be(GamepackRollbackStatus.RolledBack);
    var entry = _store.List(Pkg).Should().ContainSingle().Subject;
    entry.Sha256.Should().Be(ShaA);
    entry.GamepackVersion.Should().Be("1.0");
    entry.Origin.Should().Be(TrustedCertificateOrigins.Catalog);
  }

  [Fact]
  public async Task AGamepackWithNoMemberRemovesItsOldEntries() {
    await Install(Pack("pns", "1.0", ShaA));

    await Install(Pack("pns", "2.0"));

    _store.List(Pkg).Should().BeEmpty();
  }

  [Fact]
  public async Task ARemovalRemovesTheEntriesOfTheGamepackOnly() {
    await Install(Pack("pns", "1.0", ShaA), TrustedCertificateOrigins.Catalog);
    await Install(GamepackGamesMemberTests.PackWithGames("other", "1.0", new[] { new { packageName = "com.other.game", trustedCertificateSha256 = new[] { ShaB } } }));

    var removed = await _service.RemoveAsync("pns");

    removed.Status.Should().Be(GamepackRemoveStatus.Removed);
    _store.List(Pkg).Should().BeEmpty();
    _store.List("com.other.game").Should().ContainSingle();
  }

  [Fact]
  public void ADamagedStoreFileGivesAnEmptyListAndAWarning() {
    var root = Path.Combine(_kit.Root, "damaged");
    Directory.CreateDirectory(Path.Combine(root, "config"));
    File.WriteAllText(Path.Combine(root, "config", "trusted-game-certificates.json"), "{ not json");
    var logger = new ListLogger();

    var store = new FileTrustedGameCertificateStore(root, logger);

    store.List().Should().BeEmpty();
    logger.Warnings.Should().ContainSingle().Which.Should().Contain("damaged");
  }

  [Fact]
  public void TheStoreKeepsItsEntriesAfterARestart() {
    _store.ReplaceForGamepack("pns", [new TrustedGameCertificate { PackageName = Pkg, Sha256 = ShaA, GamepackName = "pns", GamepackVersion = "1.0", SignatureStatus = "valid" }]);

    var again = new FileTrustedGameCertificateStore(_kit.Root);

    again.List(Pkg).Should().ContainSingle().Which.IsTrusted.Should().BeTrue();
    again.FindTrust("PNS", "1.0").Should().Be(("valid", TrustedCertificateOrigins.File));
  }

  private sealed class ListLogger : ILogger<FileTrustedGameCertificateStore> {
    public List<string> Warnings { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) {
      if (logLevel == LogLevel.Warning) Warnings.Add(formatter(state, exception));
    }
  }
}

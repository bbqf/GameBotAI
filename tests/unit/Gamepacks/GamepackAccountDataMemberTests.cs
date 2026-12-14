#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Domain.AccountBackups;
using GameBot.Domain.Gamepacks;
using Xunit;

namespace GameBot.UnitTests.Gamepacks;

/// <summary>Feature 231: the gamepack member <c>accountData</c> and the declaration hook after each apply.</summary>
public sealed class GamepackAccountDataMemberTests : IDisposable {
  private const string Pkg = "com.global.ztmslg";
  private readonly GamepackTestKit _kit = new();
  private readonly FileAccountDataDeclarationStore _store;
  private readonly GamepackService _service;

  public GamepackAccountDataMemberTests() {
    _store = new FileAccountDataDeclarationStore(_kit.Root);
    _service = new GamepackService(_kit.Sequences, _kit.Commands, _kit.Images, _kit.Store, _kit.Validator, _kit.Applier, accountData: _store);
  }

  public void Dispose() {
    _service.Dispose();
    _kit.Dispose();
  }

  private static string Pack(string version, params object[] paths) =>
    GamepackGamesMemberTests.PackWithGames("pns", version, new[] { new { packageName = Pkg, accountData = new { paths } } });

  private async Task<List<GamepackProblem>> ProblemsOf(string json) {
    var parsed = GamepackFileSerializer.Parse(json);
    var result = await _kit.Validator.ValidateAsync(parsed.File!, parsed.Problems);
    return result.Problems.Where(p => p.ObjectType == GamepackObjectTypes.Game).ToList();
  }

  private async Task Install(string json) {
    var outcome = await _service.InstallAsync(json, new GamepackInstallOptions());
    outcome.Status.Should().Be(GamepackInstallStatus.Ok, string.Join("; ", outcome.Problems.Select(p => p.Message)));
  }

  [Fact]
  public async Task TheSerializerReadsAndWritesTheMember() {
    var json = Pack("1.0", new { location = "private", path = "shared_prefs/a.xml", optional = true });

    var parsed = GamepackFileSerializer.Parse(json);
    var data = parsed.File!.Games.Single().AccountData!;
    data.Paths!.Single().Path.Should().Be("shared_prefs/a.xml");
    data.Paths!.Single().Optional.Should().BeTrue();
    (await ProblemsOf(json)).Should().BeEmpty();

    var again = GamepackFileSerializer.Parse(GamepackFileSerializer.Serialize(parsed.File));
    again.File!.Games.Single().AccountData!.Paths!.Single().Location.Should().Be("private");
  }

  [Fact]
  public void AGamepackWithNoMemberWritesNoMember() {
    var json = GamepackGamesMemberTests.PackWithGames("pns", "1.0", new[] { new { packageName = Pkg, trustedCertificateSha256 = new[] { string.Join(':', Enumerable.Repeat("AA", 32)) } } });
    GamepackFileSerializer.Serialize(GamepackFileSerializer.Parse(json).File!).Should().NotContain("accountData");
  }

  [Fact]
  public async Task TheValidatorRefusesABadPathAnUnknownLocationAndTooManyPaths() {
    (await ProblemsOf(Pack("1.0", new { location = "private", path = "../x" }))).Should().ContainSingle().Which.Message.Should().Contain("not valid");
    (await ProblemsOf(Pack("1.0", new { location = "sdcard", path = "x" }))).Should().ContainSingle().Which.Message.Should().Contain("location");
    var many = Enumerable.Range(0, 21).Select(i => (object)new { location = "shared", path = "f" + i }).ToArray();
    (await ProblemsOf(Pack("1.0", many))).Should().ContainSingle().Which.Message.Should().Contain("1 to 20");
  }

  [Fact]
  public async Task AnApplyWritesTheDeclarationsARollbackRestoresThemAndARemoveDeletesThem() {
    await Install(Pack("1.0", new { location = "private", path = "shared_prefs/old.xml" }));
    _store.GetEffective(Pkg)!.Paths.Single().Path.Should().Be("shared_prefs/old.xml");

    await Install(Pack("2.0", new { location = "private", path = "shared_prefs/new.xml" }));
    _store.GetEffective(Pkg)!.Paths.Single().Path.Should().Be("shared_prefs/new.xml");

    (await _service.RollbackAsync("pns")).Status.Should().Be(GamepackRollbackStatus.RolledBack);
    _store.GetEffective(Pkg)!.Paths.Single().Path.Should().Be("shared_prefs/old.xml");

    (await _service.RemoveAsync("pns")).Status.Should().Be(GamepackRemoveStatus.Removed);
    _store.GetEffective(Pkg)!.Source.Should().Be(AccountDataSources.BuiltIn);
  }
}

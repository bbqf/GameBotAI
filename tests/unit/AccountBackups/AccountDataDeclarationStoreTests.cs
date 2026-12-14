#pragma warning disable CA1849 // test code
using FluentAssertions;
using GameBot.Domain.AccountBackups;
using Xunit;

namespace GameBot.UnitTests.AccountBackups;

public sealed class AccountDataDeclarationStoreTests : IDisposable {
  private readonly string _root = Path.Combine(Path.GetTempPath(), "gb-acc-decl-" + Guid.NewGuid().ToString("N"));

  public void Dispose() {
    if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
  }

  private static AccountDataDeclaration Pack(string version, string path = "shared_prefs/a.xml") => new() {
    PackageName = BuiltInAccountDataDeclarations.PuzzlesAndSurvivalPackage,
    Source = AccountDataSources.Gamepack,
    GamepackName = "pns-pack",
    GamepackVersion = version,
    Paths = [new AccountDataPath { Location = AccountDataLocations.Private, Path = path }]
  };

  [Fact]
  public void TheBuiltInDeclarationHasThePnsPaths() {
    var pns = BuiltInAccountDataDeclarations.Find("com.global.ztmslg")!;
    pns.Paths.Should().HaveCount(2);
    pns.Paths[0].Should().Be(new AccountDataPath { Location = "private", Path = "shared_prefs/RIVERSDK_LOGIN_SP_STORAGE.xml", Optional = false });
    pns.Paths[1].Should().Be(new AccountDataPath { Location = "shared", Path = "files/river_sdk/river_login_cache_*", Optional = true });
    pns.Paths.Should().OnlyContain(p => AccountDataPathRules.Validate(p.Path) == null);
  }

  [Fact]
  public void GetEffectiveGivesTheBuiltInDeclarationWithNoGamepack() {
    var store = new FileAccountDataDeclarationStore(_root);
    store.GetEffective("com.global.ztmslg")!.Source.Should().Be(AccountDataSources.BuiltIn);
    store.GetEffective("com.unknown").Should().BeNull();
    store.ListEffective().Should().ContainSingle();
  }

  [Fact]
  public void AGamepackDeclarationReplacesTheBuiltInOneAndAnEmptyListRemovesIt() {
    var store = new FileAccountDataDeclarationStore(_root);
    store.ReplaceForGamepack("pns-pack", [Pack("1")]);
    new FileAccountDataDeclarationStore(_root).GetEffective("com.global.ztmslg")!.GamepackVersion.Should().Be("1");

    store.ReplaceForGamepack("pns-pack", []);
    store.GetEffective("com.global.ztmslg")!.Source.Should().Be(AccountDataSources.BuiltIn);
  }

  [Fact]
  public void RestoreVersionGivesBackThePreviousEntries() {
    var store = new FileAccountDataDeclarationStore(_root);
    store.ReplaceForGamepack("pns-pack", [Pack("1", "shared_prefs/old.xml")]);
    store.ReplaceForGamepack("pns-pack", [Pack("2", "shared_prefs/new.xml")]);

    store.RestoreVersion("pns-pack", "1");

    store.GetEffective("com.global.ztmslg")!.Paths[0].Path.Should().Be("shared_prefs/old.xml");
  }

  [Fact]
  public void ADamagedFileGivesAnEmptyStore() {
    Directory.CreateDirectory(Path.Combine(_root, "config"));
    File.WriteAllText(Path.Combine(_root, "config", "account-data-declarations.json"), "{ not json");
    var store = new FileAccountDataDeclarationStore(_root);
    store.GetEffective("com.global.ztmslg")!.Source.Should().Be(AccountDataSources.BuiltIn);
  }
}

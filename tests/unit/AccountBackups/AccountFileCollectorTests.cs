#pragma warning disable CA2007
using FluentAssertions;
using GameBot.Domain.AccountBackups;
using GameBot.Service.Services.AccountBackups;
using Xunit;

namespace GameBot.UnitTests.AccountBackups;

public sealed class AccountFileCollectorTests {
  private static AccountDataDeclaration Declaration(params AccountDataPath[] paths) => new() { PackageName = "com.global.ztmslg", Paths = paths };

  private static FakeAccountShell Shell(params (string Location, string Path)[] files) {
    var shell = new FakeAccountShell("emulator-5554");
    foreach (var f in files) shell.Files[f] = [1];
    return shell;
  }

  [Fact]
  public async Task ExpandsAFixedPathAPatternAndAFolder() {
    var shell = Shell(("private", "shared_prefs/a.xml"), ("private", "shared_prefs/b.xml"),
      ("shared", "files/river_sdk/river_login_cache_GOOGLE_TYPE"), ("shared", "files/river_sdk/river_logs"),
      ("shared", "files/save/one"), ("shared", "files/save/deep/two"));
    var declaration = Declaration(
      new AccountDataPath { Location = "private", Path = "shared_prefs/a.xml" },
      new AccountDataPath { Location = "shared", Path = "files/river_sdk/river_login_cache_*" },
      new AccountDataPath { Location = "shared", Path = "files/save/" });

    var result = await AccountFileCollector.CollectAsync(shell, declaration, CancellationToken.None);

    result.MissingRequired.Should().BeEmpty();
    result.Files.Select(f => f.Path).Should().Equal(
      "shared_prefs/a.xml", "files/river_sdk/river_login_cache_GOOGLE_TYPE", "files/save/deep/two", "files/save/one");
  }

  [Fact]
  public async Task AMissingRequiredPathIsReportedAndAMissingOptionalPathIsNot() {
    var shell = Shell();
    var declaration = Declaration(
      new AccountDataPath { Location = "private", Path = "shared_prefs/a.xml" },
      new AccountDataPath { Location = "shared", Path = "files/x*", Optional = true });

    var result = await AccountFileCollector.CollectAsync(shell, declaration, CancellationToken.None);

    result.MissingRequired.Should().Equal("private:shared_prefs/a.xml");
    result.Files.Should().BeEmpty();
  }

  [Fact]
  public async Task MoreThan200FilesIsAnError() {
    var shell = Shell(Enumerable.Range(0, 201).Select(i => ("shared", "files/f" + i)).ToArray());
    var act = () => AccountFileCollector.CollectAsync(shell, Declaration(new AccountDataPath { Location = "shared", Path = "files/" }), CancellationToken.None);
    (await act.Should().ThrowAsync<AccountJobFailedException>()).Which.ErrorCode.Should().Be(AccountErrorCodes.CopyFailed);
  }
}

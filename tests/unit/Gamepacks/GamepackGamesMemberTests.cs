#pragma warning disable CA2007, CA2000, CA1849
using System.Text.Json;
using FluentAssertions;
using GameBot.Domain.Gamepacks;
using GameBot.Domain.Gamepacks.Signing;
using Xunit;

namespace GameBot.UnitTests.Gamepacks;

/// <summary>Feature 230: the optional gamepack member <c>games</c> with trusted certificate fingerprints.</summary>
public sealed class GamepackGamesMemberTests : IDisposable {
  private static readonly string Hex = string.Concat(Enumerable.Repeat("ab", 32));
  private static readonly string Normal = string.Join(':', Enumerable.Repeat("AB", 32));
  private readonly GamepackTestKit _kit = new();

  public void Dispose() => _kit.Dispose();

  internal static string PackWithGames(string name, string version, object? games) {
    var dict = JsonSerializer.Deserialize<Dictionary<string, object?>>(GamepackTestKit.Pack(name, version))!;
    if (games is not null) dict["games"] = games;
    return JsonSerializer.Serialize(dict);
  }

  private async Task<IReadOnlyList<GamepackProblem>> ProblemsOf(string json) {
    var parsed = GamepackFileSerializer.Parse(json);
    var result = await _kit.Validator.ValidateAsync(parsed.File!, parsed.Problems);
    return result.Problems.Where(p => p.ObjectType == GamepackObjectTypes.Game).ToList();
  }

  [Fact]
  public async Task AFileWithNoMemberStaysValid() {
    var parsed = GamepackFileSerializer.Parse(GamepackTestKit.Pack("pns", "1.0"));

    parsed.File!.Games.Should().BeEmpty();
    (await ProblemsOf(GamepackTestKit.Pack("pns", "1.0"))).Should().BeEmpty();
    GamepackFileSerializer.Serialize(parsed.File).Should().NotContain("\"games\"");
  }

  [Fact]
  public async Task GivesTheNormalFormForLowercaseAndNoSeparators() {
    var json = PackWithGames("pns", "1.0", new[] { new { packageName = "com.global.ztmslg", trustedCertificateSha256 = new[] { Hex } } });

    var parsed = GamepackFileSerializer.Parse(json);

    parsed.File!.Games.Should().ContainSingle().Which.TrustedCertificateSha256.Should().Equal(Normal);
    (await ProblemsOf(json)).Should().BeEmpty();
    GamepackFileSerializer.Serialize(parsed.File).Should().Contain(Normal);
  }

  [Theory]
  [InlineData("com.global.ztmslg; rm -rf /")]
  [InlineData("")]
  [InlineData("1com.bad")]
  public async Task RefusesABadPackageName(string packageName) {
    var json = PackWithGames("pns", "1.0", new[] { new { packageName, trustedCertificateSha256 = new[] { Normal } } });

    (await ProblemsOf(json)).Should().ContainSingle().Which.Message.Should().Contain("not a valid Android package name");
  }

  [Theory]
  [InlineData("AB:CD")]
  [InlineData("not a fingerprint")]
  public async Task RefusesABadFingerprint(string value) {
    var json = PackWithGames("pns", "1.0", new[] { new { packageName = "com.global.ztmslg", trustedCertificateSha256 = new[] { value } } });

    (await ProblemsOf(json)).Should().ContainSingle().Which.Message.Should().Contain("32 hex pairs");
  }

  [Fact]
  public async Task RefusesMoreThanTenFingerprints() {
    var values = Enumerable.Range(0, 11).Select(i => string.Concat(Enumerable.Repeat(i.ToString("x2", System.Globalization.CultureInfo.InvariantCulture), 32))).ToArray();
    var json = PackWithGames("pns", "1.0", new[] { new { packageName = "com.global.ztmslg", trustedCertificateSha256 = values } });

    (await ProblemsOf(json)).Should().ContainSingle().Which.Message.Should().Contain("1 to 10");
  }

  [Fact]
  public async Task RefusesNoFingerprint() {
    var json = PackWithGames("pns", "1.0", new[] { new { packageName = "com.global.ztmslg", trustedCertificateSha256 = Array.Empty<string>() } });

    (await ProblemsOf(json)).Should().ContainSingle().Which.Message.Should().Contain("1 to 10");
  }

  [Fact]
  public void TheSignedHashListCoversTheMember() {
    var without = GamepackContentHasher.Compute(GamepackTestKit.Pack("pns", "1.0"))!;
    var with = GamepackContentHasher.Compute(PackWithGames("pns", "1.0", new[] { new { packageName = "com.global.ztmslg", trustedCertificateSha256 = new[] { Normal } } }))!;
    var changed = GamepackContentHasher.Compute(PackWithGames("pns", "1.0", new[] { new { packageName = "com.global.ztmslg", trustedCertificateSha256 = new[] { Hex } } }))!;

    without.Files.Should().NotContain(f => f.Type == GamepackObjectTypes.Game);
    var entry = with.Files.Should().ContainSingle(f => f.Type == GamepackObjectTypes.Game).Subject;
    entry.Name.Should().Be("com.global.ztmslg");
    changed.Files.Single(f => f.Type == GamepackObjectTypes.Game).Sha256.Should().NotBe(entry.Sha256);
  }
}

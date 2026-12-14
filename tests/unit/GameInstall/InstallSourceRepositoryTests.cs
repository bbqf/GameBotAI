#pragma warning disable CA2007, CA2000, CA1849
using FluentAssertions;
using GameBot.Domain.Installs;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GameBot.UnitTests.GameInstall;

public sealed class InstallSourceRepositoryTests : IDisposable {
  private readonly string _root = Path.Combine(Path.GetTempPath(), "gb-sources-" + Guid.NewGuid().ToString("N"));

  public void Dispose() {
    if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
  }

  private static InstallSourceInput Input(string name = "Mirror", string address = "https://example.org/game.apk", string pkg = "com.global.ztmslg", string? sha = null) =>
    new(name, address, pkg, sha);

  [Theory]
  [InlineData("", "https://example.org/a.apk", "com.a.b", null)]
  [InlineData("Mirror", "http://example.org/a.apk", "com.a.b", null)]
  [InlineData("Mirror", "ftp://example.org/a.apk", "com.a.b", null)]
  [InlineData("Mirror", "example.org/a.apk", "com.a.b", null)]
  [InlineData("Mirror", "https://user:pw@example.org/a.apk", "com.a.b", null)]
  [InlineData("Mirror", "https://example.org/a.apk", "bad name", null)]
  [InlineData("Mirror", "https://example.org/a.apk", "com.a.b", "12:34")]
  public void RefusesBadValues(string name, string address, string pkg, string? sha) {
    InstallSourceRules.Validate(new InstallSourceInput(name, address, pkg, sha), out _).Should().NotBeNull();
  }

  [Fact]
  public void RefusesALongNameAndALongAddress() {
    InstallSourceRules.Validate(Input(name: new string('a', 81)), out _).Should().NotBeNull();
    InstallSourceRules.Validate(Input(address: "https://example.org/" + new string('a', 2048)), out _).Should().NotBeNull();
  }

  [Fact]
  public void GivesTheFingerprintInItsNormalForm() {
    var hex = string.Concat(Enumerable.Repeat("ab", 32));

    InstallSourceRules.Validate(Input(sha: hex), out var values).Should().BeNull();

    values.CertificateSha256.Should().Be(string.Join(':', Enumerable.Repeat("AB", 32)));
  }

  [Fact]
  public void AddsChangesAndDeletesAndKeepsTheFile() {
    var repo = new FileInstallSourceRepository(_root);

    var (added, source, _) = repo.Add(Input());
    added.Should().Be(InstallSourceChange.Ok);
    var (changed, updated, _) = repo.Update(source!.Id, Input(name: "Mirror 2"));
    changed.Should().Be(InstallSourceChange.Ok);
    updated!.CreatedAtUtc.Should().Be(source.CreatedAtUtc);

    var again = new FileInstallSourceRepository(_root);
    again.Find(source.Id)!.Name.Should().Be("Mirror 2");
    File.Exists(Path.Combine(_root, "config", "install-sources.json")).Should().BeTrue();

    again.Delete(source.Id).Should().BeTrue();
    again.Delete(source.Id).Should().BeFalse();
    new FileInstallSourceRepository(_root).List().Should().BeEmpty();
  }

  [Fact]
  public void TheNameIsUniqueAndCaseIsIgnored() {
    var repo = new FileInstallSourceRepository(_root);
    var (_, first, _) = repo.Add(Input(name: "Mirror"));
    var (_, second, _) = repo.Add(Input(name: "Other"));

    repo.Add(Input(name: "MIRROR")).Result.Should().Be(InstallSourceChange.NameExists);
    repo.Update(second!.Id, Input(name: "mirror")).Result.Should().Be(InstallSourceChange.NameExists);
    repo.Update(first!.Id, Input(name: "MIRROR")).Result.Should().Be(InstallSourceChange.Ok);
    repo.List().Select(s => s.Name).Should().Equal("MIRROR", "Other");
  }

  [Fact]
  public void AChangeOfAMissingSourceGivesMissing() {
    new FileInstallSourceRepository(_root).Update("none", Input()).Result.Should().Be(InstallSourceChange.Missing);
  }

  [Fact]
  public void ADamagedFileGivesAnEmptyListAndAWarning() {
    Directory.CreateDirectory(Path.Combine(_root, "config"));
    File.WriteAllText(Path.Combine(_root, "config", "install-sources.json"), "{ not json");
    var logger = new ListLogger();

    new FileInstallSourceRepository(_root, logger).List().Should().BeEmpty();

    logger.Warnings.Should().ContainSingle();
  }

  private sealed class ListLogger : ILogger<FileInstallSourceRepository> {
    public List<string> Warnings { get; } = [];
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) {
      if (logLevel == LogLevel.Warning) Warnings.Add(formatter(state, exception));
    }
  }
}

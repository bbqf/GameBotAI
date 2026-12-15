using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace GameBot.UnitTests.Emulators;

/// <summary>Feature 234 (research.md R-013): the service uses LDPlayer only through the provider contract.</summary>
public sealed class NoDirectLdConsoleUseTests {
  private static readonly string[] Names = ["LdConsoleClient", "LdConsoleResolver", "LdInstanceMapper", "LdInstanceConfigReader", "LdConsoleRunState"];

  private static string FindRoot() {
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "GameBot.sln"))) dir = dir.Parent;
    return dir?.FullName ?? throw new InvalidOperationException("The repository root is not found.");
  }

  [Fact]
  public void NoFileOfTheServiceUsesTheLdPlayerTypes() {
    var service = Path.Combine(FindRoot(), "src", "GameBot.Service");
    var pattern = new Regex(@"\b(" + string.Join('|', Names) + @")\b", RegexOptions.None, TimeSpan.FromSeconds(5));
    var hits = Directory.EnumerateFiles(service, "*.cs", SearchOption.AllDirectories)
      .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal) && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
      .Where(f => pattern.IsMatch(File.ReadAllText(f)))
      .ToList();
    hits.Should().BeEmpty();
  }
}

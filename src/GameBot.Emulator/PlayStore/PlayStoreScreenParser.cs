using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace GameBot.Emulator.PlayStore;

/// <summary>
/// Finds the state of the Play Store page in a <c>uiautomator dump</c> (feature 230, research.md R-004). The parser looks
/// at the resource IDs first and at the English texts and content descriptions second (FR-017).
/// </summary>
public static partial class PlayStoreScreenParser {
  private static readonly string[] InstallIds = ["install_button", "buy_button", "update_button"];
  private static readonly string[] OpenIds = ["launch_button", "open_button"];
  private static readonly string[] InstallTexts = ["Install", "Update"];
  private static readonly string[] OpenTexts = ["Open", "Play"];
  private static readonly string[] DownloadTexts = ["Pending", "Downloading", "Installing", "Waiting for download"];

  private sealed record Node(string Text, string Description, string ResourceId, string ClassName, string Bounds);

  /// <summary>Finds the state of the page. A damaged or empty dump gives <see cref="PlayStoreScreen.Unknown"/>.</summary>
  public static PlayStoreScreen Parse(string? xml) {
    var nodes = ReadNodes(xml);
    if (nodes.Count == 0) return PlayStoreScreen.Unknown;

    if (Any(nodes, "Your device isn't compatible", "isn't compatible with your device")) return new(PlayStoreScreenState.NotCompatible);
    if (Any(nodes, "isn't available in your country", "not available in your country")) return new(PlayStoreScreenState.NotAvailableRegion);
    if (Any(nodes, "Not enough storage", "Not enough space")) return new(PlayStoreScreenState.InsufficientStorage);
    if (Any(nodes, "No connection", "You're offline")) return new(PlayStoreScreenState.NoNetwork);

    var progress = FindProgress(nodes);
    if (progress is not null) return new(PlayStoreScreenState.Downloading, ProgressText: progress.Length == 0 ? null : progress);

    var install = nodes.FirstOrDefault(n => HasId(n, InstallIds)) ?? nodes.FirstOrDefault(n => IsExact(n, InstallTexts));
    if (install is not null && TryCenter(install.Bounds, out var x, out var y)) return new(PlayStoreScreenState.InstallButton, x, y);

    if (nodes.Any(n => HasId(n, OpenIds) || IsExact(n, OpenTexts))) return new(PlayStoreScreenState.AlreadyCurrent);

    if (nodes.Any(n => string.Equals(n.Text, "Sign in", StringComparison.OrdinalIgnoreCase))) return new(PlayStoreScreenState.SignInRequired);

    return PlayStoreScreen.Unknown;
  }

  private static List<Node> ReadNodes(string? xml) {
    if (string.IsNullOrWhiteSpace(xml)) return [];
    try {
      var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
      using var text = new StringReader(xml);
      using var reader = XmlReader.Create(text, settings);
      var doc = XDocument.Load(reader);
      return doc.Descendants("node").Select(e => new Node(
        Attr(e, "text"), Attr(e, "content-desc"), Attr(e, "resource-id"), Attr(e, "class"), Attr(e, "bounds"))).ToList();
    }
    catch (XmlException) {
      return [];
    }
  }

  private static string Attr(XElement e, string name) => (string?)e.Attribute(name) ?? string.Empty;

  private static bool Any(List<Node> nodes, params string[] parts) =>
    nodes.Any(n => parts.Any(p => n.Text.Contains(p, StringComparison.OrdinalIgnoreCase) || n.Description.Contains(p, StringComparison.OrdinalIgnoreCase)));

  private static bool IsExact(Node n, string[] words) =>
    words.Any(w => string.Equals(n.Text.Trim(), w, StringComparison.OrdinalIgnoreCase) || string.Equals(n.Description.Trim(), w, StringComparison.OrdinalIgnoreCase));

  private static bool HasId(Node n, string[] ids) {
    var slash = n.ResourceId.LastIndexOf('/');
    var name = slash >= 0 ? n.ResourceId[(slash + 1)..] : n.ResourceId;
    return name.Length > 0 && ids.Any(id => string.Equals(name, id, StringComparison.Ordinal));
  }

  /// <summary>Gives the progress text (empty when there is a progress sign with no text), or null.</summary>
  private static string? FindProgress(List<Node> nodes) {
    var percent = nodes.Select(n => PercentRegex().Match(n.Text)).FirstOrDefault(m => m.Success);
    if (percent is not null) return percent.Value;
    var word = nodes.FirstOrDefault(n => DownloadTexts.Any(t => n.Text.StartsWith(t, StringComparison.OrdinalIgnoreCase)));
    if (word is not null) return word.Text.Trim();
    var bar = nodes.Any(n => n.ClassName.EndsWith("ProgressBar", StringComparison.Ordinal)
      || n.ResourceId.Contains("download_progress", StringComparison.Ordinal));
    return bar ? string.Empty : null;
  }

  private static bool TryCenter(string bounds, out int x, out int y) {
    x = 0;
    y = 0;
    var m = BoundsRegex().Match(bounds);
    if (!m.Success) return false;
    var v = Enumerable.Range(1, 4).Select(i => int.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture)).ToArray();
    x = (v[0] + v[2]) / 2;
    y = (v[1] + v[3]) / 2;
    return true;
  }

  [GeneratedRegex(@"^\[(\d+),(\d+)\]\[(\d+),(\d+)\]$", RegexOptions.CultureInvariant, 1000)]
  private static partial Regex BoundsRegex();

  [GeneratedRegex(@"\b\d{1,3}\s?%", RegexOptions.CultureInvariant, 1000)]
  private static partial Regex PercentRegex();
}

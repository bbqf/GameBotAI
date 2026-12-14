using GameBot.Domain.Commands;
using GameBot.Domain.QueueSettings;

namespace GameBot.Domain.Gamepacks;

/// <summary>
/// A gamepack file (feature 143): one manifest plus sequences, commands, and images. An empty list is valid.
/// </summary>
public sealed class GamepackFile {
  /// <summary>The manifest. It is required.</summary>
  public GamepackManifest? Manifest { get; init; }

  /// <summary>The sequences of the gamepack. Names are unique without case.</summary>
  public IReadOnlyList<CommandSequence> Sequences { get; init; } = Array.Empty<CommandSequence>();

  /// <summary>The commands of the gamepack. Names are unique without case.</summary>
  public IReadOnlyList<Command> Commands { get; init; } = Array.Empty<Command>();

  /// <summary>The images of the gamepack. Ids are unique without case.</summary>
  public IReadOnlyList<GamepackImage> Images { get; init; } = Array.Empty<GamepackImage>();

  /// <summary>
  /// The seed queue templates (feature 150). The install creates a seed only on a first install, and only when no template
  /// has the same name. A file without this member is valid.
  /// </summary>
  public IReadOnlyList<QueueTemplateDoc> SeedTemplates { get; init; } = Array.Empty<QueueTemplateDoc>();

  /// <summary>
  /// The games and their trusted certificate fingerprints (feature 230). A file without this member is valid. The game
  /// install uses the fingerprints to check a downloaded file.
  /// </summary>
  public IReadOnlyList<GamepackGameEntry> Games { get; init; } = Array.Empty<GamepackGameEntry>();
}

/// <summary>One game of a gamepack and the SHA-256 fingerprints of its signing certificate (feature 230).</summary>
public sealed class GamepackGameEntry {
  /// <summary>The largest number of fingerprints for one game.</summary>
  public const int MaxFingerprints = 10;

  /// <summary>The Android package name of the game.</summary>
  public string? PackageName { get; init; }

  /// <summary>The fingerprints: 32 hex pairs each. The parser gives the normal form when a value is valid.</summary>
  public IReadOnlyList<string> TrustedCertificateSha256 { get; init; } = Array.Empty<string>();

  /// <summary>
  /// The account files of the game for the account backups (feature 231). Null when the member is absent. A file without
  /// this member is valid and stays the same.
  /// </summary>
  [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  public GamepackAccountData? AccountData { get; init; }
}

/// <summary>The member <c>accountData</c> of a gamepack game entry (feature 231).</summary>
public sealed class GamepackAccountData {
  /// <summary>The declared paths.</summary>
  public IReadOnlyList<GamepackAccountDataPath>? Paths { get; init; }
}

/// <summary>One path of <see cref="GamepackAccountData"/>.</summary>
public sealed class GamepackAccountDataPath {
  /// <summary><c>private</c> or <c>shared</c>.</summary>
  public string? Location { get; init; }

  /// <summary>The relative path.</summary>
  public string? Path { get; init; }

  /// <summary>True when a missing file does not stop a backup.</summary>
  public bool Optional { get; init; }
}

/// <summary>The manifest of a gamepack file.</summary>
public sealed class GamepackManifest {
  /// <summary>The gamepack name. See <see cref="GamepackNameRules"/>.</summary>
  public string? Name { get; init; }

  /// <summary>The version text. No order rule. It must not be empty.</summary>
  public string? Version { get; init; }

  /// <summary>The change text. It is optional.</summary>
  public string? Changelog { get; init; }

  /// <summary>The API major version that the gamepack needs. Stored and shown. Never checked.</summary>
  public int? RequiredApiMajor { get; init; }
}

/// <summary>An image in a gamepack file. The <see cref="Id"/> is the image name (FR-024).</summary>
public sealed class GamepackImage {
  /// <summary>The image id. It is also the image name.</summary>
  public string? Id { get; init; }

  /// <summary>The content type: <c>image/png</c> or <c>image/jpeg</c>.</summary>
  public string? ContentType { get; init; }

  /// <summary>The optional file name.</summary>
  public string? Filename { get; init; }

  /// <summary>The image bytes as base64 text.</summary>
  public string? DataBase64 { get; init; }

  /// <summary>
  /// The ids of the alternate images (feature 153). Null means the member is absent: an install keeps the stored list.
  /// An empty list clears the stored list.
  /// </summary>
  [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
  public IReadOnlyList<string>? Alternates { get; init; }
}

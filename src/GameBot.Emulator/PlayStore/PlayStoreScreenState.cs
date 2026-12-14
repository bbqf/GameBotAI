namespace GameBot.Emulator.PlayStore;

/// <summary>The state of the Play Store page of a game (feature 230, research.md R-004).</summary>
public enum PlayStoreScreenState {
  /// <summary>No rule matches.</summary>
  Unknown = 0,

  /// <summary>The page shows the button "Install" or "Update".</summary>
  InstallButton,

  /// <summary>The page shows "Open" or "Play", and no "Update".</summary>
  AlreadyCurrent,

  /// <summary>The Play Store downloads or installs the game.</summary>
  Downloading,

  /// <summary>The Play Store asks for a sign-in.</summary>
  SignInRequired,

  /// <summary>"Your device isn't compatible".</summary>
  NotCompatible,

  /// <summary>"isn't available in your country".</summary>
  NotAvailableRegion,

  /// <summary>"No connection" or "You're offline".</summary>
  NoNetwork,

  /// <summary>"Not enough storage" or "Not enough space".</summary>
  InsufficientStorage
}

/// <summary>The result of <see cref="PlayStoreScreenParser.Parse"/>.</summary>
/// <param name="State">The state of the page.</param>
/// <param name="TapX">The x value of the center of the install button, or null.</param>
/// <param name="TapY">The y value of the center of the install button, or null.</param>
/// <param name="ProgressText">The progress text, for example "45%", or null.</param>
public sealed record PlayStoreScreen(PlayStoreScreenState State, int? TapX = null, int? TapY = null, string? ProgressText = null) {
  /// <summary>The result for a page that no rule matches.</summary>
  public static PlayStoreScreen Unknown { get; } = new(PlayStoreScreenState.Unknown);
}

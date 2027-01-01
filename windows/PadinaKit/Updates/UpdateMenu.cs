using PadinaDesign;

namespace PadinaKit;

/// <summary>The update command for the app's tray menu.</summary>
public static class UpdateMenu
{
    /// <summary>Creates the command from the latest state each time the tray menu opens.</summary>
    public static PDMenuEntry Entry(Updater updater) => updater.OfferedVersion is { } version
        ? new($"Install Update {version}…", () => _ = updater.ShowUpdate(), Glyph: PDGlyph.Download)
        : new("Check for Updates…", () => _ = updater.CheckNow(), Enabled: updater.Enabled && updater.State.Status != UpdateStatus.Checking);
}

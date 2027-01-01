using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PadinaDesign;
using static PadinaDesign.PD;

namespace PadinaKit;

/// <summary>Attach one per updater to show checks, release notes, and the steps of an update.</summary>
public sealed class UpdateWindow : IDisposable
{
    internal const int Width = 560;
    private readonly Updater updater;
    private readonly UpdateNotice notice;
    private PDWindow? window;
    private Border? body;
    private UpdateState? shown;
    private TextBlock? percent;
    private PDUsageBar? bar;
    private bool requested;

    /// <summary>Connects the update window to the app thread and the updater's presentation requests.</summary>
    public UpdateWindow(Updater updater)
    {
        this.updater = updater;
        notice = new(updater);
        updater.Changed += Refresh;
        updater.ShowRequested += Show;
    }

    /// <summary>What the updater needs from a WPF app: its thread, its end, and how long the PC has been unused.</summary>
    /// <param name="busyWith">See <see cref="UpdaterHost"/>.</param>
    /// <param name="finishWork">See <see cref="UpdaterHost"/>.</param>
    /// <param name="end">The app's own Quit, when it has more to do than to shut down.</param>
    public static UpdaterHost Host(Application app, Func<string?> busyWith, Func<CancellationToken, Task> finishWork, Action? end = null) =>
        new(busyWith, finishWork, end ?? app.Shutdown, action => app.Dispatcher.BeginInvoke(action),
            () => DesktopQuiet.SecondsSinceInput() is var seconds && double.IsFinite(seconds) ? TimeSpan.FromSeconds(seconds) : TimeSpan.Zero);

    /// <summary>Closes the window and detaches from the updater.</summary>
    public void Dispose()
    {
        notice.Dispose();
        updater.Changed -= Refresh;
        updater.ShowRequested -= Show;
        window?.Close();
    }

    private void Show(bool activate)
    {
        requested |= activate;
        if (window is null)
        {
            body = new Border();
            window = new PDWindow(updater.App.Name, body, Width) { ShowActivated = activate };
            window.Closed += (_, _) =>
            {
                window = null;
                body = null;
                shown = null;
                percent = null;
                bar = null;
                requested = false;
            };
            window.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                window?.Close();
            };
        }
        Render(updater.State);
        if (activate) window?.Bring();
        else if (window is { IsVisible: false }) window.Show();
        if (window is { IsVisible: true, WindowState: not WindowState.Minimized } && shown?.Version is { } version)
            updater.NoticeWindowShown(version);
    }

    private void Refresh(UpdateState _) => Render(updater.State);

    private void Render(UpdateState state)
    {
        if (body is null) return;
        if (state is { Status: UpdateStatus.Installing, Background: true } && !requested)
        {
            window?.Close();
            return;
        }
        if (percent is not null && bar is not null && shown is { Status: UpdateStatus.Downloading } &&
            state == (shown with { Progress = state.Progress }))
        {
            percent.Text = DownloadWords(state.Progress);
            bar.Percent = state.Progress;
        }
        else
        {
            body.Child = Content(updater, state, () => window?.Close(), out percent, out bar);
        }
        var previous = UpdateFeed.Number(shown?.Version);
        shown = state;
        if (requested && window?.IsVisible == true && state.Version is { } version && UpdateFeed.Number(version) != previous)
            updater.OfferShownInWindow(version);
    }

    internal static FrameworkElement Content(Updater updater, UpdateState state, Action close) =>
        Content(updater, state, close, out _, out _);

    private static FrameworkElement Content(Updater updater, UpdateState state, Action close,
        out TextBlock? percent, out PDUsageBar? bar)
    {
        var title = state.Status switch
        {
            UpdateStatus.Available => $"A new version of {updater.App.Name} is available!",
            UpdateStatus.Downloading => "Downloading the update",
            UpdateStatus.Ready => "The update is ready to install",
            UpdateStatus.WaitingFor => "Waiting to install the update",
            UpdateStatus.Installing => "Preparing to install the update",
            UpdateStatus.UpToDate => state.Message ?? "You have the newest version.",
            UpdateStatus.Checking => "Checking for updates…",
            UpdateStatus.Failed => "Could not update",
            _ => "Software Update"
        };
        var intro = state.Status == UpdateStatus.Available
            ? $"{updater.App.Name} {state.Version} is now available. You have {updater.App.Version}. Would you like to install it now?"
            : "";
        var (role, glyph) = state.Status switch
        {
            UpdateStatus.Available => (PDRole.Turn, PDGlyph.Download),
            UpdateStatus.Ready => (PDRole.Ready, PDGlyph.Check),
            UpdateStatus.Failed => (PDRole.Fix, PDGlyph.Warning),
            UpdateStatus.UpToDate => (PDRole.Done, PDGlyph.Check),
            _ => (PDRole.Waiting, PDGlyph.Clock)
        };
        percent = state.Status == UpdateStatus.Downloading
            ? Text(DownloadWords(state.Progress), PDFont.Body, PDColor.SecondaryInk) : null;
        bar = percent is null ? null : new PDUsageBar(state.Progress, PDRole.Waiting);
        var message = state.Message is not null && state.Status is not (UpdateStatus.UpToDate or UpdateStatus.Checking)
            ? Said(state.Message, PDFont.Body, wrap: true) : null;
        var warning = state is { Status: UpdateStatus.WaitingFor, BusyWith: not null }
            ? Text("Installing now will interrupt this work.", PDFont.Body, wrap: true) : null;
        var notes = ReleaseNotes(state);
        var content = message is null && percent is null && notes is null ? null : V(8, message, warning, percent, bar, notes);
        var buttons = state.Status switch
        {
            UpdateStatus.Available or UpdateStatus.Ready => new[]
            {
                new PDButton("Skip This Version", () => { close(); _ = updater.SkipVersion(state.Version); }, "Skip this update"),
                Later(),
                Install("Install Update", "Install the update when the app can stop")
            },
            UpdateStatus.WaitingFor => [Later(), Install("Install Now", "Install the update now", now: true)],
            UpdateStatus.Failed when state.Version is not null => [Later(), Install("Try Again", "Try to install the update again")],
            UpdateStatus.Failed when updater.Enabled =>
                [new PDButton("Check Again", () => _ = updater.CheckNow(), "Check for updates again", PDButtonKind.Filled) { IsDefault = true }],
            _ => [new PDButton("Close", close, "Close the update window", PDButtonKind.Filled) { IsDefault = true }]
        };
        return new PDSetupSheet(title, intro, content, buttons, sign: new PDSign(role, glyph, 42));

        PDButton Later() => new("Remind Me Later", () => { close(); _ = updater.RemindLater(state.Version); }, "Keep the update in the tray menu");
        PDButton Install(string name, string tip, bool now = false) =>
            new(name, () => _ = updater.Install(state.Version, now ? state.BusyWith : null), tip, PDButtonKind.Filled) { IsDefault = !now };
    }

    private static PDScroll? ReleaseNotes(UpdateState state)
    {
        if (state.Releases.Count > 1) return new PDScroll(ReleaseNotesView.Sections(state.Releases)) { MaxHeight = 234 };
        var text = state.Releases.Count == 1 ? state.Releases[0].Text : state.Notes;
        return text.Length == 0 ? null : new PDScroll(
            new PDSelectable(text, PDFont.Body).Named("Release notes")) { MaxHeight = 234 };
    }

    private static string DownloadWords(int percent) => $"{percent}% downloaded";
}

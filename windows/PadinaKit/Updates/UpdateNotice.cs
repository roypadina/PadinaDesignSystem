using System.Windows;
using PadinaDesign;

namespace PadinaKit;

internal sealed class UpdateNotice : IDisposable
{
    private readonly Updater updater;
    private PDPopup? popup;
    private Action? stopWatching;
    private (string Version, int Count, bool Automatic)? displayed;

    internal UpdateNotice(Updater updater)
    {
        this.updater = updater;
        updater.Changed += StateChanged;
        updater.NoticeChanged += Refresh;
    }

    private void StateChanged(UpdateState _) => Refresh();

    private void Refresh()
    {
        if (updater.Notice is not { Version: { } version } state)
        {
            Close();
            return;
        }

        var (count, automatic) = (state.Releases.Count, updater.NoticeInstallsAutomatically);
        if (displayed == (version, count, automatic)) return;
        var content = Content(updater.App.Name, version, count, automatic,
            () => _ = updater.ShowUpdate(), () => ReleaseNotesView.OpenAll(updater.App),
            delay => updater.SnoozeNotice(version, delay)) with { MayShow = () => updater.MayShowNotice(version) };
        content.Sign.Loaded += WatchWindow;
        if (popup is not null && UpdateFeed.Number(displayed?.Version) == UpdateFeed.Number(version)) popup.Update(content);
        else
        {
            Close();
            popup = PDPopup.Show(content, closed: reason =>
            {
                popup = null;
                displayed = null;
                stopWatching?.Invoke();
                stopWatching = null;
                if (reason == PDPopupCloseReason.Dismissed) updater.DismissNotice(version);
            });
        }
        displayed = (version, count, automatic);

        void WatchWindow(object sender, RoutedEventArgs args)
        {
            content.Sign.Loaded -= WatchWindow;
            if (stopWatching is not null || Window.GetWindow(content.Sign) is not { } window) return;
            var first = true;
            void VisibilityChanged(object? _, DependencyPropertyChangedEventArgs e) => Track((bool)e.NewValue);
            void Track(bool visible)
            {
                if (visible)
                {
                    updater.NoticePresented(version, newPopup: first);
                    first = false;
                }
                else updater.NoticeHidden(version);
            }
            window.IsVisibleChanged += VisibilityChanged;
            stopWatching = () =>
            {
                window.IsVisibleChanged -= VisibilityChanged;
                updater.NoticeHidden(version);
            };
            Track(window.IsVisible);
        }
    }

    private void Close()
    {
        popup?.Close();
        popup = null;
        displayed = null;
    }

    public void Dispose()
    {
        updater.NoticeChanged -= Refresh;
        updater.Changed -= StateChanged;
        Close();
    }

    internal static PDPopupContent Content(string name, string version, int count, bool automatic, Action show,
        Action allNotes, Action<TimeSpan> later)
    {
        var missed = count > 1 ? $"{count} versions newer than yours" : null;
        var installs = automatic ? "installs by itself when the PC is idle" : null;
        return new(new PDSign(PDRole.News, PDGlyph.Download, 44), $"{name} {version} is ready")
        {
            Look = PDPopupLook.Island,
            Place = PDPopupPlace.Corner,
            Yields = true,  // never in the way of what the app itself has to say
            Role = PDRole.News,
            Text = missed is not null && installs is not null ? $"{missed} · {installs}" : missed ?? installs ?? "",
            Buttons =
            [
                new("What's New…", show, PDButtonKind.Filled),
                new("All Notes", allNotes, Keeps: true),
                new("Later", Items:
                [
                    new("Tomorrow", () => later(TimeSpan.FromDays(1))),
                    new("In a week", () => later(TimeSpan.FromDays(7)))
                ])
            ]
        };
    }
}

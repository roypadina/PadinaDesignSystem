using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using PadinaDesign;

namespace PadinaKit;

/// <summary>Opens one guide at a time and remembers which pages the user has seen. Use on the app's dispatcher.</summary>
public sealed class Guide(KitApp app, KitStore store, GuideApp content) : IDisposable
{
    private readonly GuideStore state = new(store);
    private readonly DispatcherTimer wait = new(DispatcherPriority.Background);
    private GuideWindow? window;
    private bool planned;
    private bool disposed;

    private string TourTitle => $"{app.Name} Guide";
    private string NewsTitle => $"What's New in {app.Name}";

    /// <summary>Whether a tour or news window is visible.</summary>
    public bool IsShowing => window?.IsVisible == true;

    /// <summary>The user, not a launch, opened the guide (false) or What's New (true). For usage data.</summary>
    public event Action<bool>? OpenedByUser;

    /// <summary>Whether the support card should wait because the guide opened automatically within a day.</summary>
    public bool QuietForSupport(DateTimeOffset now) => GuideSchedule.QuietForSupport(state, now);

    /// <summary>Classifies the installation after Welcome is decided. Pass quietLaunch for a background start.</summary>
    public void Start(bool existingInstall, bool quietLaunch) => PlanOpening(existingInstall, quietLaunch);

    /// <summary>After the user opens the running app again, schedules any tour or news held back at launch.</summary>
    public void UserOpenedApp()
    {
        if (!IsShowing) PlanOpening(existingInstall: false, quietLaunch: false);
    }

    /// <summary>The guide and released news commands, with a New badge while news is pending.</summary>
    public IReadOnlyList<PDMenuEntry> MenuEntries()
    {
        PDMenuEntry tour = new(TourTitle, () => ShowTour());
        if (!content.News.Any(page => ((IGuideStamped)page).IsReleased)) return [tour];
        var pending = GuideSchedule.PendingNews(state, content.News, app.Version).Count > 0;
        return [tour, new(NewsTitle, ShowNews, Key: pending ? "New" : "")];
    }

    /// <summary>Opens the tour at the requested page, or the first page.</summary>
    public void ShowTour(string? id = null)
    {
        OpenedByUser?.Invoke(false);
        OpenTour(id);
    }

    private void OpenTour(string? id = null)
    {
        var index = 0;
        for (var i = 0; i < content.Tour.Count; i++)
            if (content.Tour[i].Id == id) { index = i; break; }
        var labels = content.Tour.Select(page => new GuideLabel(GuideSchedule.TourCapsule(page, state.TourSeenVersion))).ToArray();
        Show(content.Tour, labels, index, isNews: false, TourTitle, () => GuideSchedule.ClosedTour(state, app.Version));
    }

    /// <summary>Opens pending news, the last batch shown, or the newest released pages.</summary>
    public void ShowNews()
    {
        OpenedByUser?.Invoke(true);
        var batch = GuideSchedule.Manual(state, content.News, app.Version);
        ShowNews(batch.Pages, batch.From);
    }

    /// <summary>Previews all news, including NEXT pages, without marking it seen.</summary>
    public void ShowAllNews() => ShowNews(content.News, "0", marksSeen: false);

    private void ShowNews(IReadOnlyList<GuidePage> pages, string from, bool marksSeen = true)
    {
        var labels = pages.Select(page =>
        {
            var badge = GuideSchedule.Badge(page, from);
            return new GuideLabel(badge.Text, badge.IsUpdated ? page.Changed : null);
        }).ToArray();
        Show(pages, labels, 0, isNews: true, NewsTitle,
            marksSeen ? () => GuideSchedule.ClosedNews(state, from, app.Version) : null);
    }

    private void Show(IReadOnlyList<GuidePage> pages, GuideLabel[] labels, int index, bool isNews, string title, Action? markSeen)
    {
        if (disposed || pages.Count == 0) return;
        var old = window;
        var next = new GuideWindow(title, app.Name, pages, labels, index, isNews, OpenReleaseNotes, id =>
        {
            markSeen?.Invoke();
            ShowTour(id);
        });
        next.Closed += (_, _) =>
        {
            if (window == next) window = null;
            if (next.ClosedByUser) markSeen?.Invoke();
        };
        window = next;
        next.Bring();
        old?.Close();
    }

    private void OpenReleaseNotes()
    {
        var uri = content.ReleaseNotes ?? app.Releases;
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
    }

    private void PlanOpening(bool existingInstall, bool quietLaunch)
    {
        if (disposed || planned) return;
        var plan = GuideSchedule.Plan(state, content.News, app.Version, existingInstall, quietLaunch);
        if (plan.Opening == GuideOpening.Nothing) return;
        planned = true;
        wait.Interval = TimeSpan.FromSeconds(3);
        wait.Tick += OpenWhenReady;
        wait.Start();
    }

    private void OpenWhenReady(object? sender, EventArgs args)
    {
        if (IsShowing || content.IsBusy())
        {
            wait.Interval = TimeSpan.FromSeconds(1);
            return;
        }

        StopWaiting();
        // A menu command may have opened and marked these pages during the delay.
        var plan = GuideSchedule.Plan(state, content.News, app.Version, existingInstall: false, quietLaunch: false);
        if (plan.Opening == GuideOpening.Tour) OpenTour();
        if (plan.Opening == GuideOpening.News) ShowNews(plan.Pages, plan.From);
        if (IsShowing) state.AutoOpenedAt = DateTimeOffset.Now;
    }

    private void StopWaiting()
    {
        wait.Stop();
        wait.Tick -= OpenWhenReady;
    }

    /// <summary>Stops a pending opening and closes the guide without marking pages seen, for app shutdown.</summary>
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        StopWaiting();
        window?.Close();
    }
}

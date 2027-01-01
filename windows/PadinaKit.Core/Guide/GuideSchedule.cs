namespace PadinaKit;

/// <summary>What the guide should open after a launch.</summary>
public enum GuideOpening { Nothing, Tour, News }

internal sealed record GuideSummary(string From, IReadOnlyList<UpdateNotes> Releases)
{
    internal string Title => $"{Releases.Count} updates since {From}";
}

internal sealed record GuideBatch<T>(IReadOnlyList<T> Pages, string From, string Through, GuideSummary? Summary = null, bool Replay = false)
{
    internal bool IsEmpty => Pages.Count == 0 && Summary is null;
}

/// <summary>Version, badge and launch rules shared by the guide and its menus.</summary>
public static class GuideSchedule
{
    private static readonly GuideVersion Zero = GuideVersion.Parse("0")!;

    /// <summary>The higher stamp, preferring the second when either is unparseable or they are equal.</summary>
    public static string Latest(string? a, string b) =>
        a is not null && GuideVersion.Parse(a) is { } first && GuideVersion.Parse(b) is { } second &&
        first.CompareTo(second) > 0 ? a : b;

    /// <summary>Says Updated only if the user had the feature before this change.</summary>
    public static GuideBadge Badge(IGuideStamped page, string seen) =>
        page.Updated is { } updated && GuideVersion.Parse(page.Introduced) is { } introduced &&
        GuideVersion.Parse(seen) is { } previous && previous.CompareTo(introduced) >= 0
            ? new(updated, true) : new(page.Introduced, false);

    /// <summary>Released pages newer than seen and no newer than current, ordered by badge version.</summary>
    public static IReadOnlyList<T> Pending<T>(IReadOnlyList<T> news, string seen, string current) where T : IGuideStamped
    {
        if (GuideVersion.Parse(current) is not { } ceiling) return [];
        var floor = GuideVersion.Parse(seen) ?? Zero;
        return news.Where(page => GuideVersion.Parse(page.Stamp) is { } stamp &&
                stamp.CompareTo(floor) > 0 && stamp.CompareTo(ceiling) <= 0)
            .OrderBy(page => GuideVersion.Parse(Badge(page, seen).Version) ?? floor)
            .ToArray();
    }

    internal static GuideBatch<T> Batch<T>(IReadOnlyList<T> news, string from, string through, Changelog? changelog)
        where T : IGuideStamped
    {
        var pages = Pending(news, from, through);
        var releases = Missed(changelog, from, through);
        if (releases.Count < 2) return new(pages, from, through);

        var versions = releases.Select(release => GuideVersion.Parse(release.Version)).ToHashSet();
        var stamps = pages.Select(page => GuideVersion.Parse(page.Stamp)).ToArray();
        var covered = Enumerable.Range(0, pages.Count).Where(i => versions.Contains(stamps[i]));
        var newest = covered.OrderByDescending(i => stamps[i]).Take(5).ToHashSet();
        var kept = pages.Where((_, i) => !versions.Contains(stamps[i]) || newest.Contains(i)).ToArray();
        return new(kept, from, through, new(from, releases.Select(release => release.Plain()).ToArray()));
    }

    private static IReadOnlyList<ChangelogSection> Missed(Changelog? log, string from, string through) =>
        log is { IsVersioned: true } && GuideVersion.Parse(from)?.CompareTo(Zero) > 0 ? log.Sections(from, through) : [];

    /// <summary>Classifies the first launch and decides what opens, advancing the seen stamp if there is no news.</summary>
    public static (GuideOpening Opening, IReadOnlyList<T> Pages, string From) Plan<T>(GuideStore store,
        IReadOnlyList<T> news, string current, bool existingInstall, bool quietLaunch) where T : IGuideStamped
    {
        var (opening, batch) = Plan(store, news, current, existingInstall, quietLaunch, changelog: null);
        return (opening, batch.Pages, batch.From);
    }

    internal static (GuideOpening Opening, GuideBatch<T> Batch) Plan<T>(GuideStore store, IReadOnlyList<T> news,
        string current, bool existingInstall, bool quietLaunch, Changelog? changelog) where T : IGuideStamped
    {
        if (store.NewsSeenVersion is null)
        {
            store.TourDue = !existingInstall;
            store.NewsSeenVersion = existingInstall ? "0" : current;
        }

        var seen = store.NewsSeenVersion ?? "0";
        if (store.TourDue) return (quietLaunch ? GuideOpening.Nothing : GuideOpening.Tour, new([], seen, current));

        var batch = Batch(news, seen, current, changelog);
        if (batch.IsEmpty && Missed(changelog, seen, current).Count == 0)
        {
            if (store.NewsThrough is null && store.NewsFrom is not null) store.NewsThrough = seen;
            store.NewsSeenVersion = Latest(seen, current);
        }
        return (!quietLaunch && !batch.IsEmpty ? GuideOpening.News : GuideOpening.Nothing, batch);
    }

    /// <summary>The unseen pages that earn the menu's New badge.</summary>
    public static IReadOnlyList<T> PendingNews<T>(GuideStore store, IReadOnlyList<T> news, string current) where T : IGuideStamped =>
        store.NewsSeenVersion is { } seen ? Pending(news, seen, current) : [];

    internal static GuideBatch<T> PendingNews<T>(GuideStore store, IReadOnlyList<T> news, string current, Changelog? changelog)
        where T : IGuideStamped => Batch(news, store.NewsSeenVersion ?? current, current, changelog);

    /// <summary>The pending batch, last batch shown, or pages with the newest released stamp.</summary>
    public static (IReadOnlyList<T> Pages, string From) Manual<T>(GuideStore store, IReadOnlyList<T> news, string current)
        where T : IGuideStamped
    {
        var batch = Manual(store, news, current, changelog: null);
        return (batch.Pages, batch.From);
    }

    internal static GuideBatch<T> Manual<T>(GuideStore store, IReadOnlyList<T> news, string current, Changelog? changelog)
        where T : IGuideStamped
    {
        var waiting = PendingNews(store, news, current, changelog);
        if (!waiting.IsEmpty || GuideVersion.Parse(current) is not { } running) return waiting;
        if (store.NewsFrom is { } from && (store.NewsThrough ?? store.NewsSeenVersion) is { } upper &&
            GuideVersion.Parse(upper) is { } previous)
        {
            var last = Batch(news, from, previous.CompareTo(running) <= 0 ? upper : current, changelog);
            if (!last.IsEmpty) return last with { Replay = true };
        }
        var released = news.Select(page => (Page: page, Stamp: GuideVersion.Parse(page.Stamp)))
            .Where(item => item.Stamp?.CompareTo(running) <= 0).ToArray();
        var top = released.Select(item => item.Stamp).Max();
        return new(top is null ? [] : released.Where(item => top.Equals(item.Stamp)).Select(item => item.Page).ToArray(),
            waiting.From, current, Replay: true);
    }

    /// <summary>Records a user's close of the tour and clears news through the current version.</summary>
    public static void ClosedTour(GuideStore store, string current) => ClosedTour(store, current, consumeNews: true);

    internal static void ClosedTour(GuideStore store, string current, bool consumeNews)
    {
        store.TourDue = false;
        store.TourSeenVersion = current;
        if (consumeNews) store.NewsSeenVersion = Latest(store.NewsSeenVersion, current);
    }

    internal static void ClosedNews<T>(GuideStore store, GuideBatch<T> batch)
    {
        if (!batch.Replay) ClosedNews(store, batch.From, batch.Through);
    }

    /// <summary>Records a user's close of What's New and remembers the batch for the menu.</summary>
    public static void ClosedNews(GuideStore store, string from, string current)
    {
        if (GuideVersion.Parse(current) is not { } upper ||
            store.NewsSeenVersion is { } seen && GuideVersion.Parse(seen)?.CompareTo(upper) >= 0) return;
        store.NewsFrom = from;
        store.NewsThrough = current;
        store.NewsSeenVersion = current;
    }

    /// <summary>The New or Updated capsule for a tour page changed since the last viewing.</summary>
    public static string? TourCapsule(IGuideStamped page, string? tourSeen)
    {
        if (tourSeen is null || GuideVersion.Parse(tourSeen) is not { } seen ||
            GuideVersion.Parse(page.Stamp) is not { } stamp || stamp.CompareTo(seen) <= 0) return null;

        return GuideVersion.Parse(page.Introduced)?.CompareTo(seen) > 0 ? "New" : "Updated";
    }

    /// <summary>Whether an automatic opening fell within a day of now, even if the clock went back.</summary>
    public static bool QuietForSupport(GuideStore store, DateTimeOffset now) =>
        store.AutoOpenedAt is { } opened && (now - opened).Duration() < TimeSpan.FromDays(1);
}

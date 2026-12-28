namespace PadinaKit;

/// <summary>What the guide should open after a launch.</summary>
public enum GuideOpening { Nothing, Tour, News }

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

    /// <summary>Classifies the first launch and decides what opens, advancing the seen stamp if there is no news.</summary>
    public static (GuideOpening Opening, IReadOnlyList<T> Pages, string From) Plan<T>(GuideStore store,
        IReadOnlyList<T> news, string current, bool existingInstall, bool quietLaunch) where T : IGuideStamped
    {
        if (store.NewsSeenVersion is null)
        {
            store.TourDue = !existingInstall;
            store.NewsSeenVersion = existingInstall ? "0" : current;
        }

        var seen = store.NewsSeenVersion ?? "0";
        if (store.TourDue) return (quietLaunch ? GuideOpening.Nothing : GuideOpening.Tour, [], seen);

        var pages = Pending(news, seen, current);
        if (pages.Count == 0) store.NewsSeenVersion = Latest(seen, current);
        return !quietLaunch && pages.Count > 0 ? (GuideOpening.News, pages, seen) : (GuideOpening.Nothing, [], seen);
    }

    /// <summary>The unseen pages that earn the menu's New badge.</summary>
    public static IReadOnlyList<T> PendingNews<T>(GuideStore store, IReadOnlyList<T> news, string current) where T : IGuideStamped =>
        store.NewsSeenVersion is { } seen ? Pending(news, seen, current) : [];

    /// <summary>The pending batch, last batch shown, or pages with the newest released stamp.</summary>
    public static (IReadOnlyList<T> Pages, string From) Manual<T>(GuideStore store, IReadOnlyList<T> news, string current)
        where T : IGuideStamped
    {
        var seen = store.NewsSeenVersion ?? current;
        var waiting = Pending(news, seen, current);
        if (waiting.Count > 0) return (waiting, seen);
        if (store.NewsFrom is { } from)
        {
            var last = Pending(news, from, seen);
            if (last.Count > 0) return (last, from);
        }
        var released = news.Select(page => (Page: page, Stamp: GuideVersion.Parse(page.Stamp))).ToArray();
        var top = released.Select(item => item.Stamp).Max();
        return (top is null ? [] : released.Where(item => top.Equals(item.Stamp)).Select(item => item.Page).ToArray(), seen);
    }

    /// <summary>Records a user's close of the tour and clears news through the current version.</summary>
    public static void ClosedTour(GuideStore store, string current)
    {
        store.TourDue = false;
        store.TourSeenVersion = current;
        store.NewsSeenVersion = Latest(store.NewsSeenVersion, current);
    }

    /// <summary>Records a user's close of What's New and remembers the batch for the menu.</summary>
    public static void ClosedNews(GuideStore store, string from, string current)
    {
        store.NewsFrom = from;
        store.NewsSeenVersion = Latest(store.NewsSeenVersion, current);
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

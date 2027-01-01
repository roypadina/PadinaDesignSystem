namespace PadinaKit.Tests;

public sealed class GuideStateTests
{
    private sealed record Page(string Id, string Introduced, string? Updated = null) : IGuideStamped;

    private static readonly Page A = new("A", "0.5.0");
    private static readonly Page B = new("B", "0.5.0", "0.7.0");
    private static readonly Page C = new("C", "0.6.0");
    private static readonly Page D = new("D", "0.8.0");
    private static readonly Page[] News = [D, C, B, A];

    private static GuideStore Store(string? seen = null) => new(new KitStore(null)) { NewsSeenVersion = seen };

    private static (GuideOpening Opening, IReadOnlyList<Page> Pages, string From) Plan(GuideStore store,
        string current, Page[]? news = null, bool existing = false, bool quiet = false) =>
        GuideSchedule.Plan(store, news ?? News, current, existing, quiet);

    [Fact]
    public void Test1FreshInstallTourOnce()
    {
        var store = Store();
        Assert.Equal(GuideOpening.Tour, Plan(store, "0.8.0").Opening);
        Assert.True(store.TourDue);
        Assert.Equal("0.8.0", store.NewsSeenVersion);
        Assert.Equal(GuideOpening.Tour, Plan(store, "0.8.0", existing: true).Opening);
        Page[] newer = [.. News, new("E", "0.9.0")];
        Assert.Equal(GuideOpening.Tour, Plan(store, "0.9.0", newer).Opening);
        GuideSchedule.ClosedTour(store, "0.9.0");
        Assert.False(store.TourDue);
        Assert.Equal("0.9.0", store.TourSeenVersion);
        Assert.Equal(GuideOpening.Nothing, Plan(store, "0.9.0", newer).Opening);
    }

    [Fact]
    public void Test1cFreshInstallLoginLaunchWaits()
    {
        var store = Store();
        Assert.Equal(GuideOpening.Nothing, Plan(store, "0.8.0", quiet: true).Opening);
        Assert.True(store.TourDue);
        Assert.Equal(GuideOpening.Tour, Plan(store, "0.8.0").Opening);
    }

    [Fact]
    public void Test2ExistingInstallAdoptionPagesNeverTheTour()
    {
        var store = Store();
        Page[] adoption = [new("G", "0.8.0"), D];
        var plan = Plan(store, "0.8.0", adoption, existing: true);
        Assert.Equal(GuideOpening.News, plan.Opening);
        Assert.Equal(adoption, plan.Pages);
        Assert.Equal("0", plan.From);
        Assert.False(store.TourDue);
        Assert.Equal("0", store.NewsSeenVersion);
        Assert.All(adoption, page => Assert.Equal(new GuideBadge("0.8.0", false), GuideSchedule.Badge(page, "0")));
    }

    [Fact]
    public void Test3to8VersionMath()
    {
        var plan = Plan(Store("0.4.0"), "0.8.0");
        Assert.Equal(GuideOpening.News, plan.Opening);
        Assert.Equal([B, A, C, D], plan.Pages);
        Assert.Equal("0.4.0", plan.From);
        Assert.Equal(new GuideBadge("0.5.0", false), GuideSchedule.Badge(B, "0.4.0"));
        Assert.Equal(["0.5.0", "0.5.0", "0.6.0", "0.8.0"], GuideSchedule.Pending(News, "0.4.0", "0.8.0")
            .Select(page => GuideSchedule.Badge(page, "0.4.0").Version));
        Assert.Equal([B, D], GuideSchedule.Pending(News, "0.6.0", "0.8.0"));
        Assert.Equal(new GuideBadge("0.7.0", true), GuideSchedule.Badge(B, "0.6.0"));
        Assert.Equal([D], GuideSchedule.Pending(News, "0.7.0", "0.8.0"));
        Assert.Equal(GuideOpening.Nothing, Plan(Store("0.8.0"), "0.8.0").Opening);
        var store = Store("0.8.0");
        Assert.Equal(GuideOpening.Nothing, Plan(store, "0.8.1").Opening);
        Assert.Equal("0.8.1", store.NewsSeenVersion);
        var page = new Page("E", "0.10.0");
        var newer = Plan(Store("0.9.0"), "0.10.0", [.. News, page]);
        Assert.Equal(GuideOpening.News, newer.Opening);
        Assert.Equal([page], newer.Pages);
        Assert.Equal("0.9.0", newer.From);
    }

    [Fact]
    public void Test9Downgrade10PreRelease()
    {
        var store = Store("0.8.0");
        Assert.Equal(GuideOpening.Nothing, Plan(store, "0.6.0").Opening);
        Assert.Equal("0.8.0", store.NewsSeenVersion);
        Assert.Equal(GuideOpening.Nothing, Plan(store, "0.8.0").Opening);
        var beta = Store("0.7.0");
        var plan = Plan(beta, "0.8.0-beta.1");
        Assert.Equal(GuideOpening.News, plan.Opening);
        Assert.Equal([D], plan.Pages);
        Assert.Equal("0.7.0", plan.From);
        GuideSchedule.ClosedNews(beta, "0.7.0", "0.8.0-beta.1");
        Assert.Equal(GuideOpening.Nothing, Plan(beta, "0.8.0").Opening);
    }

    [Fact]
    public void Test11OldSettingOffIgnored12LoginLaunch13Skip()
    {
        var raw = new KitStore(null);
        raw.Set("guide.autoShowNews", false);
        var off = new GuideStore(raw) { NewsSeenVersion = "0.4.0" };
        Assert.Equal(GuideOpening.News, Plan(off, "0.8.0").Opening);
        Assert.Equal(4, Plan(off, "0.8.0").Pages.Count);
        Assert.Equal(4, GuideSchedule.PendingNews(off, News, "0.8.0").Count);
        var manual = GuideSchedule.Manual(off, News, "0.8.0");
        Assert.Equal(4, manual.Pages.Count);
        GuideSchedule.ClosedNews(off, manual.From, "0.8.0");
        Assert.Empty(GuideSchedule.PendingNews(off, News, "0.8.0"));

        var quiet = Store("0.4.0");
        Assert.Equal(GuideOpening.Nothing, Plan(quiet, "0.8.0", quiet: true).Opening);
        Assert.Equal("0.4.0", quiet.NewsSeenVersion);
        var reopened = Plan(quiet, "0.8.0");
        Assert.Equal(GuideOpening.News, reopened.Opening);
        Assert.Equal(4, reopened.Pages.Count);
    }

    [Fact]
    public void Test15Next16Removed18ManualFallback()
    {
        IGuideStamped unreleased = new Page("F", "NEXT");
        Assert.Equal(4, GuideSchedule.Pending<IGuideStamped>([.. News, unreleased], "0.4.0", "0.8.0").Count);
        Assert.False(unreleased.IsReleased);
        Assert.Equal([A, C], GuideSchedule.Pending<Page>([A, C], "0.4.0", "0.8.0"));
        var store = Store("0.8.0");
        store.NewsFrom = "0.6.0";
        Assert.Equal([B, D], GuideSchedule.Manual(store, News, "0.8.0").Pages);
        Assert.Equal([D], GuideSchedule.Manual(Store("0.8.0"), News, "0.8.0").Pages);
        Assert.Empty(GuideSchedule.Manual(store, Array.Empty<Page>(), "0.8.0").Pages);
    }

    private static Changelog Log(int count) => new(string.Join("\n\n", Enumerable.Range(1, count).Reverse()
        .Select(i => $"## [1.{i}] - 2026-01-01\n\n- Change {i}.")));

    [Fact]
    public void OneReleaseWithNoPictureWaitsForAnotherRelease()
    {
        var store = Store("1.0");
        var log = Log(2);
        Assert.Equal(GuideOpening.Nothing, GuideSchedule.Plan<Page>(store, [], "1.1", true, false, log).Opening);
        Assert.Equal("1.0", store.NewsSeenVersion);
        var plan = GuideSchedule.Plan<Page>(store, [], "1.2", true, false, log);
        Assert.Equal(GuideOpening.News, plan.Opening);
        Assert.Empty(plan.Batch.Pages);
        Assert.Equal(["1.2", "1.1"], plan.Batch.Summary!.Releases.Select(release => release.Version));
    }

    [Fact]
    public void SummaryNeedsTwoMissedReleasesAndAnEarlierSeenVersion()
    {
        Page[] pages = [new("first", "1.1"), new("second", "1.2")];
        var log = Log(2);
        Assert.True(GuideSchedule.Batch(pages, "1.2", "1.2", log).IsEmpty);
        Assert.Null(GuideSchedule.Batch(pages, "1.1", "1.2", log).Summary);
        Assert.Null(GuideSchedule.Batch(pages, "0", "1.2", log).Summary);
        Assert.Null(GuideSchedule.Batch(pages, "1.0", "1.2", null).Summary);
        var only = GuideSchedule.Batch<Page>([], "1.0", "1.2-beta.1", log);
        Assert.False(only.IsEmpty);
        Assert.Equal(["1.2", "1.1"], only.Summary!.Releases.Select(release => release.Version));
    }

    [Fact]
    public void SummaryKeepsFiveCoveredPicturesByStampAndAllUnlistedPictures()
    {
        var pictures = Enumerable.Range(1, 15).Select(i => new Page($"p{i}", $"1.{i}"));
        Page[] pages = [new("updated", "1.1", "1.14"), new("unlisted", "1.4.1"), .. pictures];
        var batch = GuideSchedule.Batch(pages, "1.0", "1.15", Log(15));
        Assert.Equal(15, batch.Summary!.Releases.Count);
        Assert.Equal(["p12", "p13", "p14", "p15", "unlisted", "updated"], batch.Pages.Select(page => page.Id).Order());
    }

    [Fact]
    public void ManualReplayKeepsItsBoundsAndDoesNotConsumeNewsInTheTour()
    {
        var log = Log(3);
        var store = Store("1.0");
        var pending = GuideSchedule.PendingNews<Page>(store, [], "1.3", log);
        Assert.Equal(3, pending.Summary!.Releases.Count);
        Assert.Equal(GuideOpening.Nothing, GuideSchedule.Plan<Page>(store, [], "1.3", true, true, log).Opening);
        GuideSchedule.ClosedTour(store, "1.3", consumeNews: false);
        Assert.Equal("1.0", store.NewsSeenVersion);
        Assert.Equal(pending.Summary.Releases, GuideSchedule.Manual<Page>(store, [], "1.3", log).Summary!.Releases);
        GuideSchedule.ClosedNews(store, pending.From, pending.Through);
        Assert.Equal(pending.Summary.Releases, GuideSchedule.Manual<Page>(store, [], "1.3", log).Summary!.Releases);

        var downgrade = GuideSchedule.Manual<Page>(store, [], "1.2", log);
        Assert.Equal("1.2", downgrade.Through);
        Assert.Equal(["1.2", "1.1"], downgrade.Summary!.Releases.Select(release => release.Version));
        GuideSchedule.ClosedNews(store, downgrade.From, downgrade.Through);
        Assert.Equal("1.3", store.NewsSeenVersion);
        Assert.Equal("1.3", store.NewsThrough);

        Assert.Equal(GuideOpening.Nothing, GuideSchedule.Plan<Page>(store, [], "1.5", true, false, log).Opening);
        Assert.Equal("1.5", store.NewsSeenVersion);
        Assert.Equal(pending.Summary.Releases, GuideSchedule.Manual<Page>(store, [], "1.5", Log(5)).Summary!.Releases);
        Assert.Empty(GuideSchedule.Manual(store, new[] { new Page("future", "1.8") }, "0.9", log).Pages);
    }

    [Fact]
    public void ReplayingAnOldPictureLeavesAPicturelessReleaseForTheNextSummary()
    {
        var store = Store("1.0");
        Page[] pages = [new("old", "1.0")];
        var log = Log(2);
        Assert.Equal(GuideOpening.Nothing, GuideSchedule.Plan(store, pages, "1.1", true, false, log).Opening);
        var replay = GuideSchedule.Manual(store, pages, "1.1", log);
        Assert.Equal("old", Assert.Single(replay.Pages).Id);
        GuideSchedule.ClosedNews(store, replay);
        Assert.Equal("1.0", store.NewsSeenVersion);
        Assert.Null(store.NewsFrom);
        Assert.Null(store.NewsThrough);
        var next = GuideSchedule.PendingNews(store, pages, "1.2", log);
        Assert.Equal(["1.2", "1.1"], next.Summary!.Releases.Select(release => release.Version));
        GuideSchedule.ClosedNews(store, next);
        Assert.Equal("1.2", store.NewsSeenVersion);
    }

    [Fact]
    public void Test17Parsing()
    {
        Assert.Equal(GuideVersion.Parse("1.2"), GuideVersion.Parse("1.2.0"));
        Assert.Equal(GuideVersion.Parse("v1.2.0"), GuideVersion.Parse("1.2.0"));
        Assert.Equal(GuideVersion.Parse("1.2.0-beta.1"), GuideVersion.Parse("1.2.0"));
        Assert.Equal(GuideVersion.Parse("  V1.2+build  "), GuideVersion.Parse("1.2.0"));
        Assert.True(GuideVersion.Parse("0.10.0")!.CompareTo(GuideVersion.Parse("0.9.0")) > 0);
        Assert.Null(GuideVersion.Parse("NEXT"));
        Assert.Null(GuideVersion.Parse(""));
        Assert.Null(GuideVersion.Parse("1..2"));
    }

    [Fact]
    public void TestQuietForSupportPersisted()
    {
        var folder = Directory.CreateTempSubdirectory("kit-guide-");
        try
        {
            var path = Path.Combine(folder.FullName, "kit.json");
            var store = new GuideStore(new KitStore(path));
            var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
            Assert.False(GuideSchedule.QuietForSupport(store, now));
            store.AutoOpenedAt = now.AddHours(-23);
            var relaunched = new GuideStore(new KitStore(path));
            Assert.True(GuideSchedule.QuietForSupport(relaunched, now));
            Assert.False(GuideSchedule.QuietForSupport(relaunched, now.AddHours(1)));
            Assert.False(GuideSchedule.QuietForSupport(relaunched, now.AddHours(2)));
            Assert.True(GuideSchedule.QuietForSupport(relaunched, now.AddHours(-24)));
            Assert.False(GuideSchedule.QuietForSupport(relaunched, now.AddHours(-48)));
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public void TourCapsulesUseTheLastClosedTour()
    {
        Assert.Null(GuideSchedule.TourCapsule(A, null));
        Assert.Null(GuideSchedule.TourCapsule(B, "0.7"));
        Assert.Equal("New", GuideSchedule.TourCapsule(B, "0.4"));
        Assert.Equal("Updated", GuideSchedule.TourCapsule(B, "0.5"));
        Assert.Null(GuideSchedule.TourCapsule(B with { Updated = "NEXT" }, "0.5"));
    }
}

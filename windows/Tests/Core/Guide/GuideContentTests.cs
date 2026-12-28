namespace PadinaKit.Tests;

public sealed class GuideContentTests
{
    private static GuideCopy Page(string id, string stamp = "0.1.0") => new()
    {
        Id = id, Introduced = stamp, Title = "Find the tray menu",
        Text = "Click the icon in the corner of the taskbar.", Picture = "The tray menu beside the clock.",
    };

    [Fact]
    public void TestLists()
    {
        var tour = Page("menu");
        var news = Page("guide", "NEXT") with { Title = "New: the guide", ShowInGuide = "menu" };
        Assert.Empty(GuideRules.Check([tour], [news, Page("fixes")]));
        Assert.Contains(GuideRules.Check([], [news]), fault => fault.Contains("needs a page"));
        var faults = GuideRules.Check([tour, tour], [Page("fixes"), news with { ShowInGuide = "more" }, news]);
        Assert.Equal(2, faults.Count(fault => fault.Contains("Duplicate ID")));
        Assert.Contains(faults, fault => fault.Contains("unknown tour page"));
        Assert.Contains(faults, fault => fault.Contains("fixes page must be last"));
        Assert.Contains(GuideRules.Check([tour], Enumerable.Range(0, 13).Select(i => Page($"page-{i}")).ToArray()),
            fault => fault.Contains("at most 12 pages"));
    }

    [Fact]
    public void TestStampsAndCopy()
    {
        var first = Page("menu") with { Updated = "0.0.1", Title = "find the tray menu.", Text = "We ship v0.1. See it! Try it. Keep it.", Picture = "" };
        var second = Page("other", "later") with { Updated = "soon", Changed = new string('z', 91),
            Title = new string('x', 41), Text = new string('y', 241) };
        var faults = GuideRules.Check([first, second], []);
        foreach (var fault in new[] { "Invalid introduced", "Invalid updated", "Updated precedes", "changed line exactly",
                     "40 characters", "240 characters", "90 characters", "Describe the picture", "full stop", "sentence case",
                     "three sentences", "second person", "exclamation", "version numbers" })
            Assert.Contains(faults, text => text.Contains(fault));
    }

    [Fact]
    public void TestDryUpgradeRealPage()
    {
        var store = new GuideStore(new KitStore(null)) { NewsSeenVersion = "0.1.0" };
        var page = Page("dry-run", "0.1.1") with { ShowInGuide = "menu" };
        GuideCopy[] news = [page];
        var plan = GuideSchedule.Plan(store, news, "0.1.1", existingInstall: false, quietLaunch: false);
        Assert.Equal(GuideOpening.News, plan.Opening);
        Assert.Equal([page], plan.Pages);
        Assert.Equal("0.1.0", plan.From);
        Assert.Equal([page], GuideSchedule.PendingNews(store, news, "0.1.1"));
        Assert.Equal("New in 0.1.1", GuideSchedule.Badge(page, "0.1.0").Text);
    }
}

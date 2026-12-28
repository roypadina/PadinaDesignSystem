using System.Text.Json.Nodes;

namespace PadinaKit.Tests;

public sealed class BaseTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("padina-kit-").FullName;
    private string StorePath => Path.Combine(folder, "deep", "kit.json");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private KitApp App(string slug = "kit-sample") =>
        KitApp.From(typeof(BaseTests).Assembly, "Kit Sample", slug, "https://github.com/sample/kit-sample/", folder);

    [Fact]
    public void AnAppKnowsWhatWasBuiltIntoIt()
    {
        var app = App();
        Assert.Equal("3.2.1", app.Version);
        Assert.Equal("https://example.com/appcast.xml", app.UpdateFeed?.AbsoluteUri);
        Assert.Equal("https://github.com/sample/kit-sample/issues", app.Issues.AbsoluteUri);
        // Empty means off: without a key there are no updates, without an address no reports.
        Assert.Null(app.UpdateKey);
        Assert.False(app.CanUpdate);
        Assert.Null(app.FeedbackEndpoint);
    }

    [Theory, InlineData(""), InlineData("Kit"), InlineData("kit sample"), InlineData("../kit")]
    public void ASlugIsPlain(string slug) => Assert.Throws<ArgumentException>(() => App(slug));

    [Fact]
    public void AStoreKeepsItsValues()
    {
        var date = new DateTimeOffset(2026, 12, 28, 10, 30, 0, 123, TimeSpan.FromHours(2));
        var store = new KitStore(StorePath);
        store.Set("a.text", "שלום");
        store.Set("a.flag", true);
        store.Set("a.number", 9_000_000_000);
        store.Set("a.date", date);
        store.Set("a.list", new JsonArray("x", 1));

        var again = new KitStore(StorePath);
        Assert.Equal("שלום", again.Text("a.text"));
        Assert.True(again.Flag("a.flag"));
        Assert.Equal(9_000_000_000, again.Number("a.number"));
        Assert.Equal(date, again.Date("a.date"));
        Assert.Equal("""["x",1]""", again.Node("a.list")?.ToJsonString());

        again.Remove("a.text", "a.flag");
        again.Set("a.list", (string?)null);
        var third = new KitStore(StorePath);
        Assert.Null(third.Text("a.text"));
        Assert.Null(third.Flag("a.flag"));
        Assert.Null(third.Node("a.list"));
        Assert.Equal(9_000_000_000, third.Number("a.number"));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(StorePath)!));  // no drafts left
    }

    [Fact]
    public void AWrongTypeIsNoValue()
    {
        var store = new KitStore(null);
        store.Set("a", "yes");
        store.Set("b", new JsonObject());
        Assert.Null(store.Flag("a"));
        Assert.Null(store.Number("a"));
        Assert.Null(store.Date("a"));
        Assert.Null(store.Text("b"));
        Assert.Null(store.Text("nothing"));
    }

    [Theory, InlineData("{ not json"), InlineData("[1,2,3]"), InlineData("""{"a":1,"a":2}""")]
    public void AnUnreadableFileIsKept(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
        File.WriteAllText(StorePath, text);
        var store = new KitStore(StorePath);
        store.Set("a", "new");
        Assert.Equal("new", new KitStore(StorePath).Text("a"));
        Assert.Equal(text, File.ReadAllText(StorePath + ".unreadable"));
    }

    [Fact]
    public void AChangedCopyIsNotTheStore()
    {
        var store = new KitStore(null);
        store.Set("a", new JsonObject { ["n"] = 1 });
        store.Node("a")!["n"] = 2;
        Assert.Equal(1, (int)store.Node("a")!["n"]!);
    }

    [Fact]
    public async Task ManyThreadsLoseNothing()
    {
        var store = new KitStore(StorePath);
        await Task.WhenAll(Enumerable.Range(0, 40).Select(i => Task.Run(() => store.Set($"k{i}", i))));
        var again = new KitStore(StorePath);
        Assert.All(Enumerable.Range(0, 40), i => Assert.Equal(i, again.Number($"k{i}")));
    }
}

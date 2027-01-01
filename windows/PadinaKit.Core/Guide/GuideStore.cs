namespace PadinaKit;

/// <summary>What the guide remembers between launches.</summary>
public sealed class GuideStore(KitStore store)
{
    /// <summary>A fresh install still needs its first tour.</summary>
    public bool TourDue
    {
        get => store.Flag("guide.tourDue") ?? false;
        set => store.Set("guide.tourDue", value);
    }

    /// <summary>The app version when the user last closed the tour.</summary>
    public string? TourSeenVersion
    {
        get => store.Text("guide.tourSeenVersion");
        set => store.Set("guide.tourSeenVersion", value);
    }

    /// <summary>News up through this version is seen or skipped. Null before the first launch.</summary>
    public string? NewsSeenVersion
    {
        get => store.Text("guide.newsSeenVersion");
        set => store.Set("guide.newsSeenVersion", value);
    }

    /// <summary>The seen version before the last news batch, so it can be opened again.</summary>
    public string? NewsFrom
    {
        get => store.Text("guide.newsFrom");
        set => store.Set("guide.newsFrom", value);
    }

    internal string? NewsThrough
    {
        get => store.Text("guide.newsThrough");
        set => store.Set("guide.newsThrough", value);
    }

    /// <summary>When the guide last opened automatically, for the support card's quiet day.</summary>
    public DateTimeOffset? AutoOpenedAt
    {
        get => store.Date("guide.autoOpenedAt");
        set
        {
            if (value is { } date) store.Set("guide.autoOpenedAt", date);
            else store.Remove("guide.autoOpenedAt");
        }
    }
}

namespace PadinaKit;

/// <summary>The versions in which a guide page first appeared and most recently changed.</summary>
public interface IGuideStamped
{
    /// <summary>The original version, or NEXT before release.</summary>
    string Introduced { get; }

    /// <summary>The latest version that changed the page, if any.</summary>
    string? Updated { get; }

    /// <summary>The version that decides when to show the page.</summary>
    string Stamp => Updated ?? Introduced;

    /// <summary>Whether the stamp parses as a version.</summary>
    bool IsReleased => GuideVersion.Parse(Stamp) is not null;
}

/// <summary>A guide page's words and stamps, independent of how its picture is drawn.</summary>
public record GuideCopy : IGuideStamped
{
    /// <summary>The page's identifier within its list.</summary>
    public required string Id { get; init; }

    /// <inheritdoc/>
    public required string Introduced { get; init; }

    /// <inheritdoc/>
    public string? Updated { get; init; }

    /// <summary>The short line shown to users who already had this feature.</summary>
    public string? Changed { get; init; }

    /// <summary>The page's heading.</summary>
    public required string Title { get; init; }

    /// <summary>The page's main text.</summary>
    public required string Text { get; init; }

    /// <summary>The screen reader's description of the picture.</summary>
    public required string Picture { get; init; }

    /// <summary>The corresponding tour page ID, when a news page offers Show in Guide.</summary>
    public string? ShowInGuide { get; init; }
}

/// <summary>The version and kind of change shown above a news page's title.</summary>
public sealed record GuideBadge(string Version, bool IsUpdated)
{
    /// <summary>The text shown to the user.</summary>
    public string Text => IsUpdated ? $"Updated in {Version}" : $"New in {Version}";
}

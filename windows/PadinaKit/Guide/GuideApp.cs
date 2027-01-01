using System.Windows;

namespace PadinaKit;

/// <summary>A guide page with a factory for its inert, made-up illustration.</summary>
public sealed record GuidePage : GuideCopy
{
    /// <summary>Creates a fresh WPF element each time this page is shown.</summary>
    public required Func<FrameworkElement> Art { get; init; }
}

/// <summary>The app's tour and news, busy check, and optional release notes and embedded changelog.</summary>
public sealed record GuideApp(
    IReadOnlyList<GuidePage> Tour,
    IReadOnlyList<GuidePage> News,
    Func<bool> IsBusy,
    Uri? ReleaseNotes = null,
    string? Changelog = null)
{
    public void Deconstruct(out IReadOnlyList<GuidePage> tour, out IReadOnlyList<GuidePage> news, out Func<bool> isBusy,
        out Uri? releaseNotes) => (tour, news, isBusy, releaseNotes) = (Tour, News, IsBusy, ReleaseNotes);
}

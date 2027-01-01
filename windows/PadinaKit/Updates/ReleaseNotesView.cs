using System.Diagnostics;
using System.Windows;
using PadinaDesign;
using static PadinaDesign.PD;

namespace PadinaKit;

internal static class ReleaseNotesView
{
    internal static FrameworkElement Sections(IReadOnlyList<UpdateNotes> releases) => V(12,
        [.. releases.Select(release => V(4, Text(release.Heading, PDFont.Title, wrap: true).Heading(2),
            new PDSelectable(release.Text, PDFont.Body).Named($"Release notes for {release.Version}")))]);

    internal static void OpenAll(KitApp app)
    {
        var uri = $"{app.Repo.AbsoluteUri.TrimEnd('/')}/blob/main/CHANGELOG.md";
        Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose();
    }
}

using System.Globalization;
using System.Text.RegularExpressions;

namespace PadinaKit;

/// <summary>Checks the guide content an app supplies.</summary>
public static class GuideRules
{
    private static readonly Regex We = new(@"\bwe\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Version = new(@"(?<!\w)[vV]?[0-9]+(?:\.[0-9]+)+\b");
    private static readonly Regex Sentences = new(@"[.!?…。！？]+(?=\s|$)");

    /// <summary>Lists faults in page IDs, stamps, copy, and links. An empty list means the checks passed.</summary>
    public static IReadOnlyList<string> Check(IReadOnlyList<GuideCopy> tour, IReadOnlyList<GuideCopy> news)
    {
        var faults = new List<string>();
        if (tour.Count == 0) faults.Add("The tour needs a page.");
        if (news.Count > 12) faults.Add("What's New can have at most 12 pages.");
        if (news.Take(news.Count - 1).Any(page => page.Id == "fixes")) faults.Add("The fixes page must be last.");

        var tourIds = CheckList("Tour", tour);
        CheckList("What's New", news);
        foreach (var page in tour)
            if (page.ShowInGuide is not null) faults.Add($"Tour / {page.Id}: Show in Guide is for news pages.");
        foreach (var page in news)
            if (page.ShowInGuide is { } id && !tourIds.Contains(id))
                faults.Add($"What's New / {page.Id}: Show in Guide points to unknown tour page '{id}'.");
        return faults;

        HashSet<string> CheckList(string list, IReadOnlyList<GuideCopy> pages)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var page in pages)
            {
                void Fault(string text) => faults.Add($"{list} / {page.Id}: {text}");
                if (string.IsNullOrWhiteSpace(page.Id)) Fault("Give the page an ID.");
                if (!ids.Add(page.Id)) Fault("Duplicate ID.");
                var introduced = GuideVersion.Parse(page.Introduced);
                var updated = page.Updated is { } stamp ? GuideVersion.Parse(stamp) : null;
                if (introduced is null && page.Introduced != "NEXT") Fault("Invalid introduced stamp.");
                if (updated is null && page.Updated is not (null or "NEXT")) Fault("Invalid updated stamp.");
                if (introduced is not null && updated is not null && introduced.CompareTo(updated) > 0)
                    Fault("Updated precedes introduced.");
                if ((page.Updated is null) != (page.Changed is null)) Fault("Supply a changed line exactly when updated.");

                if (Length(page.Title) > 40) Fault("Title exceeds 40 characters.");
                if (Length(page.Text) > 240) Fault("Text exceeds 240 characters.");
                if (page.Changed is { } changed && Length(changed) > 90) Fault("Changed line exceeds 90 characters.");
                if (string.IsNullOrWhiteSpace(page.Picture)) Fault("Describe the picture.");
                var title = page.Title.Trim();
                if (title.EndsWith('.') || title.EndsWith('。')) Fault("Omit the full stop in the title.");
                if (title.StartsWith("New:", StringComparison.OrdinalIgnoreCase) && (list == "Tour" || page.Id != "guide"))
                    Fault("Only the adoption page can start with New:.");
                if (char.IsLower(title.FirstOrDefault(char.IsLetter))) Fault("Start the title in sentence case.");
                var text = page.Text.TrimEnd();
                var endings = Sentences.Matches(text);
                var sentenceCount = endings.Count;
                if (endings.Count == 0 || endings[^1].Index + endings[^1].Length < text.Length) sentenceCount++;
                if (sentenceCount > 3) Fault("Use at most three sentences.");
                foreach (var words in new[] { page.Title, page.Text, page.Changed ?? "" })
                {
                    if (words.Contains('!') || words.Contains('！')) Fault("Omit exclamation marks.");
                    if (We.IsMatch(words)) Fault("Use second person and omit 'we'.");
                    if (Version.IsMatch(words)) Fault("Omit version numbers.");
                }
            }
            return ids;
        }
    }

    private static int Length(string text) => new StringInfo(text).LengthInTextElements;
}

using System.Text.RegularExpressions;

namespace PadinaKit;

internal sealed record ChangelogSection(string Version, string? Date, string Body)
{
    internal UpdateNotes Plain() => new(Version, Date, Changelog.Plain(Body));
}

internal sealed class Changelog
{
    private static readonly Regex Reference = new(@"^ {0,3}\[[^\]]+\]:[ \t]*\S");
    private readonly string? legacyBody;

    internal IReadOnlyList<ChangelogSection> Releases { get; }
    internal bool IsVersioned { get; }

    internal Changelog(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var end = lines.Length;
        while (end > 0 && (string.IsNullOrWhiteSpace(lines[end - 1]) || Reference.IsMatch(lines[end - 1])))
            end--;

        var sections = new Dictionary<GuideVersion, ChangelogSection>();
        string? version = null, date = null;
        var start = 0;
        char? fence = null;
        for (var i = 0; i < end; i++)
        {
            var line = lines[i];
            var trimmed = line.Trim();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                if (fence == trimmed[0]) fence = null;
                else fence ??= trimmed[0];
                continue;
            }
            if (fence is not null || !line.StartsWith("## ", StringComparison.Ordinal)) continue;

            Finish(i);
            var parts = line[3..].Split(" - ");
            version = parts[0].Trim();
            if (version.StartsWith('[') && version.EndsWith(']')) version = version[1..^1];
            date = parts.Length > 1 ? parts[1] : null;
            IsVersioned |= GuideVersion.Parse(version) is not null || version.Equals("Unreleased", StringComparison.OrdinalIgnoreCase);
            start = i + 1;
        }
        Finish(end);
        Releases = sections.OrderByDescending(entry => entry.Key).Select(entry => entry.Value).ToArray();
        if (!IsVersioned && Join(0, end) is { Length: > 0 } body) legacyBody = body;

        void Finish(int until)
        {
            if (version is not null && GuideVersion.Parse(version) is { } number && !sections.ContainsKey(number))
                sections.Add(number, new(version, date, Join(start, until)));
        }

        string Join(int from, int until) => string.Join('\n', lines, from, until - from).Trim();
    }

    internal IReadOnlyList<ChangelogSection> Sections(string installed, string offered)
    {
        if (GuideVersion.Parse(installed) is not { } lower || GuideVersion.Parse(offered) is not { } upper ||
            lower.CompareTo(upper) >= 0) return [];
        if (legacyBody is not null) return [new(offered, null, legacyBody)];
        return Releases.Where(section => GuideVersion.Parse(section.Version) is { } version &&
            version.CompareTo(lower) > 0 && version.CompareTo(upper) <= 0).ToArray();
    }

    private static readonly Regex Links = new(@"\[([^\]]+)\]\([^)]+\)");
    private static readonly Regex Headings = new(@"^#+ *", RegexOptions.Multiline);
    private static readonly Regex Bullets = new(@"^- ", RegexOptions.Multiline);

    internal static string Plain(string markdown)
    {
        var text = Headings.Replace(Links.Replace(markdown, "$1"), "");
        return Bullets.Replace(text.Replace("**", "").Replace("`", ""), "• ").Replace("]]>", "] ]>");
    }
}

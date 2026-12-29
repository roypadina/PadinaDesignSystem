using System.Reflection;

namespace PadinaKit;

/// <summary>Who the app is. One record, made at the start and given to every part.</summary>
public sealed record KitApp
{
    /// <summary>As people read it: "Kit Sample".</summary>
    public required string Name { get; init; }

    /// <summary>Lower case, digits and "-": the app's name in the update feed, for the feedback relay and in the setup.</summary>
    public required string Slug { get; init; }

    /// <summary>https://github.com/owner/repo. Issues, releases and updates belong to this one.</summary>
    public required Uri Repo { get; init; }

    /// <summary>"1.26.0": the program file says it, nothing else does.</summary>
    public required string Version { get; init; }

    /// <summary>The app's data folder. The kit keeps <c>kit.json</c> and the folder <c>Updates</c> there, and <c>report-draft.json</c> while a report is not sent.</summary>
    public required string DataFolder { get; init; }

    /// <summary>The signed update feed and the key it must be signed with (base64). Null: this build does not update itself.</summary>
    public Uri? UpdateFeed { get; init; }
    public string? UpdateKey { get; init; }

    /// <summary>Where reports and usage data go. Null: reports open GitHub, and no usage data exists.</summary>
    public Uri? FeedbackEndpoint { get; init; }

    public bool CanUpdate => UpdateFeed is not null && UpdateKey is not null;
    public Uri Issues => new($"{Repo.AbsoluteUri.TrimEnd('/')}/issues");
    public Uri Releases => new($"{Repo.AbsoluteUri.TrimEnd('/')}/releases");

    /// <summary>Version, feed, key and endpoint as they were built into <paramref name="program"/> (see PadinaKit.targets).</summary>
    public static KitApp From(Assembly program, string name, string slug, string repo, string dataFolder)
    {
        if (slug.Length is 0 or > 40 || slug.Any(c => c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '-')))
            throw new ArgumentException("lower case letters, digits and - only", nameof(slug));
        var built = program.GetCustomAttributes<AssemblyMetadataAttribute>().ToLookup(a => a.Key, a => a.Value);
        string? Built(string key) => built[key].FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();
        var version = program.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        return new KitApp
        {
            Name = name,
            Slug = slug,
            Repo = new Uri(repo),
            Version = version.Split('+')[0],
            DataFolder = dataFolder,
            UpdateFeed = Built("KitUpdateFeed") is { } feed ? new Uri(feed) : null,
            UpdateKey = Built("KitUpdateKey"),
            FeedbackEndpoint = Built("KitFeedbackEndpoint") is { } endpoint ? new Uri(endpoint) : null,
        };
    }
}

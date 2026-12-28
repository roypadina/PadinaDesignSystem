using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace PadinaKit;

/// <summary>The two public GitHub issue forms.</summary>
public enum FeedbackKind { Bug, Feature }

/// <summary>A report failure as shown in the form.</summary>
public enum FeedbackFailure { Offline, Busy, Server }

/// <summary>The created issue, or a failure and the prefilled GitHub fallback.</summary>
public sealed record FeedbackResult(int? Number, Uri Link, FeedbackFailure? Failure = null);

/// <summary>Sends reports to the relay and builds the prefilled GitHub issue form.</summary>
public sealed class FeedbackClient(KitApp app)
{
    internal const int TitleLimit = 120, DetailsLimit = 4000;
    internal HttpClient Http { get; init; } = ContactRelay.Http;

    /// <summary>The GitHub form with the title, details and optional diagnostics filled in.</summary>
    public Uri GitHubUrl(FeedbackKind kind, string title, string details, IReadOnlyList<string>? diagnostics = null)
    {
        var bug = kind == FeedbackKind.Bug;
        var text = Prefix(details, 3000);
        if (diagnostics is { Count: > 0 }) text += "\n\n" + string.Join('\n', diagnostics);
        var start = $"{app.Issues.AbsoluteUri}/new?template={(bug ? "bug_report.yml" : "feature_request.yml")}" +
            $"&title={Uri.EscapeDataString(Prefix(title, TitleLimit))}&{(bug ? "what-happened" : "problem")}=";
        var starts = StringInfo.ParseCombiningCharacters(text);
        var count = starts.Length;
        while (true)
        {
            var url = start + Uri.EscapeDataString(count == starts.Length ? text : text[..starts[count]]);
            if (Encoding.UTF8.GetByteCount(url) <= 6000 || count == 0) return new Uri(url);
            count -= Math.Max(1, count / 10);
        }
    }

    /// <summary>Posts to the relay and returns the issue link or the GitHub fallback.</summary>
    public async Task<FeedbackResult> SendAsync(FeedbackKind kind, string title, string details,
        IReadOnlyList<string>? diagnostics, int openedSeconds, CancellationToken cancellation = default)
    {
        title = Prefix(title.Trim(), TitleLimit);
        details = Prefix(details, DetailsLimit);
        FeedbackResult Failed(FeedbackFailure? reason) => new(null, GitHubUrl(kind, title, details, diagnostics), reason);
        if (ContactRelay.Target(app.FeedbackEndpoint, "issue") is not { } target)
            return Failed(app.FeedbackEndpoint is null ? null : FeedbackFailure.Server);
        if (title.Length == 0 || string.IsNullOrWhiteSpace(details) || openedSeconds < 3)
            return Failed(FeedbackFailure.Server);

        using var request = ContactRelay.Post(target, app.Slug, JsonContent.Create(new
        {
            app = app.Slug, kind = kind == FeedbackKind.Bug ? "bug" : "feature", title, details,
            diagnostics = diagnostics ?? [], log = Array.Empty<string>(), openedSeconds, website = ""
        }));
        try
        {
            using var response = await Http.SendAsync(request, cancellation);
            if (response.StatusCode == HttpStatusCode.TooManyRequests) return Failed(FeedbackFailure.Busy);
            if (!response.IsSuccessStatusCode) return Failed(FeedbackFailure.Server);
            var issue = await response.Content.ReadFromJsonAsync<Issue>(cancellation);
            return issue is { Number: > 0, Url: { IsAbsoluteUri: true, Scheme: "https", Host: "github.com", UserInfo: "", IsDefaultPort: true } link }
                ? new(issue.Number, link) : Failed(FeedbackFailure.Server);
        }
        catch (JsonException) { return Failed(FeedbackFailure.Server); }
        catch (Exception e) when (ContactRelay.NetworkError(e) && !cancellation.IsCancellationRequested)
        {
            return Failed(FeedbackFailure.Offline);
        }
    }

    /// <summary>The first line of the optional app and system details.</summary>
    public static string SystemDetails(KitApp app, int build) =>
        $"{app.Name} {app.Version} ({build}) · Windows {UsageData.WindowsVersion(Environment.OSVersion.Version.Build)} · {UsageData.ArchitectureName}";

    /// <summary>The relay failure text and the available next action.</summary>
    public static string Message(FeedbackFailure failure) => failure switch
    {
        FeedbackFailure.Offline => "Couldn't reach the feedback server. Check your connection and try again, or open the report on GitHub.",
        FeedbackFailure.Busy => "Too many reports from this network right now. Try again later, or open the report on GitHub.",
        _ => "The feedback server couldn't take the report. Try again, or open it on GitHub."
    };

    internal static string Prefix(string text, int limit)
    {
        if (text.Length <= limit) return text;
        var elements = StringInfo.ParseCombiningCharacters(text);
        return elements.Length <= limit ? text : text[..elements[limit]];
    }

    private sealed record Issue(int Number, Uri? Url);
}

internal static class ContactRelay
{
    internal static readonly HttpClient Http = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false
    }) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 64000 };

    internal static Uri? Target(Uri? endpoint, string part)
    {
        if (endpoint is not { IsAbsoluteUri: true, UserInfo: "", Query: "", Fragment: "" } ||
            (endpoint.Scheme != "https" && !(endpoint.Scheme == "http" && endpoint.IsLoopback))) return null;
        return new Uri($"{endpoint.AbsoluteUri.TrimEnd('/')}/v1/{part}");
    }

    internal static HttpRequestMessage Post(Uri target, string slug, HttpContent content)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, target) { Content = content };
        request.Headers.UserAgent.ParseAdd(slug);
        request.Headers.AcceptLanguage.ParseAdd("en");
        return request;
    }

    internal static bool NetworkError(Exception error) =>
        error is HttpRequestException or IOException or OperationCanceledException;
}

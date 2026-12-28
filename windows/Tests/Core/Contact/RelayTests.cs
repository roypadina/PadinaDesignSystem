using System.Net;
using System.Text.Json;

namespace PadinaKit.Tests;

public sealed class RelayTests
{
    internal static KitApp App(string? endpoint = "https://example.invalid/base", string path = ".") => new()
    {
        Name = "Sample", Slug = "sample-windows", Version = "1.2.3",
        Repo = new Uri("https://github.com/example/sample"), DataFolder = path,
        FeedbackEndpoint = endpoint is null ? null : new Uri(endpoint),
        UpdateFeed = new Uri("https://example.invalid/feed"), UpdateKey = "sample"
    };

    [Fact]
    public void GitHubPrefillsTheIssueTemplateAndKeepsHebrewAndEmojiUrlsShort()
    {
        var client = new FeedbackClient(App());
        var bug = client.GitHubUrl(FeedbackKind.Bug, "באג", string.Concat(Enumerable.Repeat("התראה 🔔 ", 600)), ["v1"]);
        Assert.True(bug.AbsoluteUri.Length <= 6000);
        Assert.Contains("what-happened=", bug.Query);
        var feature = client.GitHubUrl(FeedbackKind.Feature, "One & Two", "x", ["v1"]);
        Assert.Equal("/example/sample/issues/new", feature.AbsolutePath);
        Assert.Equal("?template=feature_request.yml&title=One%20%26%20Two&problem=x%0A%0Av1", feature.Query);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("http://example.invalid")]
    [InlineData("https://name@example.invalid")]
    [InlineData("https://example.invalid/?unsafe=yes")]
    [InlineData("file:///report")]
    public async Task MissingOrInsecureEndpointUsesGitHub(string? endpoint)
    {
        using var http = new HttpClient(new LocalHandler((_, _) => throw new InvalidOperationException("must use fallback")));
        var result = await new FeedbackClient(App(endpoint)) { Http = http }
            .SendAsync(FeedbackKind.Bug, "title", "details", null, 3, TestContext.Current.CancellationToken);
        Assert.Null(result.Number);
        Assert.Equal("github.com", result.Link.Host);
        Assert.Equal(endpoint is null ? (FeedbackFailure?)null : FeedbackFailure.Server, result.Failure);
    }

    [Fact]
    public async Task PostUsesTheSwiftPayloadAndHeaders()
    {
        using var http = new HttpClient(new LocalHandler(async (request, token) =>
        {
            Assert.Equal("http://127.0.0.1:8787/base/v1/issue", request.RequestUri?.AbsoluteUri);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("sample-windows", request.Headers.UserAgent.ToString());
            Assert.Equal("en", request.Headers.AcceptLanguage.ToString());
            Assert.False(request.Headers.Contains("Cookie"));
            Assert.Equal("application/json", request.Content?.Headers.ContentType?.MediaType);
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            var p = json.RootElement;
            Assert.Equal("sample-windows", p.GetProperty("app").GetString());
            Assert.Equal("bug", p.GetProperty("kind").GetString());
            Assert.Equal(120, p.GetProperty("title").GetString()!.Length);
            Assert.Equal(4000, p.GetProperty("details").GetString()!.Length);
            Assert.Equal("Windows", p.GetProperty("diagnostics")[0].GetString());
            Assert.Equal(0, p.GetProperty("log").GetArrayLength());
            Assert.Equal("", p.GetProperty("website").GetString());
            Assert.Equal(3, p.GetProperty("openedSeconds").GetInt32());
            return Answer(201, """{"number":41,"url":"https://github.com/example/sample/issues/41"}""");
        }));
        var client = new FeedbackClient(App("http://127.0.0.1:8787/base")) { Http = http };
        var result = await client.SendAsync(FeedbackKind.Bug, " " + new string('x', 122), new string('y', 4002), ["Windows"],
            3, TestContext.Current.CancellationToken);
        Assert.Equal(41, result.Number);
        Assert.Null(result.Failure);
    }

    [Theory]
    [InlineData(429, "", FeedbackFailure.Busy)]
    [InlineData(302, "", FeedbackFailure.Server)]
    [InlineData(502, "", FeedbackFailure.Server)]
    [InlineData(200, "bad json", FeedbackFailure.Server)]
    [InlineData(200, """{"number":1,"url":"https://github.com.example.invalid/issue"}""", FeedbackFailure.Server)]
    [InlineData(200, """{"number":1,"url":"http://github.com/example/sample/issues/1"}""", FeedbackFailure.Server)]
    public async Task RelayFailuresKeepThePrefilledFallback(int status, string body, FeedbackFailure expected)
    {
        using var http = new HttpClient(new LocalHandler((_, _) => Task.FromResult(Answer(status, body))));
        var client = new FeedbackClient(App()) { Http = http };
        var result = await client.SendAsync(FeedbackKind.Feature, "title", "details", null, 3, TestContext.Current.CancellationToken);
        Assert.Null(result.Number);
        Assert.Equal(expected, result.Failure);
        Assert.Contains("problem=details", result.Link.Query);
    }

    [Fact]
    public async Task ConnectionFailureIsOffline()
    {
        using var http = new HttpClient(new LocalHandler((_, _) => throw new HttpRequestException()));
        var client = new FeedbackClient(App()) { Http = http };
        var result = await client.SendAsync(FeedbackKind.Bug, "title", "details", null, 3, TestContext.Current.CancellationToken);
        Assert.Equal(FeedbackFailure.Offline, result.Failure);
    }

    internal static HttpResponseMessage Answer(int status, string body = "") =>
        new((HttpStatusCode)status) { Content = new StringContent(body) };

    internal sealed class LocalHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            reply(request, cancellationToken);
    }
}

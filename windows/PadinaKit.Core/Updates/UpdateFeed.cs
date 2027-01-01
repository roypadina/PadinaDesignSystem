using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using NetSparkleUpdater.AppCastHandlers;
using NetSparkleUpdater.Enums;
using NetSparkleUpdater.SignatureVerifiers;

namespace PadinaKit;

internal sealed record UpdateRelease(string Version, Version Number, string Notes, Uri Address, long Length, string Signature)
{
    internal IReadOnlyList<UpdateNotes> Releases { get; init; } = [];
}

internal sealed class UpdateFeed(KitApp app, TimeProvider clock) : IDisposable
{
    private static readonly XNamespace Kit = "https://padina.dev/kit";
    private static readonly XNamespace Sparkle = XMLAppCastGenerator.SparkleNamespace;
    private readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = Timeout.InfiniteTimeSpan };
    private bool TestFeed => app.UpdateFeed is { Scheme: "http", IsLoopback: true };

    internal static Version? Number(string? words)
    {
        if (words is null) return null;
        var parts = words.Split('.');
        if (parts.Length > 4) return null;
        var numbers = new int[4];
        for (var i = 0; i < parts.Length; i++)
            if (parts[i].Any(c => !char.IsAsciiDigit(c)) || !int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
                return null;
        return new Version(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    /// <summary>The newer version in the feed, and whether the repo has published anything at all.</summary>
    internal async Task<(UpdateRelease? Newer, bool Published)> Check(CancellationToken stop)
    {
        var address = app.UpdateFeed!;
        var running = Number(app.Version) ?? throw new InvalidDataException();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45), clock);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop, deadline.Token);
        var token = limit.Token;
        var signatureAddress = new UriBuilder(address) { Path = address.AbsolutePath + ".signature" }.Uri;
        var signed = await ReadSmall(signatureAddress, 1024, token);
        var bytes = await ReadSmall(address, 2 * 1024 * 1024, token);
        if (signed is null && bytes is null) return (null, false);
        if (signed is null || bytes is null) throw new InvalidDataException();
        var signature = Encoding.UTF8.GetString(signed).Trim();
        if (!IsSignature(signature) || Checker().VerifySignature(signature, bytes) != ValidationResult.Valid)
            throw new InvalidDataException();

        using var data = new MemoryStream(bytes);
        using var xml = XmlReader.Create(data, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var items = XDocument.Load(xml).Element("rss")?.Element("channel")?.Elements("item").ToArray();
        if (items is not { Length: > 0 } ||
            items.Any(item => (string?)item.Attribute(Kit + "app") != app.Slug))
            throw new InvalidDataException();

        UpdateRelease? best = null;
        string? changelog = null;
        foreach (var item in items)
        {
            var enclosure = item.Element("enclosure") ?? item.Element(Sparkle + "enclosure");
            var version = (string?)item.Element(Sparkle + "version") ?? (string?)enclosure?.Attribute(Sparkle + "version");
            var number = Number(version) ?? throw new InvalidDataException();
            if (number <= running) continue;

            var os = (string?)enclosure?.Attribute(Sparkle + "os");
            if (os is not null && !os.Equals("windows", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            var setupSignature = (string?)enclosure?.Attribute(Sparkle + XMLAppCastGenerator.Ed25519SignatureAttribute)
                ?? (string?)enclosure?.Attribute(Sparkle + XMLAppCastGenerator.SignatureAttribute);
            if (!Uri.TryCreate((string?)enclosure?.Attribute("url"), UriKind.Absolute, out var setup) ||
                !IsSetupAddress(setup) || !IsSignature(setupSignature) ||
                !long.TryParse((string?)enclosure?.Attribute("length"), NumberStyles.None, CultureInfo.InvariantCulture, out var length) ||
                length <= 0)
                throw new InvalidDataException();

            if (best is null || number > best.Number)
            {
                best = new(version!, number, item.Element("description")?.Value.Trim() ?? "", setup, length, setupSignature!);
                changelog = item.Element(Kit + "changelog")?.Value;
            }
        }
        if (best is null) return (null, true);
        var releases = changelog is null ? [new UpdateNotes(best.Version, null, best.Notes)] :
            new Changelog(changelog).Sections(app.Version, best.Version).Select(section => section.Plain()).ToArray();
        return (best with { Releases = Array.AsReadOnly(releases) }, true);
    }

    internal async Task Download(UpdateRelease release, string path, Action<int> progress, CancellationToken stop)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(15), clock);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop, deadline.Token);
        var token = limit.Token;
        using var response = await Get(release.Address, setup: true, token) ?? throw new InvalidDataException();
        if (response.Content.Headers.ContentLength is long length && length != release.Length)
            throw new InvalidDataException();
        await using var source = await response.Content.ReadAsStreamAsync(token);
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
        var buffer = new byte[81920];
        long received = 0;
        var percent = 0;
        while (true)
        {
            // Read at most one extra byte to detect a body larger than the signed size.
            var remaining = release.Length - received;
            var toRead = remaining < buffer.Length ? (int)remaining + 1 : buffer.Length;
            var count = await source.ReadAsync(buffer.AsMemory(0, toRead), token);
            if (count == 0) break;
            if (count > remaining) throw new InvalidDataException();
            await file.WriteAsync(buffer.AsMemory(0, count), token);
            received += count;
            var next = (int)(100.0 * received / release.Length);
            if (next != percent) progress(percent = next);
        }
        if (received != release.Length) throw new InvalidDataException();
    }

    internal void VerifySetup(UpdateRelease release, FileStream held)
    {
        if (held.Length != release.Length ||
            Checker().VerifySignatureOfFile(release.Signature, held.Name) != ValidationResult.Valid)
            throw new InvalidDataException();
    }

    public void Dispose() => http.Dispose();

    private Ed25519Checker Checker() => new(SecurityMode.Strict, app.UpdateKey, publicKeyFile: null, readFileBeingVerifiedInChunks: true);

    private static bool IsSignature(string? signature) =>
        signature is not null && Convert.TryFromBase64String(signature, stackalloc byte[64], out var size) && size == 64;

    private async Task<byte[]?> ReadSmall(Uri address, int limit, CancellationToken token)
    {
        using var response = await Get(address, setup: false, token);
        if (response is null) return null;
        await using var source = await response.Content.ReadAsStreamAsync(token);
        var bytes = new byte[limit + 1];
        var count = await source.ReadAtLeastAsync(bytes, bytes.Length, false, token);
        if (count > limit) throw new InvalidDataException();
        return bytes[..count];
    }

    /// <summary>Null when the address itself is not there. A release that only lacks the file redirects first: that is an error.</summary>
    private async Task<HttpResponseMessage?> Get(Uri address, bool setup, CancellationToken token)
    {
        var origin = address;
        for (var hop = 0; hop <= 5; hop++)
        {
            if (!IsWebAddress(address)) throw new InvalidDataException();
            var response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, token);
            if (response.IsSuccessStatusCode) return response;
            using (response)
            {
                if (hop == 0 && response.StatusCode == HttpStatusCode.NotFound) return null;
                if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308) ||
                    response.Headers.Location is not { } location ||
                    !Uri.TryCreate(address, location, out var next) || !IsWebAddress(next) ||
                    !((SameOrigin(origin, next) && (!setup || IsSetupAddress(next))) || GitHubAsset(origin, next)))
                    throw new InvalidDataException();
                address = next;
            }
        }
        throw new InvalidDataException();
    }

    private bool IsWebAddress(Uri address) =>
        address.IsAbsoluteUri && address.UserInfo.Length == 0 && address.Fragment.Length == 0 &&
        (address.Scheme == "https" || (TestFeed && address is { Scheme: "http", IsLoopback: true }));

    internal bool IsSetupAddress(Uri address)
    {
        // In a test build both the feed and the setup come from this PC, so the app's code can keep its real repo.
        if (!IsWebAddress(address) || !(SameOrigin(app.Repo, address) || (TestFeed && SameOrigin(app.UpdateFeed!, address)))) return false;
        var prefix = app.Repo.AbsolutePath.TrimEnd('/') + "/releases/download/";
        var path = address.AbsolutePath;
        if (!path.StartsWith(prefix, StringComparison.Ordinal)) return false;
        var parts = path[prefix.Length..].Split('/');
        return parts.Length >= 2 && parts.All(SafeSegment) && parts[^1].EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    private static bool SafeSegment(string value)
    {
        var decoded = Uri.UnescapeDataString(value);
        return decoded is not ("" or "." or "..") &&
            !decoded.Any(c => char.IsControl(c) || c is '/' or '\\' or '%' or '?' or '#');
    }

    private static bool SameOrigin(Uri a, Uri b) => a.Scheme == b.Scheme && a.IdnHost == b.IdnHost && a.Port == b.Port;

    // GitHub serves release downloads on its asset hosts, including the appcast itself.
    private static bool GitHubAsset(Uri origin, Uri destination) =>
        origin is { Scheme: "https", IdnHost: "github.com", IsDefaultPort: true } &&
        destination is { Scheme: "https", IsDefaultPort: true, IdnHost: "release-assets.githubusercontent.com" or "objects.githubusercontent.com" };
}

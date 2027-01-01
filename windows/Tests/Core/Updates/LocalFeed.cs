using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Chaos.NaCl;

namespace PadinaKit.Tests;

internal sealed class LocalFeed : IAsyncDisposable
{
    internal const string SetupPath = "/owner/harbor/releases/download/v2/Harbor-Setup.exe";
    private static readonly XNamespace Sparkle = "http://www.andymatuschak.org/xml-namespaces/sparkle";
    private static readonly XNamespace Kit = "https://padina.dev/kit";
    private readonly byte[] signingKey;
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly ConcurrentDictionary<string, Response> responses = new();
    private readonly Task serving;
    private sealed record Response(byte[] Bytes, bool SendLength = true, string? Location = null);

    internal LocalFeed()
    {
        Ed25519.KeyPairFromSeed(out var publicKey, out signingKey, RandomNumberGenerator.GetBytes(32));
        Key = Convert.ToBase64String(publicKey);
        listener.Start();
        Origin = new($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}");
        serving = Serve();
    }

    internal Uri Origin { get; }
    internal string Key { get; }
    internal ConcurrentQueue<string> Requests { get; } = new();
    internal Uri At(string path) => new(Origin, path);
    internal byte[] Setup { get; } = "made-up setup contents"u8.ToArray();
    internal string Sign(byte[] bytes) => Convert.ToBase64String(Ed25519.Sign(bytes, signingKey));

    internal byte[] Cast(params XElement[] items) =>
        Encoding.UTF8.GetBytes(new XElement("rss", new XAttribute("version", "2.0"),
            new XAttribute(XNamespace.Xmlns + "sparkle", Sparkle), new XAttribute(XNamespace.Xmlns + "kit", Kit),
            new XElement("channel", items)).ToString());

    internal XElement Item(string version = "2.0", string slug = "harbor", string? url = null, string? signature = null,
        long? length = null, bool omitSignature = false)
    {
        var enclosure = new XElement("enclosure", new XAttribute("url", url ?? At(SetupPath).AbsoluteUri),
            new XAttribute("length", length ?? Setup.Length), new XAttribute(Sparkle + "version", version));
        if (!omitSignature) enclosure.Add(new XAttribute(Sparkle + "edSignature", signature ?? Sign(Setup)));
        return new XElement("item", new XAttribute(Kit + "app", slug),
            new XElement("description", new XCData("<script>plain text</script>\nA made-up release.")),
            new XElement(Sparkle + "releaseNotesLink", At("/never-read")), enclosure);
    }

    internal void Publish(byte[]? cast = null, string? signature = null, bool missingSignature = false)
    {
        cast ??= Cast(Item());
        Put("/appcast.xml", cast);
        if (missingSignature) responses.TryRemove("/appcast.xml.signature", out _);
        else Put("/appcast.xml.signature", Encoding.UTF8.GetBytes(signature ?? Sign(cast)));
        Put(SetupPath, Setup);
    }

    internal void Put(string path, byte[] body, bool sendLength = true) => responses[path] = new(body, sendLength);

    internal void Withdraw() => responses.Clear();

    internal void Redirect(string path, string location) => responses[path] = new([], Location: location);

    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();
        try { await serving; }
        // Windows can report a cancelled accept as a socket error.
        catch (Exception e) when (stop.IsCancellationRequested && e is OperationCanceledException or SocketException { SocketErrorCode: SocketError.OperationAborted }) { }
        finally
        {
            listener.Stop();  // only after the loop: it may be about to accept
            stop.Dispose();
        }
    }

    private async Task Serve()
    {
        while (!stop.IsCancellationRequested)
        {
            using var client = await listener.AcceptTcpClientAsync(stop.Token);
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, leaveOpen: true);
            var request = await reader.ReadLineAsync(stop.Token);
            if (request?.Split(' ') is not [_, var path, _]) continue;
            while (await reader.ReadLineAsync(stop.Token) is { Length: > 0 }) { }
            Requests.Enqueue(path);
            var found = responses.TryGetValue(path, out var response);
            var status = !found ? "404 Not Found" : response!.Location is null ? "200 OK" : "302 Found";
            response ??= new([]);
            var headers = $"HTTP/1.1 {status}\r\nConnection: close\r\n";
            if (response.SendLength) headers += $"Content-Length: {response.Bytes.Length}\r\n";
            if (response.Location is not null) headers += $"Location: {response.Location}\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(headers + "\r\n"), stop.Token);
            await stream.WriteAsync(response.Bytes, stop.Token);
        }
    }
}

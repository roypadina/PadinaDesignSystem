using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Chaos.NaCl;

switch (args)
{
    case ["key", var keyFile]:
        Ed25519.KeyPairFromSeed(out var publicKey, out var privateKey, RandomNumberGenerator.GetBytes(32));
        File.WriteAllBytes(keyFile, privateKey);
        Console.WriteLine(Convert.ToBase64String(publicKey));
        return 0;
    case ["serve", var port, var key, var slug, var version, var repo, var setup, var log, .. var options]
        when int.TryParse(port, out var number) && number is > 0 and <= 65535 && options is [] or ["--changed"]:
        await Serve(number, key, slug, version, repo, setup, log, options.Length != 0);
        return 0;
    case ["sign", var key, var file]:
        Console.WriteLine(Convert.ToBase64String(Ed25519.Sign(File.ReadAllBytes(file), File.ReadAllBytes(key))));
        return 0;
    case ["github", var certificate, var repo, var version, var folder, var log]:
        await GitHub.Serve(certificate, repo.Trim('/'), version, folder, log);
        return 0;
    default:
        Console.Error.WriteLine("updateserver key <file>");
        Console.Error.WriteLine("updateserver serve <port> <key file> <slug> <version> <repo path> <setup.exe> <requests log> [--changed]");
        Console.Error.WriteLine("updateserver sign <key file> <file>");
        Console.Error.WriteLine("updateserver github <certificate.pfx> <repo path> <version> <folder with the release's files> <requests log>");
        return 1;
}

static async Task Serve(int port, string key, string slug, string version, string repo, string setup, string log, bool changed)
{
    using var stop = new CancellationTokenSource();
    var signingKey = File.ReadAllBytes(key);
    string Sign(byte[] bytes) => Convert.ToBase64String(Ed25519.Sign(bytes, signingKey));

    var length = new FileInfo(setup).Length;
    if (length == 0) throw new InvalidDataException("Setup is empty.");
    var setupPath = $"/{repo.Trim('/')}/releases/download/v{version}/{Uri.EscapeDataString(Path.GetFileName(setup))}";
    XNamespace sparkle = "http://www.andymatuschak.org/xml-namespaces/sparkle";
    XNamespace kit = "https://padina.dev/kit";
    // Ed25519.Sign needs the whole file. Sign it once and stream every download.
    var feed = Encoding.UTF8.GetBytes(new XElement("rss", new XAttribute("version", "2.0"),
        new XAttribute(XNamespace.Xmlns + "sparkle", sparkle), new XAttribute(XNamespace.Xmlns + "kit", kit),
        new XElement("channel", new XElement("item", new XAttribute(kit + "app", slug),
            new XElement("description", $"Update to {version}."),
            new XElement("enclosure", new XAttribute("url", $"http://127.0.0.1:{port}{setupPath}"),
                new XAttribute("length", length), new XAttribute(sparkle + "version", version),
                new XAttribute(sparkle + "edSignature", Sign(File.ReadAllBytes(setup))))))).ToString());
    var signature = Encoding.UTF8.GetBytes(Sign(feed));
    using var requests = new StreamWriter(log) { AutoFlush = true };
    using var listener = new TcpListener(IPAddress.Loopback, port);
    listener.Start();
    Console.WriteLine("Ready");
    var stdin = Console.OpenStandardInput().CopyToAsync(Stream.Null);
    var serving = ServeRequests();
    try
    {
        await await Task.WhenAny(stdin, serving);
    }
    finally
    {
        await stop.CancelAsync();
        // The listener closes after the loop: the loop may be about to accept.
        try { await serving; }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }

    async Task ServeRequests()
    {
        while (!stop.IsCancellationRequested)
        {
            using var client = await listener.AcceptTcpClientAsync(stop.Token);
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, leaveOpen: true);
            try
            {
                var request = await reader.ReadLineAsync(stop.Token);
                if (request?.Split(' ') is not [_, var path, _]) continue;
                while (await reader.ReadLineAsync(stop.Token) is { Length: > 0 }) { }
                requests.WriteLine(path);
                if (path == setupPath)
                {
                    using var file = File.OpenRead(setup);
                    await Headers("200 OK", length);
                    if (changed) stream.WriteByte((byte)(file.ReadByte() ^ 1));
                    await file.CopyToAsync(stream, stop.Token);
                }
                else
                {
                    var body = path switch
                    {
                        "/appcast.xml" => feed,
                        "/appcast.xml.signature" => signature,
                        _ => []
                    };
                    await Headers(body.Length == 0 ? "404 Not Found" : "200 OK", body.Length);
                    await stream.WriteAsync(body, stop.Token);
                }
            }
            catch (IOException) when (!stop.IsCancellationRequested)
            {
                // A client can leave in the middle of a download.
            }

            Task Headers(string status, long size) => stream.WriteAsync(
                Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nConnection: close\r\nContent-Length: {size}\r\n\r\n"), stop.Token).AsTask();
        }
    }
}

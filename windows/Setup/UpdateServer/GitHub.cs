using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

/// <summary>Answers on this PC as GitHub does for one repo with one release, or with none. Tests a release before it is public.</summary>
internal static class GitHub
{
    private const string Assets = "release-assets.githubusercontent.com";

    /// <param name="folder">The release's files. Empty: the repo has no release.</param>
    internal static async Task Serve(string certificate, string repo, string version, string folder, string log)
    {
        using var identity = X509CertificateLoader.LoadPkcs12FromFile(certificate, "");
        using var requests = TextWriter.Synchronized(new StreamWriter(log) { AutoFlush = true });
        using var listener = new TcpListener(IPAddress.Loopback, 443);
        listener.Start();
        Console.WriteLine("Ready");
        var end = Console.OpenStandardInput().CopyToAsync(Stream.Null);
        while (true)
        {
            var next = listener.AcceptTcpClientAsync();
            if (await Task.WhenAny(end, next) == end) return;
            _ = Answer(await next);
        }

        async Task Answer(TcpClient connection)
        {
            // Another program on this PC can ask github.com too, and leave at any point.
            try
            {
                using var client = connection;
                using var stream = new SslStream(client.GetStream());
                await stream.AuthenticateAsServerAsync(identity);
                using var reader = new StreamReader(stream, leaveOpen: true);
                if ((await reader.ReadLineAsync())?.Split(' ') is not [_, var path, _]) return;
                var host = "";
                while (await reader.ReadLineAsync() is { Length: > 0 } line)
                    if (line.StartsWith("Host:", StringComparison.OrdinalIgnoreCase)) host = line[5..].Trim();
                requests.WriteLine(host + path);

                var newest = $"/{repo}/releases/latest/download/";
                var release = $"/{repo}/releases/download/v{version}/";
                var file = Path.Combine(folder, Path.GetFileName(path));
                var there = File.Exists(file);
                if (host == Assets && there)
                {
                    using var body = File.OpenRead(file);
                    await Headers("200 OK", body.Length);
                    await body.CopyToAsync(stream);
                    await stream.FlushAsync();
                    requests.WriteLine($"sent {Path.GetFileName(path)}");
                }
                else if (host != Assets && path.StartsWith(newest, StringComparison.Ordinal) && Directory.EnumerateFiles(folder).Any())
                    await Headers("302 Found", 0, $"https://github.com{release}{path[newest.Length..]}");
                else if (host != Assets && path.StartsWith(release, StringComparison.Ordinal) && there)
                    await Headers("302 Found", 0, $"https://{Assets}/{Path.GetFileName(path)}");
                else await Headers("404 Not Found", 0);
                await stream.FlushAsync();

                Task Headers(string status, long size, string? location = null) => stream.WriteAsync(Encoding.ASCII.GetBytes(
                    $"HTTP/1.1 {status}\r\nConnection: close\r\nContent-Length: {size}\r\n{(location is null ? "" : $"Location: {location}\r\n")}\r\n")).AsTask();
            }
            catch (Exception e) when (e is IOException or AuthenticationException or SocketException) { }
        }
    }
}

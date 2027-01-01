using System.Globalization;
using PadinaKit;

namespace HistoryKitWriter;

public static class Program
{
    public static int Main(string[] args)
    {
        var (mode, path) = (args[0], args[1]);
        var history = new NoticeHistory(path);
        if (mode == "read")
        {
            var loaded = history.LoadNow();
            if (loaded.Problem is not null) return 1;
            Console.WriteLine(string.Join(",", loaded.Entries.SelectMany(entry => entry.Steps).Select(step => step.What)));
            return 0;
        }

        var ready = args[2];
        var go = args[3];
        if (mode is "lock" or "exclusive")
        {
            using var held = mode == "lock"
                ? File.Open(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None)
                : File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
            File.WriteAllText(ready, "");
            return WaitFor(go) ? 0 : 2;
        }

        _ = history.LoadNow();
        File.WriteAllText(ready, "");
        if (!WaitFor(go)) return 2;
        history.Step(NoticeHistory.Id("deleted"), new(DateTimeOffset.UtcNow, NoticeWhat.Acted, NoticeWho.App));
        for (var i = 0; i < 30; i++)
            history.Begin(new() { Kind = "test", Title = "Child " + i.ToString(CultureInfo.InvariantCulture) });
        history.Present(new() { Id = NoticeHistory.Id("shared"), Kind = "test", Title = "Shared" });
        return history.Flush(TimeSpan.FromSeconds(15)) ? 0 : 3;
    }

    private static bool WaitFor(string signal) => SpinWait.SpinUntil(() => File.Exists(signal), TimeSpan.FromSeconds(15));
}

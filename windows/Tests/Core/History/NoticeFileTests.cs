using System.Diagnostics;
using static PadinaKit.NoticeWhat;
using static PadinaKit.NoticeHistory.WritePhase;

namespace PadinaKit.Tests;

public sealed partial class NoticeHistoryTests
{
    [Fact]
    public async Task TwoProcessesKeepTheirWritesAroundARewrite()
    {
        var history = new NoticeHistory(Store);
        var deleted = Notice("Deleted") with { Id = NoticeHistory.Id("deleted") };
        var shared = Notice("Shared") with { Id = NoticeHistory.Id("shared") };
        history.BeginNow(deleted);
        await WithChild("write", async (child, go) =>
        {
            Assert.Single(history.Remove(entry => entry.Id == deleted.Id));
            File.WriteAllText(go, "");
            for (var i = 0; i < 30; i++) history.Begin(Notice($"Parent {i}"));
            history.Present(shared, at: Start);
            Assert.True(history.Flush(TimeSpan.FromSeconds(15)));
            await Exited(child);
        });
        var entries = new NoticeHistory(Store).LoadNow().Entries;
        Assert.Equal(61, entries.Count);
        Assert.DoesNotContain(entries, entry => entry.Id == deleted.Id);
        Assert.Equal(new[] { Shown, ShownAgain }, Assert.Single(entries, entry => entry.Id == shared.Id).Steps.Select(step => step.What));
    }

    [Fact]
    public async Task ASeparateLockHolderBoundsFlushAndStopsRepeatedWaits()
    {
        var history = new NoticeHistory(Store);
        var entry = Notice("Kept");
        history.BeginNow(entry);
        await WithChild("lock", async (child, go) =>
        {
            var timer = Stopwatch.StartNew();
            for (var i = 0; i < 20; i++) history.Step(entry.Id, new(Start, Acted, NoticeWho.You));
            Assert.False(history.Flush(TimeSpan.FromMilliseconds(100)));
            Assert.True(history.Flush(TimeSpan.FromSeconds(6)));
            Assert.Null(history.Count(1));
            Assert.InRange(timer.Elapsed.TotalSeconds, 1.5, 6);
            File.WriteAllText(go, "");
            await Exited(child);
        });
        Assert.Equal(entry, Assert.Single(history.LoadNow().Entries));
    }

    [Fact]
    public async Task AFailedReadIsRetriedEvenWhenTheFileStampDidNotChange()
    {
        var history = new NoticeHistory(Store);
        var entry = Notice("Temporary lock");
        history.BeginNow(entry);
        Assert.Equal(entry, Assert.Single(history.LoadNow().Entries));
        Assert.False(history.ChangedOnDisk());
        await WithChild("lock", async (child, go) =>
        {
            var failure = await history.Load();
            Assert.NotNull(failure.Problem);
            Assert.False(failure.NewerFile);
            Assert.True(history.ChangedOnDisk());
            File.WriteAllText(go, "");
            await Exited(child);
        });
        Assert.True(history.ChangedOnDisk());
        Assert.Equal(entry, Assert.Single(history.LoadNow().Entries));
        Assert.False(history.ChangedOnDisk());
    }

    [Fact]
    public void AReaderMayKeepTheOldFileOpenThroughEachReplacement()
    {
        var history = new NoticeHistory(Store);
        history.BeginNow(Notice());
        using var stream = File.Open(Store, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        var oldHeader = reader.ReadLine();
        var removed = history.Remove(_ => true);
        Assert.Empty(new NoticeHistory(Store).LoadNow().Entries);
        history.Restore(removed);
        Assert.Equal(Assert.Single(removed), Assert.Single(new NoticeHistory(Store).LoadNow().Entries));
        Assert.Equal("{\"notices\":1}", oldHeader);
        Assert.Contains("Fictional task", reader.ReadToEnd());
    }

    [Fact]
    public async Task AWindowsReaderThatLetsGoAllowsTheReplacement()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Requires Windows file sharing and file IDs.");
        var history = new NoticeHistory(Store);
        history.BeginNow(Notice());
        await WithChild("exclusive", async (child, go) =>
        {
            var clear = Task.Run(history.Clear, TestContext.Current.CancellationToken);
            await Task.Delay(200, TestContext.Current.CancellationToken);
            File.WriteAllText(go, "");
            await Exited(child);
            await clear;
        });
        Assert.Empty(new NoticeHistory(Store).LoadNow().Entries);
    }

    [Fact]
    public async Task ALastingWindowsRefusalKeepsTheOriginal()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Requires Windows file sharing and file IDs.");
        var history = new NoticeHistory(Store);
        var entry = Notice("Kept");
        history.BeginNow(entry);
        var original = File.ReadAllText(Store);
        await WithChild("exclusive", async (child, go) =>
        {
            Assert.Throws<NoticeHistoryException>(history.Clear);
            File.WriteAllText(go, "");
            await Exited(child);
        });
        Assert.Equal(original, File.ReadAllText(Store));
        Assert.Equal(entry, Assert.Single(history.LoadNow().Entries));
    }

    [Fact]
    public void APermissionFailureKeepsTheOriginalAndReportsFailedEdits()
    {
        if (OperatingSystem.IsWindows()) return;
        var history = new NoticeHistory(Store);
        var entry = Notice("Kept");
        history.BeginNow(entry);
        var original = File.ReadAllText(Store);
        const UnixFileMode read = UnixFileMode.UserRead;
        const UnixFileMode write = UnixFileMode.UserWrite;
        const UnixFileMode execute = UnixFileMode.UserExecute;
        try
        {
            File.SetUnixFileMode(folder, read | execute);
            Assert.Throws<NoticeHistoryException>(history.Clear);
            Assert.Throws<NoticeHistoryException>(() => history.Remove(_ => true));
            Assert.Equal(original, File.ReadAllText(Store));
            File.SetUnixFileMode(Store, read);
            history.StepNow(entry.Id, new(Start, TimedOut, NoticeWho.App));
            Assert.Equal(entry, Assert.Single(history.LoadNow().Entries));
        }
        finally { File.SetUnixFileMode(folder, read | write | execute); }
    }

    [Theory]
    [InlineData("BeforeWrite", false, "shown")]
    [InlineData("AfterWrite", false, "shown")]
    [InlineData("AfterCommit", false, "shown,acted")]
    [InlineData("BeforeWrite", true, "shown")]
    [InlineData("AfterWrite", true, "shown")]
    [InlineData("AfterCommit", true, "")]
    public async Task AnotherProcessReadsOnlyCommittedChanges(string failure, bool replace, string expected)
    {
        var history = new NoticeHistory(Store);
        var entry = Notice();
        history.BeginNow(entry);
        var phase = Enum.Parse<NoticeHistory.WritePhase>(failure);
        Assert.SkipUnless(!OperatingSystem.IsWindows() || !replace || phase != AfterWrite,
            "The Unix draft path exposes a checkpoint before rename.");
        history.WriteCheckpoint = checkpoint =>
        {
            if (checkpoint == phase) throw new IOException("Made-up write failure");
        };
        if (replace) Assert.Throws<NoticeHistoryException>(history.Clear);
        else history.StepNow(entry.Id, new(Start, Acted, NoticeWho.You));
        history.WriteCheckpoint = null;

        using var child = StartWriter("read", Store);
        var read = child.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await Exited(child);
        Assert.Equal(expected, (await read).TrimEnd('\r', '\n'));
        Assert.Equal(expected, string.Join(",", history.LoadNow().Entries.SelectMany(item => item.Steps).Select(step => step.What)));
        history.StepNow(entry.Id, new(Start, Closed, NoticeWho.You));
        Assert.Equal(expected.Length == 0 ? "" : expected + ",closed",
            string.Join(",", new NoticeHistory(Store).LoadNow().Entries.SelectMany(item => item.Steps).Select(step => step.What)));
    }

    [Fact]
    public void DiskChangeOnWindowsUsesTheFileId()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Requires Windows file sharing and file IDs.");
        var first = new NoticeHistory(Store);
        var entry = Notice("One");
        first.BeginNow(entry);
        Assert.Single(first.LoadNow().Entries);
        var time = File.GetLastWriteTimeUtc(Store);
        var length = new FileInfo(Store).Length;
        var other = Path.Combine(folder, "other");
        var replacement = new NoticeHistory(other);
        replacement.BeginNow(entry with { Title = "Two" });
        File.SetLastWriteTimeUtc(other, time);
        File.Move(other, Store, overwrite: true);
        Assert.Equal(length, new FileInfo(Store).Length);
        Assert.Equal(time, File.GetLastWriteTimeUtc(Store));
        Assert.True(first.ChangedOnDisk());
        Assert.Equal("Two", Assert.Single(first.LoadNow().Entries).Title);
    }

    [Fact]
    public void UnknownJsonAndExactNumbersSurviveARewrite()
    {
        const string number = "123456789012345678901234567890.0001234e+012";
        File.WriteAllText(Store, $$$"""
            {"z":{"b":true,"a":{{{number}}}},"notices":1}
            {"wrapper":{{{number}}},"entry":{"id":"01234567-89ab-cdef-8000-000000000001","kind":"test","title":"River","place":"Hill","refs":{},"future":{{{number}}},"steps":[{"at":"2027-01-01T10:00:00.000Z","what":"aFutureWhat","who":"aFutureWho","data":[{{{number}}}, "שלום / river"]}]}}
            {"wrapper":{{{number}}},"id":"01234567-89ab-cdef-8000-000000000001","step":{"at":"2027-01-01T10:01:00.000Z","what":"anotherFutureWhat","who":"aFutureWho"}}
            """ + "\n");
        var history = new NoticeHistory(Store);
        var entry = Assert.Single(history.LoadNow().Entries);
        history.Restore(history.Remove(_ => true));
        var content = File.ReadAllText(Store);
        Assert.StartsWith("{\"notices\":1,\"z\":{\"a\":" + number + ",\"b\":true}}\n", content);
        Assert.Contains("\"future\":" + number, content);
        Assert.Contains("\"data\":[" + number, content);
        Assert.Equal(2, content.Split("\"wrapper\":" + number, StringSplitOptions.None).Length - 1);
        Assert.Contains("01234567-89AB-CDEF-8000-000000000001", content);
        Assert.Equal(entry, Assert.Single(new NoticeHistory(Store).LoadNow().Entries));
    }

    [Fact]
    public void ASymbolicLinkIsNotUsedAsTheHistory()
    {
        if (OperatingSystem.IsWindows()) return;
        var target = Path.Combine(folder, "target");
        var original = "{\"notices\":1}\n";
        File.WriteAllText(target, original);
        File.CreateSymbolicLink(Store, target);
        var history = new NoticeHistory(Store);
        Assert.NotNull(history.LoadNow().Problem);
        Assert.Throws<NoticeHistoryException>(history.Clear);
        history.BeginNow(Notice());
        Assert.Equal(original, File.ReadAllText(target));
        Assert.NotNull(new FileInfo(Store).LinkTarget);
    }

    private async Task WithChild(string mode, Func<Process, string, Task> use)
    {
        var ready = Path.Combine(folder, "ready");
        var go = Path.Combine(folder, "go");
        using var child = StartWriter(mode, Store, ready, go);
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(8));
            while (!File.Exists(ready) && !child.HasExited) await Task.Delay(10, deadline.Token);
            Assert.True(File.Exists(ready));
            await use(child, go);
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill();
                await child.WaitForExitAsync();
            }
        }
    }

    private static Process StartWriter(params string[] args)
    {
        var runner = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet";
        var runtime = Path.ChangeExtension(typeof(NoticeHistoryTests).Assembly.Location, ".runtimeconfig.json");
        var writer = typeof(HistoryKitWriter.Program).Assembly.Location;
        var info = new ProcessStartInfo(runner) { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var arg in new[] { "exec", "--runtimeconfig", runtime, writer }.Concat(args)) info.ArgumentList.Add(arg);
        return Process.Start(info)!;
    }

    private static async Task Exited(Process child)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        await child.WaitForExitAsync(deadline.Token);
        Assert.Equal(0, child.ExitCode);
    }
}

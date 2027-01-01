using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Xml.Linq;

namespace PadinaKit.Tests;

public sealed class UpdaterTests : IAsyncLifetime
{
    private readonly string folder = Directory.CreateTempSubdirectory("padina-update-").FullName;
    private readonly LocalFeed server = new();
    private readonly TestTime clock = new();
    private readonly KitStore store = new(null);
    private readonly List<UpdateState> changes = [];
    private readonly List<bool> shows = [];
    private readonly List<string> handover = [];
    private readonly List<ProcessStartInfo> starts = [];
    private int nextDownload;
    private bool setupGetsReady = true;
    private string? busy;
    private TimeSpan idle;
    private Func<string?>? askBusy;
    private Func<CancellationToken, Task> finish = _ => Task.CompletedTask;
    private static readonly Task StillOpen = new TaskCompletionSource().Task;
    private Func<ProcessStartInfo, Task?> launch = _ => StillOpen;

    private string Downloads => Path.Combine(folder, "Updates");
    private KitApp App => new()
    {
        Name = "Harbor", Slug = "harbor", Version = "1.0", DataFolder = folder, Repo = server.At("/owner/harbor"),
        UpdateFeed = server.At("/appcast.xml"), UpdateKey = server.Key
    };

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await server.DisposeAsync();
        Directory.Delete(folder, recursive: true);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("unsigned")]
    [InlineData("changed")]
    [InlineData("wrong key")]
    [InlineData("other app")]
    [InlineData("missing app")]
    [InlineData("missing setup signature")]
    [InlineData("invalid setup signature")]
    [InlineData("invalid length")]
    [InlineData("DTD")]
    public async Task BadFeedsAreRefusedBeforeAnySetupRequest(string fault)
    {
        var cast = server.Cast(server.Item());
        var app = App;
        switch (fault)
        {
            case "missing": server.Publish(missingSignature: true); break;
            case "unsigned": server.Publish(signature: ""); break;
            case "changed": server.Publish([.. cast, (byte)' '], server.Sign(cast)); break;
            case "wrong key":
                await using (var other = new LocalFeed()) app = app with { UpdateKey = other.Key };
                server.Publish();
                break;
            case "other app": server.Publish(server.Cast(server.Item(slug: "another-app"))); break;
            case "missing app":
                var item = server.Item();
                item.Attribute(XName.Get("app", "https://padina.dev/kit"))!.Remove();
                server.Publish(server.Cast(item));
                break;
            case "missing setup signature": server.Publish(server.Cast(server.Item(omitSignature: true))); break;
            case "invalid setup signature": server.Publish(server.Cast(server.Item(signature: "invalid"))); break;
            case "invalid length": server.Publish(server.Cast(server.Item(length: 0))); break;
            case "DTD": server.Publish([.. Encoding.UTF8.GetBytes("<!DOCTYPE rss [<!ENTITY a 'words'>]>"), .. cast]); break;
        }
        using var updater = Make(app);
        await updater.CheckNow();
        await updater.Install();
        Assert.Equal(UpdateStatus.Failed, updater.State.Status);
        Assert.StartsWith("Could not check", updater.State.Message);
        Assert.All(server.Requests, path => Assert.StartsWith("/appcast.xml", path));
        Assert.False(Directory.Exists(Downloads));
        Assert.Empty(starts);
    }

    [Fact]
    public async Task ARepoWithoutAReleaseIsNoError()
    {
        // A version that was offered and then taken back is no longer offered.
        server.Publish();
        using var updater = Make();
        await updater.CheckNow();
        Assert.Equal(UpdateStatus.Available, updater.State.Status);

        server.Withdraw();
        await updater.CheckNow();
        Assert.Equal(UpdateStatus.UpToDate, updater.State.Status);
        Assert.Equal("There is no published version right now.", updater.State.Message);
        Assert.Equal(updater.State.Message, updater.LastCheckResult);
        await updater.Install();
        Assert.Empty(starts);
    }

    [Fact]
    public async Task AReleaseWithoutItsFeedIsAnError()
    {
        // GitHub's answer then: a redirect to the release, and nothing there.
        foreach (var file in new[] { "/appcast.xml", "/appcast.xml.signature" })
            server.Redirect(file, "/owner/harbor/releases/download/v2" + file);
        using var updater = Make();
        await updater.CheckNow();
        Assert.Equal(UpdateStatus.Failed, updater.State.Status);
        Assert.StartsWith("Could not check", updater.LastCheckResult);
    }

    [Theory]
    [InlineData("/other/harbor/releases/download/v2/Setup.exe")]
    [InlineData("/owner/harbor-other/releases/download/v2/Setup.exe")]
    [InlineData("/owner/harbor/releases/download/v2/Setup.zip")]
    [InlineData("/owner/harbor/releases/download/v2%2Felse/Setup.exe")]
    [InlineData("/owner/harbor/releases/download/v2/%2e%2e/%2e%2e/Setup.exe")]
    [InlineData("http://downloads.example/owner/harbor/releases/download/v2/Setup.exe")]
    [InlineData("https://downloads.example/owner/harbor/releases/download/v2/Setup.exe")]
    [InlineData("ftp://127.0.0.1/owner/harbor/releases/download/v2/Setup.exe")]
    public async Task OnlyThisReposSetupCanBeDownloaded(string url)
    {
        server.Publish(server.Cast(server.Item(url: url.StartsWith('/') ? server.At(url).AbsoluteUri : url)));
        using var updater = Make();
        await updater.CheckNow();
        await updater.Install();
        Assert.Equal(UpdateStatus.Failed, updater.State.Status);
        Assert.All(server.Requests, path => Assert.StartsWith("/appcast.xml", path));
        Assert.Empty(starts);
    }

    [Fact]
    public void HttpLoopbackIsOnlyForABuiltInHttpLoopbackFeed()
    {
        var path = server.At(LocalFeed.SetupPath);
        using var http = new UpdateFeed(App, clock);
        using var https = new UpdateFeed(App with { UpdateFeed = new Uri("https://127.0.0.1/appcast.xml") }, clock);
        using var remote = new UpdateFeed(App with { UpdateFeed = new Uri("http://example.com/appcast.xml") }, clock);
        Assert.True(http.IsSetupAddress(path));
        using var separateLoopback = new UpdateFeed(App with { UpdateFeed = new Uri("http://localhost:43123/appcast.xml") }, clock);
        Assert.True(separateLoopback.IsSetupAddress(path));
        var real = new Uri("https://github.com/owner/harbor");
        using var testBuild = new UpdateFeed(App with { Repo = real }, clock);
        using var released = new UpdateFeed(App with { Repo = real, UpdateFeed = new Uri("https://github.com/owner/harbor/appcast.xml") }, clock);
        Assert.True(testBuild.IsSetupAddress(path));
        Assert.False(testBuild.IsSetupAddress(server.At("/other/harbor/releases/download/v2/Setup.exe")));
        Assert.False(released.IsSetupAddress(path));
        Assert.False(https.IsSetupAddress(path));
        Assert.False(remote.IsSetupAddress(path));
    }

    [Fact]
    public async Task AnHttpsReleaseOfThisRepoIsAccepted()
    {
        var repo = new Uri("https://github.com/owner/harbor");
        server.Publish(server.Cast(server.Item(url: "https://github.com/owner/harbor/releases/download/v2/Harbor%20Setup.exe?download=1")));
        using var updater = Make(App with { Repo = repo });
        await updater.CheckNow();
        Assert.Equal(UpdateStatus.Available, updater.State.Status);
        Assert.Equal("<script>plain text</script>\nA made-up release.", updater.State.Notes);
        Assert.DoesNotContain("/never-read", server.Requests);
    }

    [Theory]
    [InlineData("feed")]
    [InlineData("setup")]
    public async Task RedirectsCannotLeaveTheAllowedOrigin(string redirect)
    {
        await using var other = new LocalFeed();
        server.Publish();
        var path = redirect == "feed" ? "/appcast.xml" : LocalFeed.SetupPath;
        server.Redirect(path, other.At(path).AbsoluteUri);
        using var updater = Make();
        await updater.CheckNow();
        await updater.Install();
        Assert.Equal(UpdateStatus.Failed, updater.State.Status);
        Assert.Empty(other.Requests);
        Assert.Empty(starts);
    }

    [Theory]
    [InlineData("0.99.99.99", UpdateStatus.UpToDate)]
    [InlineData("1", UpdateStatus.UpToDate)]
    [InlineData("1.0.0.0", UpdateStatus.UpToDate)]
    [InlineData("1.0.0.1", UpdateStatus.Available)]
    [InlineData("2", UpdateStatus.Available)]
    [InlineData("2.0.0.0.1", UpdateStatus.Failed)]
    [InlineData("2.0-beta", UpdateStatus.Failed)]
    [InlineData("+2", UpdateStatus.Failed)]
    [InlineData(" 2", UpdateStatus.Failed)]
    public async Task OnlyHigherPlainNumericVersionsAreOffered(string version, UpdateStatus status)
    {
        server.Publish(server.Cast(server.Item(version)));
        using var updater = Make();
        await updater.CheckNow();
        Assert.Equal(status, updater.State.Status);
        if (status == UpdateStatus.UpToDate) Assert.Equal("You have the newest version.", updater.State.Message);
        Assert.Equal([true], shows);
        Assert.DoesNotContain(LocalFeed.SetupPath, server.Requests);
    }

    [Fact]
    public async Task HighestVersionWinsNumerically()
    {
        server.Publish(server.Cast(server.Item("1.9"), server.Item("1.10"), server.Item("1.9.9")));
        using var updater = Make();
        await updater.CheckNow();
        Assert.Equal("1.10", updater.State.Version);
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("truncated")]
    [InlineData("oversize")]
    [InlineData("oversize without length")]
    public async Task AnUnverifiedOrWrongSizeDownloadIsDeleted(string fault)
    {
        server.Publish();
        var body = server.Setup.ToArray();
        if (fault == "changed") body[0] ^= 1;
        if (fault == "truncated") body = body[..^1];
        if (fault.StartsWith("oversize")) body = [.. body, 42];
        server.Put(LocalFeed.SetupPath, body, sendLength: fault != "oversize without length");
        using var updater = Make();
        await updater.CheckNow();
        await updater.Install();
        Assert.Equal(UpdateStatus.Failed, updater.State.Status);
        Assert.Empty(starts);
        Assert.Empty(Directory.GetFiles(Downloads));
    }

    [Fact]
    public async Task TheSetupIsCheckedAgainAfterFinishingWork()
    {
        server.Publish();
        finish = _ =>
        {
            var path = Assert.Single(Directory.GetFiles(Downloads));
            var changed = File.ReadAllBytes(path);
            changed[0] ^= 1;
            File.WriteAllBytes(path, changed);
            return Task.CompletedTask;
        };
        using var updater = Make();
        await updater.CheckNow();
        await updater.Install();
        Assert.Contains(changes, s => s.Status == UpdateStatus.Ready);
        Assert.Equal(UpdateStatus.Failed, updater.State.Status);
        Assert.Contains("could not be verified", updater.State.Message);
        Assert.Empty(starts);
        Assert.Empty(Directory.GetFiles(Downloads));
        Assert.Equal(["finish"], handover);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SetupGetsOnlyTheExpectedArgumentsAndEnvironment(bool background)
    {
        server.Publish();
        Directory.CreateDirectory(Downloads);
        var stale = Path.Combine(Downloads, $"setup-{Guid.NewGuid():N}.exe");
        File.WriteAllText(stale, "old setup");
        var unrelated = Path.Combine(Downloads, "keep.exe");
        File.WriteAllText(unrelated, "unrelated");
        var dummy = $"PADINAKIT_TEST_{Guid.NewGuid():N}";
        Environment.SetEnvironmentVariable(dummy, "app-only value");
        try
        {
            launch = command =>
            {
                Assert.Equal(server.Setup, File.ReadAllBytes(command.FileName));
                if (OperatingSystem.IsWindows())
                {
                    Assert.ThrowsAny<IOException>(() => File.OpenWrite(command.FileName).Dispose());
                    Assert.ThrowsAny<IOException>(() => File.Move(command.FileName, command.FileName + ".moved"));
                }
                return StillOpen;
            };
            using var updater = Make();
            updater.InstallAutomatically = background;
            idle = TimeSpan.FromMinutes(5);
            await updater.CheckNow();
            if (background) await updater.Poll(clock.GetUtcNow());
            else await updater.Install();

            var setup = Assert.Single(starts);
            Assert.Equal(UpdateStatus.Installing, updater.State.Status);
            Assert.Equal(background, updater.State.Background);
            Assert.Equal(["finish", "setup", "end"], handover);
            Assert.False(setup.UseShellExecute);
            Assert.Equal(Downloads, setup.WorkingDirectory);
            Assert.Equal(Downloads, Path.GetDirectoryName(setup.FileName));
            Assert.Matches("^setup-[0-9a-f]{32}\\.exe$", Path.GetFileName(setup.FileName));
            Assert.False(setup.Environment.ContainsKey(dummy));
            Assert.False(File.Exists(stale));
            Assert.True(File.Exists(unrelated));
            var expected = new List<string> { background ? "/VERYSILENT" : "/SILENT",
                "/SUPPRESSMSGBOXES", "/NORESTART", "/UPDATE=1", $"/WAITPID={Environment.ProcessId}" };
            if (background) expected.Add("/BACKGROUND=1");
            Assert.Equal(expected, setup.ArgumentList);
            Assert.Empty(setup.Arguments);
            Assert.Contains(changes, s => s is { Status: UpdateStatus.Downloading, Progress: 100 });
        }
        finally { Environment.SetEnvironmentVariable(dummy, null); }
    }

    [Fact]
    public void SetupUsesMachineAndUserEnvironmentWithACaseInsensitivePathJoin()
    {
        var machine = new Hashtable
        {
            ["Path"] = @"C:\Windows\System32;C:\Program Files\Git\cmd;",
            ["SAMPLE_SETTING"] = "machine",
            ["SAMPLE_MACHINE"] = "machine only",
            ["USERNAME"] = "SYSTEM"
        };
        var user = new Hashtable
        {
            ["pATH"] = @"C:\Sample\bin",
            ["sample_setting"] = "user",
            ["SAMPLE_USER"] = "user only",
            ["teMp"] = @"C:\Sample\Temp"
        };
        var processOnly = $"PADINAKIT_TEST_{Guid.NewGuid():N}";
        Environment.SetEnvironmentVariable(processOnly, "process only");
        var userName = Environment.GetEnvironmentVariable("USERNAME");
        Environment.SetEnvironmentVariable("USERNAME", "dana");
        try
        {
            var environment = UpdateSetup.Command(Path.Combine(Downloads, "setup.exe"), false, machine, user).Environment;
            Assert.Equal(@"C:\Windows\System32;C:\Program Files\Git\cmd;C:\Sample\bin", Value("PATH"));
            Assert.Equal("user", Value("SAMPLE_SETTING"));
            Assert.Equal("machine only", Value("SAMPLE_MACHINE"));
            Assert.Equal("user only", Value("SAMPLE_USER"));
            Assert.Equal(@"C:\Sample\Temp", Value("TEMP"));
            Assert.False(environment.ContainsKey(processOnly));
            Assert.Equal("dana", Value("USERNAME"));

            string? Value(string name) =>
                Assert.Single(environment, entry => entry.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;
        }
        finally
        {
            Environment.SetEnvironmentVariable(processOnly, null);
            Environment.SetEnvironmentVariable("USERNAME", userName);
        }
    }

    [Fact]
    public void TheSetupsWorkingFolderIsOutsideTheProgramEvenForPortableData()
    {
        var setup = Path.Combine(AppContext.BaseDirectory, "data", "Updates", "setup.exe");
        var command = UpdateSetup.Command(setup, background: false);
        Assert.NotEqual(Path.GetDirectoryName(setup), command.WorkingDirectory);
        var relative = Path.GetRelativePath(AppContext.BaseDirectory, command.WorkingDirectory);
        Assert.True(relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || Path.IsPathRooted(relative));
    }

    [Fact]
    public async Task AButtonForAnOlderOfferCannotInstallTheNewOne()
    {
        server.Publish();
        using var updater = Make();
        await updater.CheckNow();
        var offered = updater.State.Version;
        server.Publish(server.Cast(server.Item("3")));
        await updater.CheckNow();
        await updater.Install(offered, interrupt: null);
        await updater.SkipVersion(offered);
        Assert.Equal("3", updater.State.Version);
        Assert.Equal(UpdateStatus.Available, updater.State.Status);
        Assert.DoesNotContain(LocalFeed.SetupPath, server.Requests);
        Assert.Empty(starts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASetupThatDoesNotStartLeavesTheAppRunning(bool throws)
    {
        server.Publish();
        launch = _ => throws ? throw new InvalidOperationException() : null;
        using var updater = Make();
        await updater.CheckNow();
        await updater.Install();
        Assert.Equal(UpdateStatus.Failed, updater.State.Status);
        Assert.Contains("setup did not start", updater.State.Message);
        Assert.Equal(["finish", "setup"], handover);

        launch = _ => StillOpen;
        await updater.Install();
        Assert.Equal(UpdateStatus.Installing, updater.State.Status);
        Assert.Equal(["finish", "setup", "finish", "setup", "end"], handover);
        Assert.Single(server.Requests, path => path == LocalFeed.SetupPath);
    }

    [Fact]
    public async Task FinishingWorkHasATenMinuteLimit()
    {
        server.Publish();
        var stuck = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ended = CancellationToken.None;
        finish = token => { ended = token; return stuck.Task; };
        using var updater = Make();
        await updater.CheckNow();
        var work = updater.Install();
        var timer = await clock.TimerFor(TimeSpan.FromMinutes(10))
            .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.False(work.IsCompleted);
        timer();
        await work;
        Assert.Equal(UpdateStatus.Failed, updater.State.Status);
        Assert.Contains("could not finish", updater.State.Message);
        Assert.Equal(["finish"], handover);
        Assert.True(ended.IsCancellationRequested);

        // The next try finishes the work of its own time, not the old attempt's.
        finish = _ => Task.CompletedTask;
        await updater.Install();
        Assert.Equal(["finish", "finish", "setup", "end"], handover);
        stuck.SetResult();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WorkThatStartsWhileFinishingHoldsTheSetupBack(bool agreedToOther)
    {
        server.Publish();
        using var updater = Make();
        await updater.CheckNow();
        if (agreedToOther)
        {
            busy = "a review is running";
            await updater.Install();
        }
        finish = _ => { busy = "a file is being sent"; return Task.CompletedTask; };
        await updater.Install(now: true);
        Assert.Equal(UpdateStatus.WaitingFor, updater.State.Status);
        Assert.Equal("a file is being sent", updater.State.BusyWith);
        Assert.Empty(starts);

        finish = _ => Task.CompletedTask;
        busy = null;
        await updater.Poll(clock.GetUtcNow());
        Assert.Single(starts);
    }

    [Fact]
    public async Task InstallNowFromAnIdleWaitStillWarnsAboutNewWork()
    {
        server.Publish();
        using var updater = Make();
        updater.InstallAutomatically = true;
        await updater.CheckNow();
        await updater.Poll(clock.GetUtcNow());
        Assert.Null(updater.State.BusyWith);
        busy = "a review is running";
        await updater.Install(now: true);
        Assert.Equal(busy, updater.State.BusyWith);
        Assert.Empty(starts);
        await updater.Install(now: true);
        Assert.Single(starts);
    }

    [Fact]
    public async Task InputDuringFinishingPutsOffAnAutomaticInstall()
    {
        server.Publish();
        using var updater = Make();
        updater.InstallAutomatically = true;
        idle = TimeSpan.FromMinutes(6);
        await updater.CheckNow();
        finish = _ => { idle = TimeSpan.Zero; return Task.CompletedTask; };
        await updater.Poll(clock.GetUtcNow());
        Assert.Equal(UpdateStatus.WaitingFor, updater.State.Status);
        Assert.Empty(starts);
    }

    [Theory]
    [InlineData("later")]
    [InlineData("skip")]
    [InlineData("setting off")]
    [InlineData("app ends")]
    public async Task AChangeOfMindDuringTheLastStepsStopsTheSetup(string change)
    {
        server.Publish();
        using var updater = Make();
        updater.InstallAutomatically = true;
        idle = TimeSpan.FromMinutes(6);
        await updater.CheckNow();
        var decision = Task.CompletedTask;
        finish = _ =>
        {
            if (change == "later") decision = updater.RemindLater();
            if (change == "skip") decision = updater.SkipVersion();
            if (change == "setting off") updater.InstallAutomatically = false;
            if (change == "app ends") updater.Dispose();
            return Task.CompletedTask;
        };
        await updater.Poll(clock.GetUtcNow());
        await decision;
        await updater.Poll(clock.GetUtcNow());
        Assert.Empty(starts);
        Assert.DoesNotContain("end", handover);
        if (change == "app ends") return;
        Assert.Equal(change == "skip" ? UpdateStatus.Idle : UpdateStatus.Ready, updater.State.Status);
        if (change == "skip") return;

        // Asking for it again still works.
        finish = _ => Task.CompletedTask;
        await updater.Install();
        Assert.Single(starts);
    }

    [Fact]
    public async Task LaterWinsWhileThePollStillAsksTheApp()
    {
        server.Publish();
        using var updater = Make();
        busy = "a review is running";
        await updater.CheckNow();
        await updater.Install();
        var later = Task.CompletedTask;
        askBusy = () =>
        {
            askBusy = null;
            later = updater.RemindLater();
            return null;
        };
        busy = null;
        await updater.Poll(clock.GetUtcNow());
        await later;
        await updater.Poll(clock.GetUtcNow());
        Assert.Equal(UpdateStatus.Ready, updater.State.Status);
        Assert.Empty(starts);
    }

    [Fact]
    public async Task ASetupThatGivesUpWhileTheAppIsOpenCanBeTriedAgain()
    {
        server.Publish();
        var gaveUp = new TaskCompletionSource();
        launch = _ => gaveUp.Task;
        using var updater = Make();
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        updater.Changed += state => { if (state.Status == UpdateStatus.Failed) failed.TrySetResult(); };
        await updater.CheckNow();
        await updater.Install();
        Assert.Equal(UpdateStatus.Installing, updater.State.Status);
        gaveUp.SetResult();
        await failed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Contains("was not installed", updater.State.Message);

        launch = _ => StillOpen;
        await updater.Install();
        Assert.Equal(UpdateStatus.Installing, updater.State.Status);
        Assert.Equal(2, starts.Count);
    }

    [Fact]
    public async Task TheAppStaysWhenTheSetupEndsBeforeItIsReady()
    {
        server.Publish();
        setupGetsReady = false;
        launch = _ => Task.CompletedTask;
        using var updater = Make();
        await updater.CheckNow();
        await updater.Install();
        Assert.DoesNotContain("end", handover);
        await WaitFor(() => updater.State.Status == UpdateStatus.Failed);
        Assert.Contains("was not installed", updater.State.Message);
    }

    [Fact]
    public async Task WorkThatStartsWhileTheSetupGetsReadyIsFinishedFirst()
    {
        server.Publish();
        launch = _ => { busy = "a file is being sent"; return StillOpen; };
        using var updater = Make();
        await updater.CheckNow();
        var install = updater.Install();
        await clock.TimerFor(TimeSpan.FromMilliseconds(200)).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.DoesNotContain("end", handover);
        busy = null;
        await clock.TickUntil(install, TimeSpan.FromMilliseconds(200));
        Assert.Equal("end", handover[^1]);
    }

    [Fact]
    public async Task AVersionInstallsItselfOnlyOnce()
    {
        server.Publish();
        idle = TimeSpan.FromMinutes(6);
        for (var start = 0; start < 2; start++)
        {
            // The app ended for the setup and is back in the old version, and nobody says why.
            using var updater = Make(saved: KitStore.For(App));
            updater.InstallAutomatically = true;
            await updater.Poll(clock.GetUtcNow() - TimeSpan.FromMinutes(3));
            Assert.Single(starts);
        }
        using var byHand = Make(saved: KitStore.For(App));
        await byHand.CheckNow();
        await byHand.Install();
        Assert.Equal(2, starts.Count);
    }

    private static async Task WaitFor(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
    }

    [Fact]
    public async Task AfterAFailedCheckOnlyTheUserInstallsTheOldOffer()
    {
        server.Publish();
        using var updater = Make();
        await updater.CheckNow();
        updater.InstallAutomatically = true;
        idle = TimeSpan.FromMinutes(6);
        server.Publish(missingSignature: true);
        clock.Forward(TimeSpan.FromDays(1));
        await updater.Poll(clock.GetUtcNow() - TimeSpan.FromHours(1));
        await updater.Poll(clock.GetUtcNow());
        Assert.StartsWith("Could not check", updater.LastCheckResult);
        Assert.Equal(UpdateStatus.Available, updater.State.Status);
        Assert.Empty(starts);

        server.Publish();
        clock.Forward(TimeSpan.FromHours(1));
        await updater.Poll(clock.GetUtcNow() - TimeSpan.FromHours(1));
        Assert.Single(starts);
    }

    [Fact]
    public async Task NewNotesForTheSameSetupKeepTheDownloadAndTheRequest()
    {
        server.Publish();
        using var updater = Make();
        busy = "a review is running";
        await updater.CheckNow();
        await updater.Install();
        var item = server.Item();
        item.Element("description")!.Value = "Other words.";
        server.Publish(server.Cast(item));
        await updater.CheckNow();
        Assert.Equal("Other words.", updater.State.Notes);
        await updater.Poll(clock.GetUtcNow());
        Assert.Equal(UpdateStatus.WaitingFor, updater.State.Status);
        busy = null;
        await updater.Poll(clock.GetUtcNow());
        Assert.Single(starts);
        Assert.Single(server.Requests, path => path == LocalFeed.SetupPath);
    }

    [Fact]
    public async Task AnAppThatCannotAnswerIsAskedAgain()
    {
        server.Publish();
        using var updater = Make();
        await updater.CheckNow();
        busy = "a review is running";
        await updater.Install();
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        askBusy = () => { asked.TrySetResult(); throw new InvalidOperationException("made up"); };
        updater.Start();
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await clock.TimerFor(TimeSpan.FromSeconds(2))
            .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Empty(starts);

        var installed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        launch = _ => { installed.SetResult(); return StillOpen; };
        askBusy = null;
        busy = null;
        await clock.TickUntil(installed.Task, TimeSpan.FromSeconds(2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARestartFindsTheOfferAndOnlyRepeatsAnUnansweredNotice(bool answered)
    {
        server.Publish();
        using (var first = Make(saved: KitStore.For(App)))
        {
            await first.Poll(clock.GetUtcNow() - TimeSpan.FromMinutes(3));
            Assert.Equal("2.0", first.Notice?.Version);
            first.NoticePresented("2.0");
            if (answered) first.DismissNotice("2.0");
        }
        using var again = Make(saved: KitStore.For(App));
        Assert.Equal("2.0", again.OfferedVersion);
        clock.Forward(TimeSpan.FromHours(8));
        await again.Poll(clock.GetUtcNow() - TimeSpan.FromMinutes(3));
        Assert.Equal(UpdateStatus.Available, again.State.Status);
        Assert.Equal(answered ? null : "2.0", again.Notice?.Version);
        Assert.Empty(shows);

        var asked = server.Requests.Count;
        using var updated = Make(App with { Version = "2" }, KitStore.For(App));
        Assert.Null(updated.OfferedVersion);
        await updated.Poll(clock.GetUtcNow() - TimeSpan.FromMinutes(3));
        Assert.Equal(asked, server.Requests.Count);
    }

    [Fact]
    public async Task AClockThatWasSetBackDoesNotStopTheChecks()
    {
        server.Publish(server.Cast(server.Item("1")));
        using var updater = Make();
        var started = clock.GetUtcNow();
        await updater.CheckNow();
        clock.Forward(TimeSpan.FromDays(-90));
        await updater.Poll(started);
        Assert.Equal(4, server.Requests.Count);
        await updater.Poll(started);
        Assert.Equal(4, server.Requests.Count);
    }

    [Fact]
    public async Task BusyManualInstallWaitsUntilFreeAndIgnoresIdleTime()
    {
        server.Publish();
        using var updater = Make();
        busy = "a review is running";
        await updater.CheckNow();
        await updater.Install();
        Assert.Equal(UpdateStatus.WaitingFor, updater.State.Status);
        Assert.Equal(busy, updater.State.BusyWith);
        Assert.Contains(busy, updater.State.Message);
        Assert.Empty(starts);
        busy = null;
        await updater.Poll(clock.GetUtcNow());
        Assert.Single(starts);
    }

    [Fact]
    public async Task InstallNowCanGoAheadWhileBusy()
    {
        server.Publish();
        using var updater = Make();
        busy = "a review is running";
        await updater.CheckNow();
        await updater.Install();
        Assert.Empty(starts);
        await updater.Install(now: true);
        Assert.Single(starts);
        Assert.Equal(["finish", "setup", "end"], handover);
    }

    [Fact]
    public async Task AutomaticInstallWaitsForBothTheAppAndThePC()
    {
        server.Publish();
        using var updater = Make();
        updater.InstallAutomatically = true;
        await updater.CheckNow();
        busy = "a review is running";
        idle = TimeSpan.FromMinutes(5);
        await updater.Poll(clock.GetUtcNow());
        Assert.Equal(UpdateStatus.WaitingFor, updater.State.Status);
        Assert.Empty(starts);

        busy = null;
        idle = TimeSpan.FromMinutes(5) - TimeSpan.FromSeconds(1);
        await updater.Poll(clock.GetUtcNow());
        Assert.Equal(UpdateStatus.WaitingFor, updater.State.Status);
        Assert.Contains("idle for five minutes", updater.State.Message);
        Assert.Empty(starts);

        idle = TimeSpan.FromMinutes(5);
        await updater.Poll(clock.GetUtcNow());
        Assert.Contains("/BACKGROUND=1", Assert.Single(starts).ArgumentList);
    }

    [Theory]
    [InlineData("taken back")]
    [InlineData("not to be reached")]
    [InlineData("still there")]
    public async Task AVersionThatWaitedForHoursIsCheckedOnceMoreBeforeItInstallsItself(string release)
    {
        server.Publish();
        using var updater = Make();
        updater.InstallAutomatically = true;
        await updater.CheckNow();
        await updater.Poll(clock.GetUtcNow());
        Assert.Equal(UpdateStatus.WaitingFor, updater.State.Status);

        if (release == "taken back") server.Withdraw();
        if (release == "not to be reached") server.Publish(missingSignature: true);
        clock.Forward(TimeSpan.FromHours(5));
        idle = TimeSpan.FromMinutes(5);
        await updater.Poll(clock.GetUtcNow());

        Assert.Equal(release == "still there" ? 1 : 0, starts.Count);
        if (release == "taken back") Assert.Empty(Directory.GetFiles(Downloads));
    }

    [Theory]
    [InlineData("2.0.0")]
    [InlineData("3.0")]
    [InlineData(null)]
    public async Task VerificationWithChecksOffCanOnlyInstallTheKnownVersion(string? verified)
    {
        server.Publish();
        using var updater = Make();
        updater.CheckAutomatically = false;
        updater.InstallAutomatically = true;
        await updater.CheckNow();
        await updater.Poll(clock.GetUtcNow());
        Assert.Equal(UpdateStatus.WaitingFor, updater.State.Status);

        if (verified is null) server.Withdraw();
        else server.Publish(server.Cast(server.Item(verified)));
        clock.Forward(TimeSpan.FromHours(5));
        idle = TimeSpan.FromMinutes(5);
        await updater.Poll(clock.GetUtcNow());
        await updater.Poll(clock.GetUtcNow());

        Assert.Equal(verified, updater.OfferedVersion);
        if (verified == "2.0.0")
        {
            Assert.Contains("/BACKGROUND=1", Assert.Single(starts).ArgumentList);
            return;
        }

        Assert.Empty(starts);
        Assert.Empty(Directory.GetFiles(Downloads));
        if (verified is null) return;
        await updater.Install();
        Assert.DoesNotContain("/BACKGROUND=1", Assert.Single(starts).ArgumentList);
    }

    [Fact]
    public async Task TurningOffAutomaticInstallCancelsWaiting()
    {
        server.Publish();
        using var updater = Make();
        updater.InstallAutomatically = true;
        await updater.CheckNow();
        await updater.Poll(clock.GetUtcNow());
        Assert.Equal(UpdateStatus.WaitingFor, updater.State.Status);

        updater.InstallAutomatically = false;
        idle = TimeSpan.FromMinutes(6);
        await updater.Poll(clock.GetUtcNow());
        Assert.Equal(UpdateStatus.Ready, updater.State.Status);
        Assert.Empty(starts);
    }

    [Fact]
    public async Task ChecksWaitThreeMinutesThenUseTheStoredDayAndRetryAfterAnHour()
    {
        server.Publish(missingSignature: true);
        var data = KitStore.For(App);
        var started = clock.GetUtcNow();
        using (var first = Make(saved: data))
        {
            Assert.True(first.CheckAutomatically);
            Assert.False(first.InstallAutomatically);
            clock.Forward(TimeSpan.FromMinutes(3) - TimeSpan.FromSeconds(1));
            await first.Poll(started);
            Assert.Empty(server.Requests);
            clock.Forward(TimeSpan.FromSeconds(1));
            await first.Poll(started);
            Assert.Equal(UpdateStatus.Failed, first.State.Status);
            Assert.Empty(shows);
            Assert.Equal(2, server.Requests.Count);
        }
        // Resume with a new store and a clock jump as after sleep or a restart.
        server.Publish(server.Cast(server.Item("1")));
        using var again = Make(saved: KitStore.For(App));
        clock.Forward(TimeSpan.FromHours(1) - TimeSpan.FromSeconds(1));
        await again.Poll(started);
        Assert.Equal(2, server.Requests.Count);
        clock.Forward(TimeSpan.FromSeconds(1));
        await again.Poll(started);
        Assert.Equal(UpdateStatus.UpToDate, again.State.Status);
        Assert.Equal(4, server.Requests.Count);
        using (var afterRestart = Make(saved: KitStore.For(App)))
            Assert.Equal("You have the newest version.", afterRestart.LastCheckResult);
        clock.Forward(TimeSpan.FromHours(23));
        await again.Poll(started);
        Assert.Equal(4, server.Requests.Count);
        clock.Forward(TimeSpan.FromHours(2));
        await again.Poll(started);
        Assert.Equal(6, server.Requests.Count);
        Assert.Empty(shows);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task AFailedRefreshKeepsTheVerifiedOffer(bool downloaded, bool manual)
    {
        server.Publish();
        using var updater = Make();
        var started = clock.GetUtcNow();
        await updater.CheckNow();
        var offer = updater.State;
        var staged = "";
        if (downloaded)
        {
            busy = "a review is running";
            await updater.Install();
            await updater.RemindLater();
            staged = Assert.Single(Directory.GetFiles(Downloads));
        }

        server.Publish(missingSignature: true);
        clock.Forward(TimeSpan.FromDays(1));
        if (manual) await updater.CheckNow();
        else await updater.Poll(started);

        Assert.Equal(downloaded ? UpdateStatus.Ready : UpdateStatus.Available, updater.State.Status);
        Assert.Equal(offer.Version, updater.State.Version);
        Assert.Equal(offer.Notes, updater.State.Notes);
        Assert.StartsWith("Could not check", updater.LastCheckResult);
        if (manual) Assert.Equal(updater.LastCheckResult, updater.State.Message);
        else Assert.Null(updater.State.Message);
        Assert.Equal(manual ? new[] { true, true } : [true], shows);
        if (downloaded) Assert.True(File.Exists(staged));

        busy = null;
        await updater.Install();
        Assert.Single(starts);
        Assert.Single(server.Requests, path => path == LocalFeed.SetupPath);
    }

    [Fact]
    public async Task AWaitingInstallWakesTheLoopAndPollsEveryTwoSeconds()
    {
        server.Publish();
        using var updater = Make();
        await updater.CheckNow();
        updater.Start();
        await clock.TimerFor(TimeSpan.FromMinutes(1))
            .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        busy = "a review is running";
        await updater.Install();
        await clock.TimerFor(TimeSpan.FromSeconds(2))
            .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(UpdateStatus.WaitingFor, updater.State.Status);
        Assert.Empty(starts);

        var installed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        launch = _ => { installed.SetResult(); return StillOpen; };
        busy = null;
        await clock.TickUntil(installed.Task, TimeSpan.FromSeconds(2));
        Assert.Single(starts);
    }

    [Fact]
    public async Task StartRunsTheDelayedCheckAndOnlyStartsOneLoop()
    {
        server.Publish(server.Cast(server.Item("1")));
        using var updater = Make();
        var checkedOnce = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        updater.Changed += state =>
        {
            if (state.Status == UpdateStatus.UpToDate) checkedOnce.TrySetResult();
        };
        updater.Start();
        updater.Start();
        var tick = await clock.TimerFor(TimeSpan.FromMinutes(1))
            .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Empty(server.Requests);
        clock.Forward(TimeSpan.FromMinutes(3));
        tick();
        await checkedOnce.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(2, server.Requests.Count);
    }

    [Fact]
    public async Task AutomaticFindsQueueOneNoticeWhenFreeAndNeverOpenTheWindow()
    {
        server.Publish();
        using var updater = Make();
        var queued = 0;
        updater.NoticeChanged += () => { if (updater.Notice is not null) queued++; };
        busy = "a review is running";
        var started = clock.GetUtcNow() - TimeSpan.FromMinutes(3);
        await updater.Poll(started);
        Assert.Equal(UpdateStatus.Available, updater.State.Status);
        Assert.Equal(0, queued);
        busy = null;
        await updater.Poll(started);
        await updater.Poll(started);
        Assert.Equal(1, queued);
        Assert.Null(store.Text("updates.shownVersion"));
        Assert.Null(store.Date("updates.lastPopUp"));
        updater.NoticePresented("2.0");
        var presented = store.Date("updates.lastPopUp");
        Assert.Equal(clock.GetUtcNow(), presented);
        clock.Forward(TimeSpan.FromMinutes(1));
        updater.NoticePresented("2.0.0");
        Assert.Equal(presented, store.Date("updates.lastPopUp"));
        Assert.Empty(shows);

        await updater.ShowUpdate();
        Assert.Equal([true], shows);
        Assert.Equal("2.0.0.0", store.Text("updates.shownVersion"));
        Assert.Null(updater.Notice);
    }

    [Fact]
    public async Task WeeklyHonorsTheLastPresentationAndAnExplicitLaterWins()
    {
        server.Publish();
        using var updater = Make();
        updater.PopUp = UpdatePopUp.Weekly;
        var started = clock.GetUtcNow() - TimeSpan.FromMinutes(3);
        await updater.Poll(started);
        updater.NoticePresented("2.0");
        updater.SnoozeNotice("2.0.0", TimeSpan.FromDays(1));
        Assert.Null(updater.Notice);
        Assert.Equal("2.0", updater.OfferedVersion);

        clock.Forward(TimeSpan.FromDays(1) - TimeSpan.FromSeconds(1));
        await updater.Poll(started);
        Assert.Null(updater.Notice);
        clock.Forward(TimeSpan.FromSeconds(1));
        await updater.Poll(started);
        Assert.Equal("2.0", updater.Notice?.Version);
        updater.NoticePresented("2.0");

        server.Publish(server.Cast(server.Item("3.0")));
        clock.Forward(TimeSpan.FromDays(7) - TimeSpan.FromSeconds(1));
        await updater.Poll(started);
        Assert.Equal("3.0", updater.OfferedVersion);
        Assert.Null(updater.Notice);
        clock.Forward(TimeSpan.FromSeconds(1));
        await updater.Poll(started);
        Assert.Equal("3.0", updater.Notice?.Version);
    }

    [Fact]
    public async Task TheNoticeCanBeHiddenAndAClosedVersionStaysClosedAfterANewerOffer()
    {
        server.Publish();
        using (var updater = Make(saved: KitStore.For(App)))
        {
            var started = clock.GetUtcNow() - TimeSpan.FromMinutes(3);
            await updater.Poll(started);
            updater.PopUp = UpdatePopUp.Never;
            Assert.Null(updater.Notice);
            Assert.Equal("2.0", updater.OfferedVersion);
            updater.PopUp = UpdatePopUp.WhenOut;
            await updater.Poll(started);
            updater.CheckAutomatically = false;
            Assert.Null(updater.Notice);
            updater.CheckAutomatically = true;
            await updater.Poll(started);
            Assert.Equal("2.0", updater.Notice?.Version);
            updater.DismissNotice("2.0");

            server.Publish(server.Cast(server.Item("3")));
            clock.Forward(TimeSpan.FromDays(1));
            await updater.Poll(started);
            Assert.Equal("3", updater.Notice?.Version);
            updater.DismissNotice("3");
        }

        server.Publish(server.Cast(server.Item("2.0.0")));
        clock.Forward(TimeSpan.FromDays(1));
        using var again = Make(saved: KitStore.For(App));
        await again.Poll(clock.GetUtcNow() - TimeSpan.FromMinutes(3));
        Assert.Equal("2.0.0", again.OfferedVersion);
        Assert.Null(again.Notice);
        using var installed = Make(App with { Version = "2.0" }, KitStore.For(App));
        Assert.False(KitStore.For(App).Node("updates.reminders")!.AsObject().ContainsKey("2.0.0.0"));
    }

    [Fact]
    public async Task LaterSurvivesANewerOfferAndARestart()
    {
        var start = clock.GetUtcNow() - TimeSpan.FromMinutes(3);
        server.Publish();
        using (var first = Make(saved: KitStore.For(App)))
        {
            await first.Poll(start);
            first.NoticePresented("2.0");
            first.SnoozeNotice("2.0", TimeSpan.FromDays(7));
            clock.Forward(TimeSpan.FromDays(1));
            server.Publish(server.Cast(server.Item("3.0")));
            await first.Poll(start);
            Assert.Equal("3.0", first.Notice?.Version);
        }

        clock.Forward(TimeSpan.FromDays(1));
        server.Publish(server.Cast(server.Item("2")));
        using var again = Make(saved: KitStore.For(App));
        await again.Poll(start);
        Assert.Equal("2", again.OfferedVersion);
        Assert.Null(again.Notice);
        clock.Forward(TimeSpan.FromDays(5));
        await again.Poll(start);
        Assert.Equal("2", again.Notice?.Version);
    }

    [Theory]
    [InlineData(UpdatePopUp.WhenOut, 1)]
    [InlineData(UpdatePopUp.Weekly, 7)]
    public async Task WindowLaterBringsBackAnAnsweredOfferAndPausesInstallation(UpdatePopUp popUp, int days)
    {
        server.Publish();
        using var updater = Make();
        updater.PopUp = popUp;
        updater.InstallAutomatically = true;
        var started = clock.GetUtcNow();
        await updater.CheckNow();
        Assert.True(updater.NoticeInstallsAutomatically);
        await updater.RemindLater();
        Assert.False(updater.NoticeInstallsAutomatically);
        Assert.Null(store.Text("updates.shownVersion"));
        idle = TimeSpan.FromMinutes(6);
        await updater.Poll(started);
        Assert.Empty(starts);

        // Avoid a new scheduled check, which independently lifts the install pause.
        clock.Forward(TimeSpan.FromDays(days) - TimeSpan.FromSeconds(1));
        await updater.Poll(clock.GetUtcNow());
        Assert.Null(updater.Notice);
        clock.Forward(TimeSpan.FromSeconds(1));
        await updater.Poll(clock.GetUtcNow());
        Assert.Equal("2.0", updater.Notice?.Version);
        Assert.False(updater.NoticeInstallsAutomatically);
        Assert.Empty(starts);
    }

    [Fact]
    public async Task SnoozingTheNoticeDoesNotPauseAutomaticInstallation()
    {
        server.Publish();
        using var updater = Make();
        updater.PopUp = UpdatePopUp.WhenOut;
        updater.InstallAutomatically = true;
        var started = clock.GetUtcNow() - TimeSpan.FromMinutes(3);
        await updater.Poll(started);
        Assert.Equal("2.0", updater.Notice?.Version);
        Assert.True(updater.NoticeInstallsAutomatically);
        updater.SnoozeNotice("2.0", TimeSpan.FromDays(1));
        Assert.Null(updater.Notice);
        idle = TimeSpan.FromMinutes(6);
        await updater.Poll(started);
        Assert.Single(starts);
        Assert.Null(updater.Notice);
    }

    [Fact]
    public async Task AQueuedNoticeRechecksEligibilityBeforeItCanAppear()
    {
        server.Publish();
        using var updater = Make();
        await updater.Poll(clock.GetUtcNow() - TimeSpan.FromMinutes(3));
        Assert.Equal("2.0", updater.Notice?.Version);

        busy = "saving a report";
        Assert.False(updater.MayShowNotice("2.0"));
        Assert.Equal("2.0", updater.Notice?.Version);
        Assert.Null(store.Date("updates.lastPopUp"));
        busy = null;
        Assert.True(updater.MayShowNotice("2.0"));

        store.Set("updates.lastPopUp", clock.GetUtcNow());
        updater.PopUp = UpdatePopUp.Weekly;
        Assert.Equal("2.0", updater.Notice?.Version);
        Assert.False(updater.MayShowNotice("2.0"));
        clock.Forward(TimeSpan.FromDays(7));
        Assert.True(updater.MayShowNotice("2.0"));
        updater.NoticePresented("2.0");
        Assert.True(updater.MayShowNotice("2.0"));
        updater.DismissNotice("2.0");
        Assert.False(updater.MayShowNotice("2.0"));
        updater.PopUp = UpdatePopUp.Never;
        Assert.False(updater.MayShowNotice("2.0"));
    }

    [Fact]
    public async Task AQueuedVersionDoesNotUseTheWeeklySlotAndAWithdrawalClosesIt()
    {
        using var updater = Make();
        updater.PopUp = UpdatePopUp.Weekly;
        var started = clock.GetUtcNow() - TimeSpan.FromMinutes(3);
        server.Publish();
        await updater.Poll(started);
        Assert.Equal("2.0", updater.Notice?.Version);
        clock.Forward(TimeSpan.FromDays(1));
        server.Publish(server.Cast(server.Item("3")));
        await updater.Poll(started);
        Assert.Equal("3", updater.Notice?.Version);
        updater.NoticePresented("2.0");
        Assert.Null(store.Date("updates.lastPopUp"));
        updater.NoticePresented("3");
        Assert.Equal(clock.GetUtcNow(), store.Date("updates.lastPopUp"));

        server.Withdraw();
        clock.Forward(TimeSpan.FromDays(1));
        await updater.Poll(started);
        Assert.Null(updater.OfferedVersion);
        Assert.Null(updater.Notice);
    }

    [Fact]
    public async Task AnExplicitInstallWorksWithChecksAndNoticesOff()
    {
        server.Publish();
        using var updater = Make();
        updater.CheckAutomatically = false;
        updater.PopUp = UpdatePopUp.Never;
        await updater.CheckNow();
        await updater.Install();
        Assert.Single(starts);
        Assert.Null(updater.Notice);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheNoticeOnlyPromisesAutomaticInstallationAfterAGoodCheckAndNoEarlierFailure(bool failedInstall)
    {
        server.Publish();
        using var updater = Make();
        updater.PopUp = UpdatePopUp.WhenOut;
        updater.InstallAutomatically = true;
        if (failedInstall) await updater.ApplyOutcome(new("2.0", Failed: true));
        var started = clock.GetUtcNow() - TimeSpan.FromMinutes(3);
        await updater.Poll(started);
        Assert.Equal("2.0", updater.Notice?.Version);
        Assert.Equal(!failedInstall, updater.NoticeInstallsAutomatically);

        server.Publish(missingSignature: true);
        clock.Forward(TimeSpan.FromDays(1));
        await updater.Poll(started);
        Assert.Equal("2.0", updater.Notice?.Version);
        Assert.False(updater.NoticeInstallsAutomatically);
    }

    [Fact]
    public async Task TrayChecksBeforeOpeningASavedOfferAndKeepsItAfterAFailedCheck()
    {
        store.Set("updates.offeredVersion", "2.4.0.0");
        store.Set("updates.shownVersion", "2.4");
        using var updater = Make();
        updater.CheckAutomatically = false;
        updater.PopUp = UpdatePopUp.Never;
        Assert.Equal("2.4", updater.OfferedVersion);
        server.Publish(server.Cast(server.Item("2.5.0")), missingSignature: true);
        UpdateStatus? whenOpened = null;
        updater.ShowRequested += _ => whenOpened = updater.State.Status;
        await updater.ShowUpdate();
        Assert.Equal([true], shows);
        Assert.Equal(UpdateStatus.Failed, whenOpened);
        Assert.Equal("2.4", updater.OfferedVersion);

        server.Publish(server.Cast(server.Item("2.5.0")));
        await updater.ShowUpdate();
        Assert.Equal(UpdateStatus.Available, whenOpened);
        Assert.Equal("2.5.0", updater.OfferedVersion);
        using (var restart = Make()) Assert.Equal("2.5.0", restart.OfferedVersion);
        server.Withdraw();
        await updater.CheckNow();
        Assert.Null(updater.OfferedVersion);
    }

    [Fact]
    public void PopupDefaultFollowsAutomaticInstallUntilChosen()
    {
        using var updater = Make();
        Assert.Equal(UpdatePopUp.WhenOut, updater.PopUp);
        Assert.Null(store.Text("updates.popUp"));
        updater.InstallAutomatically = true;
        Assert.Equal(UpdatePopUp.Never, updater.PopUp);
        Assert.Null(store.Text("updates.popUp"));
        updater.PopUp = UpdatePopUp.Weekly;
        Assert.Equal("weekly", store.Text("updates.popUp"));
        updater.InstallAutomatically = false;
        Assert.Equal(UpdatePopUp.Weekly, updater.PopUp);
        Assert.Equal(UpdatePopUp.Weekly, updater.ForUsageData.PopUp);
    }

    [Fact]
    public async Task NotesFromTheSignedFeedCanChangeWithoutReplacingTheDownload()
    {
        const string markdown = """
            ## [Unreleased]
            Draft

            ## v2.0 - 2027-01-06
            ### Changed
            - **Use** [the guide](https://example.com) with `Ctrl+G`.

            ## [1.8] - 2027-01-01
            - Older & still new here.

            ## [1.0]
            Installed.
            """;
        using var updater = Make();
        Publish(markdown);
        await updater.CheckNow();
        var legacy = updater.State.Notes;
        Assert.Equal(new UpdateNotes[] { new("v2.0", "2027-01-06", "Changed\n• Use the guide with Ctrl+G."),
            new("1.8", "2027-01-01", "• Older & still new here.") }, updater.State.Releases);
        busy = "a review is running";
        await updater.Install();
        var staged = Assert.Single(Directory.GetFiles(Downloads));

        Publish(markdown.Replace("Older", "An older note"));
        await updater.CheckNow();
        Assert.Equal(legacy, updater.State.Notes);
        Assert.Equal("• An older note & still new here.", updater.State.Releases[1].Text);
        Assert.Equal(UpdateStatus.Ready, updater.State.Status);
        Assert.True(File.Exists(staged));
        busy = null;
        await updater.Install();
        Assert.Single(server.Requests, path => path == LocalFeed.SetupPath);

        void Publish(string text)
        {
            var item = server.Item();
            item.Add(new XElement(XName.Get("changelog", "https://padina.dev/kit"), text));
            server.Publish(server.Cast(item));
        }
    }

    [Fact]
    public async Task TurningOffChecksStillAllowsCheckNow()
    {
        server.Publish();
        using var updater = Make();
        updater.CheckAutomatically = false;
        await updater.Poll(clock.GetUtcNow() - TimeSpan.FromDays(2));
        Assert.Empty(server.Requests);
        await updater.CheckNow();
        Assert.Equal(UpdateStatus.Available, updater.State.Status);
        Assert.Equal([true], shows);
    }

    [Fact]
    public async Task WithoutABuiltInFeedOrKeyTheUpdaterIsOff()
    {
        foreach (var app in new[] { App with { UpdateFeed = null }, App with { UpdateKey = null } })
        {
            using var updater = Make(app);
            updater.Start();
            await updater.CheckNow();
            await updater.Poll(clock.GetUtcNow() - TimeSpan.FromDays(2));
            Assert.Equal(UpdateStatus.Off, updater.State.Status);
        }
        Assert.Empty(server.Requests);
        Assert.Empty(shows);
    }

    [Fact]
    public async Task SkipIsStoredAndAffectsTheNumericVersionOnly()
    {
        server.Publish();
        var data = KitStore.For(App);
        using (var updater = Make(saved: data))
        {
            await updater.CheckNow();
            await updater.SkipVersion();
            Assert.Equal(UpdateStatus.Idle, updater.State.Status);
        }
        using var again = Make(saved: KitStore.For(App));
        server.Publish(server.Cast(server.Item("2.0.0.0")));
        await again.CheckNow();
        Assert.Equal("Version 2.0.0.0 is skipped.", again.State.Message);
        server.Publish(server.Cast(server.Item("2.0.0.1")));
        await again.CheckNow();
        Assert.Equal(UpdateStatus.Available, again.State.Status);
    }

    [Theory]
    [InlineData("1.5", "Version 2.0.0 is available.")]
    [InlineData("2.0.0.0", "You have the newest version.")]
    [InlineData("3.0", "You have the newest version.")]
    public async Task TheSavedOfferEndsWithTheVersionThatWasInstalled(string installed, string words)
    {
        server.Publish(server.Cast(server.Item("2.0.0")));
        using (var before = Make(saved: KitStore.For(App)))
        {
            await before.CheckNow();
            Assert.Equal("Version 2.0.0 is available.", before.LastCheckResult);
        }
        var data = KitStore.For(App);
        using (var after = Make(App with { Version = installed }, data)) Assert.Equal(words, after.LastCheckResult);
        data.Remove("updates.newestVersion");  // saved by a kit that did not have it yet
        using (var after = Make(App with { Version = installed }, data)) Assert.Equal(words, after.LastCheckResult);
    }

    [Fact]
    public async Task ASkippedVersionIsSaidUntilItOrANewerOneRuns()
    {
        server.Publish(server.Cast(server.Item("2.0.0")));
        using (var before = Make(saved: KitStore.For(App)))
        {
            await before.CheckNow();
            await before.SkipVersion();
            Assert.Equal("Version 2.0.0 is skipped.", before.LastCheckResult);
            Assert.True(before.ForUsageData.SkippedVersion);
        }
        using (var between = Make(App with { Version = "1.5" }, KitStore.For(App)))
        {
            Assert.Equal("Version 2.0.0 is skipped.", between.LastCheckResult);
            Assert.True(between.ForUsageData.SkippedVersion);
        }
        using var after = Make(App with { Version = "2.0.0" }, KitStore.For(App));
        Assert.Equal("You have the newest version.", after.LastCheckResult);
        Assert.False(after.ForUsageData.SkippedVersion);
    }

    [Fact]
    public async Task AfterAStepBackTheUpdaterChecksWithoutWaitingADay()
    {
        server.Publish(server.Cast(server.Item("2.0.0")));
        using (var newer = Make(App with { Version = "2.0.0" }, KitStore.For(App)))
        {
            await newer.CheckNow();
            Assert.Equal("You have the newest version.", newer.LastCheckResult);
        }
        var before = server.Requests.Count;
        using (var failed = Make(saved: KitStore.For(App)))
        {
            // The words about the failed update stay: the setup went back by itself.
            await failed.ApplyOutcome(new("2.0.0", Failed: true));
            await failed.Poll(clock.GetUtcNow() - TimeSpan.FromMinutes(3));
            Assert.Equal(UpdateStatus.Failed, failed.State.Status);
            Assert.Equal(before, server.Requests.Count);
        }
        using var older = Make(saved: KitStore.For(App));
        Assert.Equal("No check since version 1.0 was installed.", older.LastCheckResult);
        await older.Poll(clock.GetUtcNow() - TimeSpan.FromMinutes(3));
        Assert.Equal(UpdateStatus.Available, older.State.Status);
        Assert.Equal("Version 2.0.0 is available.", older.LastCheckResult);
    }

    [Fact]
    public async Task AFailedCheckIsStillSaidAfterAnUpdate()
    {
        server.Publish(server.Cast(server.Item("2.0.0")));
        using (var before = Make(saved: KitStore.For(App)))
        {
            await before.CheckNow();
            server.Publish(missingSignature: true);
            clock.Forward(TimeSpan.FromMinutes(1));
            await before.CheckNow();
        }
        using var after = Make(App with { Version = "2.0.0" }, KitStore.For(App));
        Assert.StartsWith("Could not check", after.LastCheckResult);
    }

    [Fact]
    public async Task RemindLaterKeepsTheDownloadAndCancelsThePendingInstall()
    {
        server.Publish();
        using var updater = Make();
        busy = "a review is running";
        await updater.CheckNow();
        await updater.Install();
        await updater.RemindLater();
        busy = null;
        await updater.Poll(clock.GetUtcNow());
        Assert.Equal(UpdateStatus.Ready, updater.State.Status);
        Assert.Empty(starts);
        await updater.Install();
        Assert.Single(starts);
        Assert.Single(server.Requests, path => path == LocalFeed.SetupPath);
    }

    [Fact]
    public async Task AFailedVersionIsRememberedButCanBeInstalledManually()
    {
        server.Publish();
        var data = KitStore.For(App);
        using (var first = Make(saved: data))
        {
            var outcome = UpdateOutcome.From(["--background", "--update-failed", "2"]);
            Assert.Equal(new UpdateOutcome("2", true), outcome);
            await first.ApplyOutcome(outcome);
            Assert.Equal(UpdateStatus.Failed, first.State.Status);
            Assert.Equal("The update to 2 did not start. You are back on version 1.0.", first.State.Message);
        }
        using var updater = Make(saved: KitStore.For(App));
        updater.InstallAutomatically = true;
        idle = TimeSpan.FromMinutes(6);
        await updater.Poll(clock.GetUtcNow() - TimeSpan.FromMinutes(3));
        Assert.Equal(UpdateStatus.Available, updater.State.Status);
        Assert.DoesNotContain(LocalFeed.SetupPath, server.Requests);
        await updater.Install();
        Assert.Contains("/SILENT", Assert.Single(starts).ArgumentList);
    }

    [Fact]
    public void SuccessfulAndInvalidOutcomeArguments()
    {
        Assert.Equal(new UpdateOutcome("1.8.5.0", false), UpdateOutcome.From(["--background", "--updated-from", "1.8.5.0"]));
        Assert.Null(UpdateOutcome.From(["--update-failed", "3-beta"]));
        Assert.Null(UpdateOutcome.From(["--updated-from"]));
        Assert.Null(UpdateOutcome.From(["--other", "2"]));
    }

    private Updater Make(KitApp? app = null, KitStore? saved = null)
    {
        var host = new UpdaterHost(() => askBusy is { } ask ? ask() : busy, token => { handover.Add("finish"); return finish(token); },
            () => handover.Add("end"), run => run(), () => idle);
        var updater = new Updater(app ?? App, saved ?? store, host, clock,
            () => new Guid(++nextDownload, 0, 0, new byte[8]), setup =>
        {
            handover.Add("setup");
            starts.Add(setup);
            Assert.False(File.Exists(setup.FileName + ".ready"));
            var ended = launch(setup);
            if (ended is not null && setupGetsReady) File.WriteAllText(setup.FileName + ".ready", "");
            return ended;
        });
        updater.Changed += changes.Add;
        updater.ShowRequested += shows.Add;
        updater.NoticeChanged += () => { };
        return updater;
    }

    private sealed class TestTime : TimeProvider
    {
        private DateTimeOffset now = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);
        private readonly ConcurrentDictionary<TimeSpan, TaskCompletionSource<Action>> timers = new();
        private readonly ConcurrentDictionary<TimeSpan, Action> latest = new();

        /// <summary>A loop that something else woke has a new timer of the same length, so the newest one ends each time.</summary>
        internal async Task TickUntil(Task done, TimeSpan duration)
        {
            for (var i = 0; i < 500 && !done.IsCompleted; i++)
            {
                try { latest[duration](); } catch (ObjectDisposedException) { }
                await Task.WhenAny(done, Task.Delay(10));
            }
            Assert.True(done.IsCompleted);
        }

        internal Task<Action> TimerFor(TimeSpan duration) => Signal(duration).Task;

        private TaskCompletionSource<Action> Signal(TimeSpan duration) =>
            timers.GetOrAdd(duration, _ => new(TaskCreationOptions.RunContinuationsAsynchronously));
        public override DateTimeOffset GetUtcNow() => now;
        internal void Forward(TimeSpan time) => now += time;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            latest[dueTime] = () => callback(state);
            Signal(dueTime).TrySetResult(() => callback(state));
            return new TestTimer();
        }

        private sealed class TestTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}

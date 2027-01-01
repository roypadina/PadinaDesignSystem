using System.Diagnostics;
using System.Net.Http;
using System.Threading.Channels;
using System.Xml;

namespace PadinaKit;

/// <summary>Checks the app's signed feed and hands a verified update to the setup when the app can stop.</summary>
public sealed partial class Updater : IDisposable
{
    private const string LastGood = "updates.lastGoodCheck";
    private const string LastFailure = "updates.lastFailedCheck";
    private const string LastResult = "updates.lastCheckResult";
    private const string Newest = "updates.newestVersion";
    private const string Skipped = "updates.skippedVersion";
    private const string Offered = "updates.offeredVersion";
    private const string OfferedSpelling = "updates.offeredVersionText";
    private const string Shown = "updates.shownVersion";
    private const string CheckSetting = "updates.autoCheck";
    private const string InstallSetting = "updates.autoInstall";
    private const string UpToDate = "You have the newest version.";
    private const string CouldNotCheck = "Could not check for updates. Please try again later.";
    private const string NothingPublished = "There is no published version right now.";
    private static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan IdleForInstall = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan FinishLimit = TimeSpan.FromMinutes(10);

    private readonly KitStore store;
    private readonly UpdaterHost host;
    private readonly TimeProvider clock;
    private readonly Func<ProcessStartInfo, Task?> startSetup;
    private readonly Func<Guid> newDownloadId;
    private readonly UpdateFeed feed;
    private readonly string folder;
    private readonly bool enabled;
    private readonly SemaphoreSlim gate = new(1);
    private readonly Channel<bool> wake = Channel.CreateBounded<bool>(1);
    private readonly CancellationTokenSource lifetime = new();
    private readonly CancellationToken stop;
    private readonly Lock launching = new();
    private volatile UpdateState state;
    private UpdateRelease? release;
    private string? downloaded;
    private InstallRequest request;
    private volatile bool automaticPaused;
    private bool cleaned;
    private volatile bool handedOver;
    private int withdrawals;
    private int started;
    private int disposed;

    private enum InstallRequest { None, Automatic, Manual }

    /// <summary>Uses the feed and public key built into the app.</summary>
    public Updater(KitApp app, KitStore store, UpdaterHost host)
        : this(app, store, host, TimeProvider.System, Guid.NewGuid, UpdateSetup.Start) { }

    internal Updater(KitApp app, KitStore store, UpdaterHost host, TimeProvider clock, Func<Guid> newDownloadId,
        Func<ProcessStartInfo, Task?> startSetup)
    {
        App = app;
        this.store = store;
        this.host = host;
        this.clock = clock;
        this.startSetup = startSetup;
        this.newDownloadId = newDownloadId;
        folder = Path.GetFullPath(Path.Combine(app.DataFolder, "Updates"));
        feed = new(app, clock);
        stop = lifetime.Token;
        enabled = app.UpdateFeed is not null && !string.IsNullOrWhiteSpace(app.UpdateKey);
        state = new(enabled ? UpdateStatus.Idle : UpdateStatus.Off);
        reminders = LoadReminders();
    }

    /// <summary>The app that owns the update.</summary>
    public KitApp App { get; }

    /// <summary>The latest state, even when there is no window.</summary>
    public UpdateState State => state;

    /// <summary>The latest check result, for Settings. It is saved, so another version can have made that check.</summary>
    public string LastCheckResult => !enabled ? "Updates are off in this build." :
        store.Text(LastResult) is not { } saved ? "No check yet." :
        saved is CouldNotCheck or NothingPublished ? saved :
        SteppedBack ? $"No check since version {App.Version} was installed." :
        NewestKnown <= Running ? UpToDate : saved;

    private Version? Running => UpdateFeed.Number(App.Version);

    /// <summary>The newest version at the last good check: the one in the feed, or the app itself. An older kit saved only an offer.</summary>
    private Version? NewestKnown => UpdateFeed.Number(store.Text(Newest) ?? store.Text(Offered));

    /// <summary>A newer version of the app made the last good check and found nothing newer than itself.</summary>
    private bool SteppedBack => store.Text(LastResult) == UpToDate && NewestKnown > Running;

    /// <summary>Whether to check for updates daily.</summary>
    public bool CheckAutomatically
    {
        get => store.Flag(CheckSetting) ?? true;
        set
        {
            store.Set(CheckSetting, value);
            SettingsChanged();
        }
    }

    /// <summary>Whether to download and install updates when the PC is idle.</summary>
    public bool InstallAutomatically
    {
        get => store.Flag(InstallSetting) ?? false;
        set
        {
            lock (launching) store.Set(InstallSetting, value);
            SettingsChanged();
        }
    }

    /// <summary>The user's choices, for <see cref="UsageData"/>.</summary>
    public UsageUpdateSettings ForUsageData => new(CheckAutomatically, InstallAutomatically,
        UpdateFeed.Number(store.Text(Skipped)) > Running, PopUp);

    /// <summary>Reports changes on the app thread.</summary>
    public event Action<UpdateState>? Changed;

    internal bool Enabled => enabled;

    internal event Action<bool>? ShowRequested;

    /// <summary>Starts delayed checks and watches for a good moment to install.</summary>
    public void Start()
    {
        if (enabled && !stop.IsCancellationRequested && Interlocked.Exchange(ref started, 1) == 0)
        {
            var startedAt = clock.GetUtcNow();
            _ = Task.Run(() => Loop(startedAt));
        }
    }

    /// <summary>Checks now and shows the result, including when the app is up to date.</summary>
    public Task CheckNow() => ManualCheck();

    private Task ManualCheck(bool showWhenChecking = true, string? expectedVersion = null, string? openingVersion = null)
    {
        if (!enabled || stop.IsCancellationRequested) return Task.CompletedTask;
        AnswerOffer(expectedVersion ?? OfferedVersion);
        host.OnAppThread(() => NoticeChanged?.Invoke());
        return Run(async () =>
        {
            await Check(manual: true, showWhenChecking, expectedVersion: expectedVersion);
            if (!showWhenChecking) Show(activate: true, expectedVersion, openingVersion);
        });
    }

    /// <summary>Downloads and installs the offered version. With <paramref name="now"/> also during the work that <see cref="State"/> names.</summary>
    public Task Install(bool now = false) => Install(State.Version, now ? State.BusyWith : null);

    /// <param name="interrupt">The work the user agreed to interrupt. Other work makes the update wait and warn again.</param>
    internal Task Install(string? version, string? interrupt) => RunForVersion(version, async () =>
    {
        request = InstallRequest.Manual;
        await Advance(interrupt);
        if (State.Status == UpdateStatus.WaitingFor) wake.Writer.TryWrite(true);
    });

    /// <summary>Skips the offered version and clears its download.</summary>
    public Task SkipVersion() => SkipVersion(State.Version);

    internal Task SkipVersion(string? version) => Withdraw(version, () =>
    {
        store.Set(Skipped, release!.Number.ToString());
        store.Remove(Offered, OfferedSpelling);
        store.Set(LastResult, SkippedWords(release.Version));
        ClearRelease();
        Set(UpdateStatus.Idle);
    });

    /// <summary>Leaves the update in the tray menu and pauses installation until another check or an explicit install.</summary>
    public Task RemindLater() => RemindLater(State.Version);

    internal Task RemindLater(string? version) => Withdraw(version, () =>
    {
        request = InstallRequest.None;
        automaticPaused = true;
        SnoozeOffer(release!.Version, PopUp == UpdatePopUp.Weekly ? PopUpWeek : TimeSpan.FromDays(1));
        host.OnAppThread(() => NoticeChanged?.Invoke());
        Set(downloaded is null ? UpdateStatus.Available : UpdateStatus.Ready);
    });

    /// <summary>Reports a rollback and prevents that version from installing automatically again.</summary>
    public Task ApplyOutcome(UpdateOutcome? outcome) => Run(() =>
    {
        if (outcome is not { Failed: true } || UpdateFeed.Number(outcome.Version) is not { } number)
            return Task.CompletedTask;
        store.Set(FailedKey(number), true);
        ClearRelease();
        Set(UpdateStatus.Failed, $"The update to {outcome.Version} did not start. You are back on version {App.Version}.");
        Show(activate: false);
        return Task.CompletedTask;
    }, allowOff: true);

    /// <summary>Stops the updater and cancels its outstanding network work.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        lock (launching) lifetime.Cancel();
        feed.Dispose();
        lifetime.Dispose();
        host.OnAppThread(() => NoticeChanged?.Invoke());
    }

    internal Task ShowUpdate() => ShowUpdate(expectedVersion: null);

    internal Task ShowUpdate(string? expectedVersion)
    {
        var version = State.Version;
        var offer = expectedVersion is not null || NoticeObserved is not null ? OfferedVersion : null;
        if (expectedVersion is not null && (offer != expectedVersion || version is not null && version != expectedVersion))
            return Task.CompletedTask;
        if (version is null) return ManualCheck(showWhenChecking: false, expectedVersion, offer);
        AnswerOffer(version);
        host.OnAppThread(() => NoticeChanged?.Invoke());
        Show(activate: true, expectedVersion, offer);
        return Task.CompletedTask;
    }

    internal Task Poll(DateTimeOffset startedAt) => Run(async () =>
    {
        // Only the version is saved. Get the offer itself from the feed again, without waiting a day.
        var outstanding = release is null && State.Status != UpdateStatus.Failed && (SteppedBack || OfferedVersion is not null);
        var due = LastCheckFailed ? Since(store.Date(LastFailure)) >= TimeSpan.FromHours(1) :
            outstanding || Since(store.Date(LastGood)) >= TimeSpan.FromDays(1);
        if (CheckAutomatically && Since(startedAt) >= FirstDelay && due)
            await Check(manual: false);

        if (release is null || handedOver) return;
        // A failed check can mean the version was withdrawn: only the user installs it then.
        var auto = InstallsAutomatically(release.Number);
        if (request == InstallRequest.Automatic && !auto)
        {
            request = InstallRequest.None;
            Set(downloaded is null ? UpdateStatus.Available : UpdateStatus.Ready);
        }
        if (auto && request == InstallRequest.None) request = InstallRequest.Automatic;
        await AskAbout(release);
        if (request != InstallRequest.None)
            await Advance(interrupt: null);
    });

    private bool LastCheckFailed => store.Date(LastFailure) is { } failed && !(store.Date(LastGood) > failed);

    /// <summary>A time in the future, after the clock was set back, counts as long ago.</summary>
    private TimeSpan Since(DateTimeOffset? time) =>
        time is { } then && clock.GetUtcNow() is var now && now >= then ? now - then : TimeSpan.MaxValue;

    private async Task Loop(DateTimeOffset startedAt)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                try { await Poll(startedAt); }
                catch (Exception e) when (!stop.IsCancellationRequested)
                {
                    // The app could not say whether it is busy. Ask again next time instead of never.
                    Trace.TraceWarning($"Updates: {e}");
                }
                await WaitToPoll();
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }

    private async Task WaitToPoll()
    {
        var delay = State.Status == UpdateStatus.WaitingFor ? TimeSpan.FromSeconds(2) : TimeSpan.FromMinutes(1);
        using var deadline = new CancellationTokenSource(delay, clock);
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(stop, deadline.Token);
        try { await wake.Reader.ReadAsync(wait.Token); }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !stop.IsCancellationRequested) { }
    }

    private Task RunForVersion(string? version, Func<Task> action) =>
        Run(() => release is not null && release.Version == version ? action() : Task.CompletedTask);

    /// <summary>Holds back the setup from this moment, also while another step is running, and then does <paramref name="action"/>.</summary>
    private async Task Withdraw(string? version, Action action)
    {
        var holds = true;
        lock (launching) withdrawals++;
        try { await RunForVersion(version, () => { action(); LetGo(); return Task.CompletedTask; }); }
        finally { LetGo(); }

        void LetGo()
        {
            lock (launching)
            {
                if (holds) withdrawals--;
                holds = false;
            }
        }
    }

    private Task Run(Func<Task> action, bool allowOff = false) => Task.Run(async () =>
    {
        if (stop.IsCancellationRequested || (!allowOff && !enabled)) return;
        await gate.WaitAsync();
        try
        {
            if (stop.IsCancellationRequested || handedOver) return;
            if (!cleaned)
            {
                cleaned = true;
                CleanOldDownloads();
            }
            await action();
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (stop.IsCancellationRequested) { }
        finally { gate.Release(); }
    });

    private async Task Check(bool manual, bool showWhenChecking = true, Version? verifying = null, string? expectedVersion = null)
    {
        Set(UpdateStatus.Checking, "Checking for updates…");
        if (manual && showWhenChecking) Show(activate: true);
        UpdateRelease? found;
        bool published;
        try
        {
            (found, published) = await feed.Check(stop);
        }
        catch (Exception e) when (e is HttpRequestException or InvalidDataException or XmlException or OperationCanceledException ||
            KitFiles.IsFileError(e))
        {
            stop.ThrowIfCancellationRequested();
            store.Set(LastFailure, clock.GetUtcNow());
            store.Set(LastResult, CouldNotCheck);
            if (release is null) Set(UpdateStatus.Failed, CouldNotCheck);
            else Set(downloaded is null ? UpdateStatus.Available : UpdateStatus.Ready, manual ? CouldNotCheck : null);
            if (manual) wake.Writer.TryWrite(true);
            return;
        }

        store.Set(LastGood, clock.GetUtcNow());
        store.Remove(LastFailure);
        store.Set(Newest, found?.Number.ToString() ?? App.Version);
        // With checks off, a verification can offer a replacement but only the known version can install itself.
        automaticPaused = verifying is not null && found is not null && verifying != found.Number && !CheckAutomatically;
        var skipped = found is not null && UpdateFeed.Number(store.Text(Skipped)) == found.Number;
        if (skipped || found is null)
        {
            ClearRelease();
            store.Remove(Offered, OfferedSpelling);
            var result = skipped ? SkippedWords(found!.Version) : published ? UpToDate : NothingPublished;
            store.Set(LastResult, result);
            Set(UpdateStatus.UpToDate, result);
            return;
        }

        if (release is not null)
        {
            if (release with { Notes = found.Notes, Releases = found.Releases } != found) ClearRelease();
            else if (release.Releases.SequenceEqual(found.Releases)) found = found with { Releases = release.Releases };
        }
        release = found;
        store.Set(Offered, found.Number.ToString());
        store.Set(OfferedSpelling, found.Version);
        store.Set(LastResult, $"Version {found.Version} is available.");
        if (manual && (expectedVersion is null || found.Version == expectedVersion)) AnswerOffer(found.Version);
        Set(downloaded is null ? UpdateStatus.Available : UpdateStatus.Ready);
        if (manual) wake.Writer.TryWrite(true);
    }

    private async Task Advance(string? interrupt)
    {
        var current = release!;
        if (downloaded is null)
        {
            var path = Path.Combine(folder, $"setup-{newDownloadId():N}.exe");
            Set(UpdateStatus.Downloading);
            try
            {
                Directory.CreateDirectory(folder);
                await feed.Download(current, path, percent => Set(UpdateStatus.Downloading, progress: percent), stop);
                using var held = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                feed.VerifySetup(current, held);
                downloaded = path;
            }
            catch (Exception e) when (e is HttpRequestException or InvalidDataException or OperationCanceledException || KitFiles.IsFileError(e))
            {
                Delete(path);
                stop.ThrowIfCancellationRequested();
                InstallFailed("The update could not be downloaded or verified. Please try again.");
                return;
            }
            Set(UpdateStatus.Ready);
        }

        var background = request == InstallRequest.Automatic;
        if (Withdrawn(background) || await MustWait(background, interrupt)) return;
        // It can have waited for hours, and the version can be taken back meanwhile.
        if (background && Since(store.Date(LastGood)) > TimeSpan.FromMinutes(10))
        {
            await Check(manual: false, verifying: current.Number);
            if (LastCheckFailed || downloaded is null) return;
            current = release!;
        }

        Set(UpdateStatus.Installing, background: background);
        using (var limit = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            try
            {
                await OnAppThread(() => host.FinishWork(limit.Token)).Unwrap().WaitAsync(FinishLimit, clock, stop);
            }
            catch (Exception)
            {
                limit.Cancel();
                stop.ThrowIfCancellationRequested();
                InstallFailed("The app could not finish its work. Please try the update again.");
                return;
            }
        }

        var pathToStart = downloaded!;
        var verified = false;
        Task? ended;
        try
        {
            var setup = UpdateSetup.Command(pathToStart, background);
            using var held = File.Open(pathToStart, FileMode.Open, FileAccess.Read, FileShare.Read);
            feed.VerifySetup(current, held);
            verified = true;
            File.Delete(pathToStart + UpdateSetup.Ready);  // from an earlier try
            // Finishing and checking take time, in which work or the user can come back.
            if (await MustWait(background, interrupt)) return;
            lock (launching)
            {
                if (Withdrawn(background)) return;
                ended = startSetup(setup) ?? throw new InvalidOperationException();
            }
        }
        catch (Exception)
        {
            stop.ThrowIfCancellationRequested();
            if (!verified)
            {
                Delete(pathToStart);
                downloaded = null;
            }
            InstallFailed(verified ? "The update setup did not start. Please try again." :
                "The downloaded update could not be verified. Please try again.");
            return;
        }

        handedOver = true;
        if (await SetupIsReady(pathToStart + UpdateSetup.Ready, ended, interrupt))
        {
            // One automatic try for each version. If the setup fails without a word, the app would otherwise end again and again.
            if (background) store.Set(FailedKey(current.Number), true);
            host.OnAppThread(host.End);
        }
        _ = AfterSetup(ended);
    }

    /// <summary>False when the setup ended first: another setup is open, an antivirus stopped it. The app then simply stays.</summary>
    private async Task<bool> SetupIsReady(string sign, Task ended, string? interrupt)
    {
        while (!ended.IsCompleted)
        {
            // Work may have started meanwhile. The setup waits ten minutes for the app.
            if (File.Exists(sign) && await MayEnd(interrupt)) return true;
            await Task.WhenAny(ended, Task.Delay(TimeSpan.FromMilliseconds(200), clock, stop));
            stop.ThrowIfCancellationRequested();
        }
        return false;
    }

    private async Task<bool> MayEnd(string? interrupt)
    {
        try { return await OnAppThread(host.BusyWith) is var busy && (busy is null || busy == interrupt); }
        catch (Exception) when (!stop.IsCancellationRequested) { return false; }
    }

    /// <summary>The user chose Later or Skip, turned automatic installation off, or the app ends.</summary>
    private bool Withdrawn(bool background)
    {
        lock (launching)
            if (withdrawals == 0 && !stop.IsCancellationRequested && (!background || InstallAutomatically)) return false;
        stop.ThrowIfCancellationRequested();
        if (background) request = InstallRequest.None;
        Set(UpdateStatus.Ready);
        return true;
    }

    private async Task<bool> MustWait(bool background, string? interrupt)
    {
        var busy = await OnAppThread(host.BusyWith);
        if (busy is null ? !background || await OnAppThread(host.SinceLastInput) >= IdleForInstall : busy == interrupt) return false;
        Set(UpdateStatus.WaitingFor, busy is null ? "Waiting until this PC has been idle for five minutes." :
            $"Waiting to install while {busy}.", busy: busy);
        return true;
    }

    /// <summary>The setup waits for the app to end. When it is gone and the app is still here, it gave up.</summary>
    private async Task AfterSetup(Task ended)
    {
        try { await ended.WaitAsync(stop); }
        catch (Exception) when (stop.IsCancellationRequested) { return; }
        handedOver = false;
        await Run(() =>
        {
            InstallFailed("The update was not installed. Please try again.");
            return Task.CompletedTask;
        });
    }

    private void InstallFailed(string words)
    {
        request = InstallRequest.None;
        automaticPaused = true;
        Set(UpdateStatus.Failed, words);
    }

    private void Set(UpdateStatus status, string? message = null, int progress = 0, string? busy = null, bool background = false)
    {
        var next = new UpdateState(status, release?.Version, release?.Notes ?? "", message, progress, busy, background)
        {
            Releases = release?.Releases ?? []
        };
        if (state == next) return;
        state = next;
        RefreshNotice();
        host.OnAppThread(() => Changed?.Invoke(next));
    }

    private void Show(bool activate, string? expectedVersion = null, string? openingVersion = null) => host.OnAppThread(() =>
    {
        if (expectedVersion is not null && OfferedVersion != expectedVersion) return;
        var previous = openingNotice;
        openingNotice = openingVersion;
        try { ShowRequested?.Invoke(activate); }
        finally { openingNotice = previous; }
    });

    private Task<T> OnAppThread<T>(Func<T> action)
    {
        var reply = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.OnAppThread(() =>
        {
            if (stop.IsCancellationRequested) { reply.TrySetCanceled(stop); return; }
            try { reply.SetResult(action()); }
            catch (Exception e) { reply.SetException(e); }
        });
        return reply.Task.WaitAsync(stop);
    }

    private static string SkippedWords(string version) => $"Version {version} is skipped.";

    private static string FailedKey(Version version) => $"updates.failed.{version}";

    private void ClearRelease()
    {
        if (downloaded is { } path) Delete(path);
        (release, downloaded, request) = (null, null, InstallRequest.None);
    }

    private void CleanOldDownloads()
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            foreach (var path in Directory.EnumerateFiles(folder, "setup-*.exe"))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                if (Guid.TryParseExact(name.AsSpan("setup-".Length), "N", out _)) Delete(path);
            }
        }
        catch (Exception e) when (KitFiles.IsFileError(e)) { }
    }

    private static void Delete(string path)
    {
        try
        {
            File.Delete(path);
            File.Delete(path + UpdateSetup.Ready);
        }
        catch (Exception e) when (KitFiles.IsFileError(e)) { }
    }
}

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http;
using System.Threading.Channels;
using System.Xml;

namespace PadinaKit;

/// <summary>Checks the app's signed feed and hands a verified update to the setup when the app can stop.</summary>
public sealed class Updater : IDisposable
{
    private const string LastGood = "updates.lastGoodCheck";
    private const string LastFailure = "updates.lastFailedCheck";
    private const string LastResult = "updates.lastCheckResult";
    private const string Skipped = "updates.skippedVersion";
    private const string CheckSetting = "updates.autoCheck";
    private const string InstallSetting = "updates.autoInstall";
    private const string CouldNotCheck = "Could not check for updates. Please try again later.";
    private static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan IdleForInstall = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan FinishLimit = TimeSpan.FromMinutes(10);

    private readonly KitStore store;
    private readonly UpdaterHost host;
    private readonly TimeProvider clock;
    private readonly Func<ProcessStartInfo, bool> startSetup;
    private readonly Func<Guid> newDownloadId;
    private readonly UpdateFeed feed;
    private readonly string folder;
    private readonly bool enabled;
    private readonly SemaphoreSlim gate = new(1);
    private readonly Channel<bool> wake = Channel.CreateBounded<bool>(1);
    private readonly CancellationTokenSource lifetime = new();
    private readonly CancellationToken stop;
    private readonly ConcurrentDictionary<Version, byte> offered = new();
    private volatile UpdateState state;
    private UpdateRelease? release;
    private string? downloaded;
    private Task? finishing;
    private InstallRequest request;
    private bool automaticPaused;
    private bool cleaned;
    private bool handedOver;
    private int started;
    private int disposed;

    private enum InstallRequest { None, Automatic, Manual }

    /// <summary>Uses the feed and public key built into the app.</summary>
    public Updater(KitApp app, KitStore store, UpdaterHost host)
        : this(app, store, host, TimeProvider.System, Guid.NewGuid, UpdateSetup.Start) { }

    internal Updater(KitApp app, KitStore store, UpdaterHost host, TimeProvider clock, Func<Guid> newDownloadId,
        Func<ProcessStartInfo, bool> startSetup)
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
    }

    /// <summary>The app that owns the update.</summary>
    public KitApp App { get; }

    /// <summary>The latest state, even when there is no window.</summary>
    public UpdateState State => state;

    /// <summary>The latest check result, for Settings.</summary>
    public string LastCheckResult => !enabled ? "Updates are off in this build." :
        store.Text(LastResult) ?? "No check yet.";

    /// <summary>Whether to check for updates daily.</summary>
    public bool CheckAutomatically
    {
        get => store.Flag(CheckSetting) ?? true;
        set
        {
            store.Set(CheckSetting, value);
            wake.Writer.TryWrite(true);
        }
    }

    /// <summary>Whether to download and install updates when the PC is idle.</summary>
    public bool InstallAutomatically
    {
        get => store.Flag(InstallSetting) ?? false;
        set
        {
            store.Set(InstallSetting, value);
            wake.Writer.TryWrite(true);
        }
    }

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
    public Task CheckNow() => Run(() => Check(manual: true));

    /// <summary>Downloads and installs the offered version. An explicit confirmation can install while the app is busy.</summary>
    public Task Install(bool now = false) => Install(State.Version, now);

    internal Task Install(string? version, bool now) => RunForVersion(version, async () =>
    {
        request = InstallRequest.Manual;
        await Advance(now);
        if (State.Status == UpdateStatus.WaitingFor) wake.Writer.TryWrite(true);
    });

    /// <summary>Skips the offered version and clears its download.</summary>
    public Task SkipVersion() => SkipVersion(State.Version);

    internal Task SkipVersion(string? version) => RunForVersion(version, () =>
    {
        store.Set(Skipped, release!.Number.ToString());
        ClearRelease();
        Set(UpdateStatus.Idle);
        return Task.CompletedTask;
    });

    /// <summary>Leaves the update in the tray menu and pauses installation until another check or an explicit install.</summary>
    public Task RemindLater() => RemindLater(State.Version);

    internal Task RemindLater(string? version) => RunForVersion(version, () =>
    {
        offered.TryAdd(release!.Number, 0);
        request = InstallRequest.None;
        automaticPaused = true;
        Set(downloaded is null ? UpdateStatus.Available : UpdateStatus.Ready);
        return Task.CompletedTask;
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
        lifetime.Cancel();
        feed.Dispose();
        lifetime.Dispose();
    }

    internal void ShowUpdate()
    {
        if (UpdateFeed.Number(State.Version) is { } number) offered.TryAdd(number, 0);
        Show(activate: true);
    }

    internal Task Poll(DateTimeOffset startedAt) => Run(async () =>
    {
        var now = clock.GetUtcNow();
        var good = store.Date(LastGood);
        var failed = store.Date(LastFailure);
        var due = failed is { } lastFailure && (good is null || lastFailure >= good) ? now - lastFailure >= TimeSpan.FromHours(1) :
            good is null || now - good.Value >= TimeSpan.FromDays(1);
        if (CheckAutomatically && now - startedAt >= FirstDelay && due)
            await Check(manual: false);

        if (release is null || handedOver) return;
        var auto = InstallAutomatically && !automaticPaused && store.Flag(FailedKey(release.Number)) != true;
        if (request == InstallRequest.Automatic && !auto)
        {
            request = InstallRequest.None;
            Set(downloaded is null ? UpdateStatus.Available : UpdateStatus.Ready);
        }
        if (auto && request == InstallRequest.None) request = InstallRequest.Automatic;
        if (State.Status is UpdateStatus.Available or UpdateStatus.Ready or UpdateStatus.WaitingFor &&
            !offered.ContainsKey(release.Number) &&
            await OnAppThread(host.BusyWith) is null && offered.TryAdd(release.Number, 0))
            Show(activate: false);
        if (request != InstallRequest.None)
            await Advance(now: false);
    });

    private async Task Loop(DateTimeOffset startedAt)
    {
        try
        {
            while (!stop.IsCancellationRequested && !handedOver)
            {
                await Poll(startedAt);
                if (!handedOver) await WaitToPoll();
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

    private async Task Check(bool manual)
    {
        Set(UpdateStatus.Checking, "Checking for updates…");
        if (manual) Show(activate: true);
        UpdateRelease? found;
        try
        {
            found = await feed.Check(stop);
        }
        catch (Exception e) when (e is HttpRequestException or InvalidDataException or XmlException or OperationCanceledException ||
            KitFiles.IsFileError(e))
        {
            stop.ThrowIfCancellationRequested();
            store.Set(LastFailure, clock.GetUtcNow());
            store.Set(LastResult, CouldNotCheck);
            if (release is null) Set(UpdateStatus.Failed, CouldNotCheck);
            else Set(downloaded is null ? UpdateStatus.Available : UpdateStatus.Ready, manual ? CouldNotCheck : null);
            return;
        }

        store.Set(LastGood, clock.GetUtcNow());
        store.Remove(LastFailure);
        automaticPaused = false;
        var skipped = found is not null && UpdateFeed.Number(store.Text(Skipped)) == found.Number;
        if (skipped || found is null)
        {
            ClearRelease();
            var result = skipped ? $"Version {found!.Version} is skipped." : "You have the newest version.";
            store.Set(LastResult, result);
            Set(UpdateStatus.UpToDate, result);
            return;
        }

        if (release != found) ClearRelease();
        release = found;
        store.Set(LastResult, $"Version {found.Version} is available.");
        if (manual) offered.TryAdd(found.Number, 0);
        Set(downloaded is null ? UpdateStatus.Available : UpdateStatus.Ready);
        if (manual && InstallAutomatically) wake.Writer.TryWrite(true);
    }

    private async Task Advance(bool now)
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
        if (background && !InstallAutomatically)
        {
            request = InstallRequest.None;
            Set(UpdateStatus.Ready);
            return;
        }
        if (!now)
        {
            var busy = await OnAppThread(host.BusyWith);
            if (busy is not null || (background && await OnAppThread(host.SinceLastInput) < IdleForInstall))
            {
                Set(UpdateStatus.WaitingFor, busy is null ? "Waiting until this PC has been idle for five minutes." :
                    $"Waiting to install while {busy}.", busy: busy);
                return;
            }
        }

        Set(UpdateStatus.Installing, background: background);
        try
        {
            if (finishing is null || finishing.IsCompleted) finishing = OnAppThread(host.FinishWork).Unwrap();
            await finishing.WaitAsync(FinishLimit, clock, stop);
        }
        catch (Exception)
        {
            stop.ThrowIfCancellationRequested();
            InstallFailed("The app could not finish its work. Please try the update again.");
            return;
        }

        stop.ThrowIfCancellationRequested();
        if (background && !InstallAutomatically)
        {
            request = InstallRequest.None;
            Set(UpdateStatus.Ready);
            return;
        }
        var pathToStart = downloaded!;
        var verified = false;
        try
        {
            var setup = UpdateSetup.Command(pathToStart, background);
            using var held = File.Open(pathToStart, FileMode.Open, FileAccess.Read, FileShare.Read);
            feed.VerifySetup(current, held);
            verified = true;
            if (!startSetup(setup)) throw new InvalidOperationException();
        }
        catch (Exception)
        {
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
        host.OnAppThread(host.End);
    }

    private void InstallFailed(string words)
    {
        request = InstallRequest.None;
        automaticPaused = true;
        Set(UpdateStatus.Failed, words);
    }

    private void Set(UpdateStatus status, string? message = null, int progress = 0, string? busy = null, bool background = false)
    {
        var next = new UpdateState(status, release?.Version, release?.Notes ?? "", message, progress, busy, background);
        if (state == next) return;
        state = next;
        host.OnAppThread(() => Changed?.Invoke(next));
    }

    private void Show(bool activate) => host.OnAppThread(() => ShowRequested?.Invoke(activate));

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
        try { File.Delete(path); }
        catch (Exception e) when (KitFiles.IsFileError(e)) { }
    }
}

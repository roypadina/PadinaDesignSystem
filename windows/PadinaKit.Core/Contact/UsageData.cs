using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace PadinaKit;

/// <summary>The only counters that the contact kit sends.</summary>
public static class UsageCounter
{
    public const string Launches = "launches", UncleanExits = "uncleanExits", SettingsOpened = "settingsOpened",
        GuideOpened = "guideOpened", WhatsNewOpened = "whatsNewOpened";
    public const string FeedbackReport = "feedbackCard_report", FeedbackNotNow = "feedbackCard_notNow",
        FeedbackNever = "feedbackCard_never", SupportTip = "supportCard_tip", SupportSnooze = "supportCard_snooze",
        SupportNever = "supportCard_never";
}

/// <summary>Current updater choices. Null checks means the user has yet to choose.</summary>
public sealed record UsageUpdateSettings(bool? UpdateChecks, bool AutoInstall, bool SkippedVersion, UpdatePopUp? PopUp = null)
{
    public void Deconstruct(out bool? updateChecks, out bool autoInstall, out bool skippedVersion) =>
        (updateChecks, autoInstall, skippedVersion) = (UpdateChecks, AutoInstall, SkippedVersion);
}

/// <summary>On-by-default usage data, pending counters and the daily anonymous report for one app.</summary>
public sealed class UsageData
{
    private const string Key = "usage.state";
    private readonly Lock gate = new();
    private readonly KitApp app;
    private readonly KitStore store;
    private readonly int build;
    private readonly Func<UsageUpdateSettings> updateSettings;
    private readonly Func<IReadOnlyDictionary<string, string>>? appSettings;
    private readonly Func<Guid> newId;
    private readonly Func<string[]> installedApps;
    private readonly bool sendsOtherApps;
    private readonly Uri? target;
    private State state;
    private bool started;
    private CancellationTokenSource? sending;
    private Task? cancelling;

    internal HttpClient Http { get; init; } = ContactRelay.Http;

    /// <param name="uninstallKeys">Fixed report slugs mapped to their HKCU Uninstall subkey names.</param>
    public UsageData(KitApp app, KitStore store, int build, Func<UsageUpdateSettings> updateSettings,
        IReadOnlyDictionary<string, string>? uninstallKeys = null, Func<Guid>? newId = null,
        Func<IReadOnlyDictionary<string, string>>? appSettings = null)
    {
        this.app = app;
        this.store = store;
        this.build = build;
        this.updateSettings = updateSettings;
        this.appSettings = appSettings;
        this.newId = newId ?? Guid.NewGuid;
        var known = uninstallKeys?.Where(p => p.Key != app.Slug).ToArray() ?? [];
        installedApps = () => FindInstalled(known);
        sendsOtherApps = known.Length > 0;
        target = ContactRelay.Target(app.FeedbackEndpoint, "events");
        state = PromptStore.Load<State>(store, Key);
        if (!HasEndpoint) return;
        if (store.Unreadable)
        {
            Clear();  // the user may have switched it off; saved, because the next start finds a sound file
            return;
        }
        if (!state.SetupRead)
        {
            var (setupRead, setupChoice) = ReadSetup(Path.Combine(app.DataFolder, "setup.json"));
            state = state with { SetupRead = setupRead, Enabled = setupChoice ?? state.Enabled };
            if (!setupRead) return;
            if (state.Enabled) Save();
            else Clear();
        }
    }

    /// <summary>Whether the build includes the usage data endpoint and settings group.</summary>
    public bool HasEndpoint => app.FeedbackEndpoint is not null;

    /// <summary>Whether usage data is enabled. Turning it off removes the ID and all pending counters.</summary>
    public bool Enabled
    {
        get { lock (gate) return HasEndpoint && state.Enabled; }
        set
        {
            lock (gate)
            {
                if (!HasEndpoint || (state.SetupRead && state.Enabled == value)) return;
                if (value)
                {
                    state = state with { Enabled = true, SetupRead = true };
                    Save();
                }
                else
                {
                    if (sending is not null) cancelling ??= sending.CancelAsync();
                    Clear();
                }
            }
        }
    }

    /// <summary>True: nothing is sent. A new install sets it until its Welcome window is closed, where the switch is.</summary>
    public bool AwaitingWelcome { get; set; }

    /// <summary>What the switch in Settings says: only what this app really sends.</summary>
    /// <param name="never">The app's own promise, a whole sentence: "Never names of your files."</param>
    public string Explanation(string never) =>
        "Once a day: app version, Windows version, how the app was installed, its update settings, " +
        (appSettings is null ? "" : "which features are on, ") + "counts such as launches and Settings opened, " +
        (sendsOtherApps ? "which of my other apps are installed, " : "") +
        $"with a random ID that isn't tied to you or your PC. {never} Turning this off deletes the ID.";

    /// <summary>What the switch in Welcome says, short.</summary>
    internal string WelcomeLine(string where) =>
        "Once a day, with a random ID: app and Windows versions, settings" +
        (sendsOtherApps ? ", use counts and which of my other apps are installed. " : " and use counts. ") +
        $"Change it later in {where}.";

    /// <summary>The exact JSON of the last accepted report, if available.</summary>
    public string? LastReport { get { lock (gate) return Enabled ? state.LastReport : null; } }

    /// <summary>Counts this launch once and remembers whether the preceding run ended cleanly.</summary>
    public void Start(DateTimeOffset now, bool anotherCopyRunning = false)
    {
        lock (gate)
        {
            if (!Enabled || started) return;
            started = true;
            state = state with { FirstSeen = state.FirstSeen ?? now };
            Increment(UsageCounter.Launches);
            if (state.Running && !anotherCopyRunning) Increment(UsageCounter.UncleanExits);
            state = state with { Running = true };
            Save();
        }
    }

    /// <summary>Marks a normal shutdown.</summary>
    public void Stop()
    {
        lock (gate)
        {
            if (!started) return;
            started = false;
            if (!state.Running) return;
            state = state with { Running = false };
            Save();
        }
    }

    /// <summary>Adds to a counter registered for the app at the relay.</summary>
    public void Count(string name, int by = 1)
    {
        if (!ValidKey(name) || by == 0) return;
        lock (gate)
        {
            if (!Enabled) return;
            Increment(name, by);
            Save();
        }
    }

    /// <summary>On an app tick, sends if due and returns true only when the relay accepts the report.</summary>
    public async Task<bool> SendIfDueAsync(DateTimeOffset now, DateTimeOffset? installDate, CancellationToken cancellation = default)
    {
        if (target is null) return false;
        var day = now.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string json;
        Dictionary<string, long> counts;
        CancellationTokenSource pending;
        lock (gate)
        {
            if (!Enabled || AwaitingWelcome || sending is not null || cancellation.IsCancellationRequested ||
                string.CompareOrdinal(state.SentDay, day) >= 0 || now < state.RetryAfter) return false;
            if (state.FirstSeen is not { } first)
            {
                state = state with { FirstSeen = now };
                Save();
                return false;
            }
            if (now < first.AddDays(1)) return false;
            var id = state.Install ?? newId().ToString("D").ToUpperInvariant();
            counts = state.Counts.Where(pair => ValidKey(pair.Key)).ToDictionary();
            json = JsonSerializer.Serialize(new
            {
                app = app.Slug, install = id, day, version = app.Version.Split('-')[0],  // the relay refuses "1.2.0-beta"
                build = build.ToString(CultureInfo.InvariantCulture),
                os = WindowsVersion(Environment.OSVersion.Version.Build), arch = ArchitectureName,
                lang = Language(CultureInfo.CurrentCulture), installAge = InstallAge(installDate, now),
                settings = Settings(app.CanUpdate, updateSettings, appSettings), counts, otherApps = installedApps()
            });
            state = state with { Install = id, RetryAfter = now.AddHours(1) };
            Save();
            sending = pending = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        }

        try
        {
            using var request = ContactRelay.Post(target, app.Slug, new StringContent(json, Encoding.UTF8, "application/json"));
            using var response = await Http.SendAsync(request, pending.Token);
            lock (gate)
            {
                if (!response.IsSuccessStatusCode || pending.IsCancellationRequested || !Enabled) return false;
                foreach (var (key, sent) in counts)
                {
                    var remaining = state.Counts.GetValueOrDefault(key) - sent;
                    if (remaining > 0) state.Counts[key] = remaining;
                    else state.Counts.Remove(key);
                }
                state = state with { SentDay = day, LastReport = json, RetryAfter = null };
                Save();
                return true;
            }
        }
        catch (Exception e) when (ContactRelay.NetworkError(e)) { return false; }
        finally
        {
            Task? optedOut;
            lock (gate)
            {
                optedOut = cancelling;
                cancelling = null;
                sending = null;
            }
            try
            {
                if (optedOut is not null) await optedOut;
            }
            finally { pending.Dispose(); }
        }
    }

    private void Increment(string name, int by = 1) => state.Counts[name] = state.Counts.GetValueOrDefault(name) + by;

    private static bool ValidKey(string name) => name is { Length: >= 1 and <= 64 } && char.IsAsciiLetter(name[0]) &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    private static bool ValidValue(string value) => value is { Length: >= 1 and <= 16 } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '.' or '-');

    private void Clear()
    {
        state = new State { Enabled = false, SetupRead = true, FirstSeen = state.FirstSeen };
        Save();
    }

    private void Save() => store.Set(Key, JsonSerializer.SerializeToNode(state));

    private static (bool Read, bool? Choice) ReadSetup(string path)
    {
        if (KitFiles.ReadIfThere(path) is not { } bytes)
        {
            // Only confirmed absence keeps the default. Access errors leave the choice pending.
            try { File.GetAttributes(path); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return (true, null); }
            catch (Exception e) when (KitFiles.IsFileError(e)) { }
            return (false, false);
        }
        try
        {
            using var json = JsonDocument.Parse(bytes);
            return (true, json.RootElement.ValueKind == JsonValueKind.Object &&
                json.RootElement.TryGetProperty("usageData", out var flag) && flag.ValueKind == JsonValueKind.True);
        }
        catch (JsonException) { return (true, false); }
    }

    private static string[] FindInstalled(KeyValuePair<string, string>[] keys)
    {
        if (!OperatingSystem.IsWindows() || keys.Length == 0) return [];
        const string uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        var installed = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var user = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view);
                using var list = user.OpenSubKey(uninstall);
                if (list is null) continue;
                foreach (var (slug, key) in keys)
                {
                    using var entry = list.OpenSubKey(key);
                    if (entry is not null) installed.Add(slug);
                }
            }
            catch (Exception e) when (KitFiles.IsFileError(e)) { }
        }
        return [.. installed];
    }

    internal static string WindowsVersion(int build) => build >= 22000 ? "11" : "10";
    internal static string ArchitectureName => RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x86_64";

    internal static string Language(CultureInfo culture)
    {
        var lang = culture.TwoLetterISOLanguageName;
        return culture.Name.Length > 0 && lang.Length is 2 or 3 && lang.All(c => c is >= 'a' and <= 'z') ? lang : "?";
    }

    internal static string InstallAge(DateTimeOffset? install, DateTimeOffset now) => (now - install)?.TotalDays switch
    {
        null => "?", < 1 => "0", < 2 => "1", < 8 => "2-7", < 31 => "8-30", < 91 => "31-90", _ => "91+"
    };

    internal static Dictionary<string, string> Settings(bool canUpdate, Func<UsageUpdateSettings> read,
        Func<IReadOnlyDictionary<string, string>>? appSettings = null)
    {
        var settings = new Dictionary<string, string> { ["installSource"] = "direct", ["updateChecks"] = "none" };
        if (canUpdate)
        {
            var update = read();
            settings["updateChecks"] = update.PopUp is { } popUp && update.UpdateChecks is { } checks
                ? checks ? Updater.PopUpValue(popUp) : "off"
                : update.UpdateChecks?.ToString().ToLowerInvariant() ?? "unset";
            settings["autoInstall"] = update.AutoInstall.ToString().ToLowerInvariant();
            settings["skippedVersion"] = update.SkippedVersion.ToString().ToLowerInvariant();
        }
        if (appSettings is not null)
        {
            foreach (var (name, value) in appSettings())
            {
                if (!ValidKey(name)) continue;
                if (ValidValue(value)) settings[name] = value;
                else settings.Remove(name);
            }
        }
        return settings;
    }

    private sealed record State
    {
        public bool Enabled { get; init; } = true;
        public bool SetupRead { get; init; }
        public bool Running { get; init; }
        public string? Install { get; init; }
        public Dictionary<string, long> Counts { get; init; } = [];
        public DateTimeOffset? FirstSeen { get; init; }
        public DateTimeOffset? RetryAfter { get; init; }
        public string? SentDay { get; init; }
        public string? LastReport { get; init; }
    }
}

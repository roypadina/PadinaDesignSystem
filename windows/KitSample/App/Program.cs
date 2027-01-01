using System.IO;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Threading;
using PadinaDesign;
using PadinaKit;

namespace KitSample;

/// <summary>
/// KitSample.exe [--background | --install-update | --quit | --cleanup] [--updated-from X | --update-failed X].
/// The last two come from the setup.
/// </summary>
internal static class Program
{
    private static readonly string Data = Environment.GetEnvironmentVariable("KITSAMPLE_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KitSample");

    private static readonly KitApp App = KitApp.From(Assembly.GetExecutingAssembly(), "Kit Sample", "kit-sample",
        "https://github.com/roypadina/PadinaDesignSystem", Data);

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--cleanup"))
        {
            // For the test of the setup: a clean-up that fails, or takes too long.
            switch (KitFiles.ReadIfThere(Path.Combine(Data, "test-cleanup.txt")) is { } test ? System.Text.Encoding.UTF8.GetString(test) : "")
            {
                case "fail":
                    KitFiles.Write(Path.Combine(Data, "uninstall-problem.txt"), "The sample refuses: שלום.\n"u8.ToArray());
                    return 1;
                case "slow":
                    Thread.Sleep(10000);
                    return 0;
            }
            new SignInStart("KitSample", Environment.ProcessPath!, "--background").TurnOff();
            return 0;
        }

        Application? app = null;
        Sample? sample = null;
        var word = args.FirstOrDefault(arg => arg is "--quit" or "--install-update") ?? "";
        using var only = SingleInstance.Claim("KitSample", word, text => app?.Dispatcher.BeginInvoke(() =>
        {
            if (text == "--quit") app.Shutdown();
            else if (text == "--install-update") _ = sample?.InstallUpdate();
            else sample?.UserOpenedApp();
        }));
        if (only is null || word == "--quit") return 0;

        var existing = File.Exists(Path.Combine(Data, "settings.json"));
        ReadSettings();
#if BROKEN
        // Opened by the user while the setup works: takes the setup's own start over, then ends.
        if (args.Length == 0) { Thread.Sleep(8000); return 3; }
        // A program of the new version that is still open when the old one has to come back.
        var beat = Path.Combine(Data, "broken-beat.txt");
        System.Diagnostics.Process.Start(Path.Combine(AppContext.BaseDirectory, "kitsample-tool.exe"), ["stay", beat]);
        for (var i = 0; i < 80 && !File.Exists(beat); i++) Thread.Sleep(100);
        return 3;
#else
        app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        PDLook.Start(app, App.Name, new PDAccent(0x2F66A8, 0xA3CBF5), null);
        using (sample = new Sample(app, App, args, existing))
        {
            // For CI, which cannot look at a screen: who runs, and what the setup said.
            app.Startup += (_, _) => File.WriteAllText(Path.Combine(Data, "running.txt"), $"{App.Version} {Environment.ProcessId} {string.Join(' ', args)}".TrimEnd());
            app.Exit += (_, _) => only.StopTaking();
            return app.Run();
        }
#endif
    }

    /// <summary>settings.json: written by the first version that runs, and marked by each later one.</summary>
    private static void ReadSettings()
    {
        var path = Path.Combine(Data, "settings.json");
        var settings = KitFiles.ReadIfThere(path) is { } saved ? JsonNode.Parse(saved)!.AsObject() : new JsonObject { ["words"] = "hello" };
        settings["lastVersion"] = App.Version;
        KitFiles.Write(path, System.Text.Encoding.UTF8.GetBytes(settings.ToJsonString()));
    }
}

/// <summary>Every part of the kit in one tray app: copy what your app needs.</summary>
internal sealed class Sample : IDisposable
{
    private const int Build = 1;
    private readonly KitApp kit;
    private readonly KitStore store;
    private readonly Updater updater;
    private readonly UpdateWindow updateWindow;
    private readonly NoticeHistory history = new(null);
    private readonly IDisposable updateHistory;
    private readonly NoticeFeed historyFeed;
    private NoticeHistoryWindow? historyWindow;
    private readonly UsageData usage;
    private readonly Guide guide;
    private readonly ContactCards? cards;
    private readonly PDTray tray;
    private readonly DispatcherTimer minute = new() { Interval = TimeSpan.FromMinutes(1) };
    private readonly DateTimeOffset installed;
    private PDWindow? settings;
    private bool busy;

    internal Sample(Application app, KitApp kit, string[] args, bool existingInstall)
    {
        this.kit = kit;
        store = KitStore.For(kit);
        FileWindow.Start(store);
        updater = new(kit, store, UpdateWindow.Host(app, () => busy ? "the sample pretends to be busy" : cards?.Report.BusyWith, _ => Task.CompletedTask));
        updateWindow = new(updater);
        updateHistory = NoticeUpdates.Record(history, updater);
        historyFeed = new(history);
        var now = DateTimeOffset.UtcNow;
        history.Begin(new NoticeEntry
        {
            Kind = "delivery", Title = "The new rope arrived", Place = "West dock",
            Steps = [new(now.AddMinutes(-20), NoticeWhat.Shown, NoticeWho.App),
                new(now.AddMinutes(-19), NoticeWhat.TimedOut, NoticeWho.App)]
        });
        history.Begin(new NoticeEntry
        {
            Kind = "delivery", Title = "The sails are ready", Place = "East dock",
            Steps = [new(now.AddDays(-1), NoticeWhat.Shown, NoticeWho.App),
                new(now.AddDays(-1).AddMinutes(1), NoticeWhat.Acted, NoticeWho.You, "opened")]
        });
        usage = new(kit, store, Build, () => updater.ForUsageData);
        guide = new(kit, store, new GuideApp(Tour, [], () => busy));
        guide.OpenedByUser += news => usage.Count(news ? UsageCounter.WhatsNewOpened : UsageCounter.GuideOpened);
        cards = new(kit, store, usage, new Uri("https://example.com/tip"), Build, () => [$"Pretends to be busy: {busy}"],
            supporterNote: "Tipped on Ko-fi? Add your Ko-fi name to your feature request.");
        cards.Report.KeepDraft();
        installed = File.GetCreationTimeUtc(Path.Combine(kit.DataFolder, "settings.json"));

        // The setup's news first: a version that failed must not install itself again.
        _ = updater.ApplyOutcome(UpdateOutcome.From(args));
        updater.Start();
        usage.Start(DateTimeOffset.UtcNow);
        guide.Start(existingInstall, quietLaunch: args.Contains("--background"));
        minute.Tick += (_, _) => EveryMinute();
        minute.Start();
        tray = new(System.Drawing.SystemIcons.Application, OpenSettings, Menu) { Tip = $"{kit.Name} {kit.Version}" };
        if (args.Contains("--install-update")) _ = InstallUpdate();
    }

    /// <summary>What a second start asks the running copy: get the newest version now. CI proves the update with it.</summary>
    internal async Task InstallUpdate()
    {
        await updater.CheckNow();
        await updater.Install();
    }

    internal void UserOpenedApp()
    {
        guide.UserOpenedApp();
        OpenSettings();
    }

    private IEnumerable<PDMenuEntry?> Menu() =>
    [
        .. cards!.Entries(),
        UpdateMenu.Entry(updater),
        new("Notification History…", OpenHistory, Glyph: PDGlyph.History),
        new("Settings…", OpenSettings),
        new("Pretend to be busy", () => busy = !busy, On: busy),
        null,
        .. guide.MenuEntries(),
        .. ContactMenu.Entries(cards!.Report),
        null,
        new("Quit", Application.Current.Shutdown)
    ];

    private void OpenHistory()
    {
        if (historyWindow is null)
        {
            historyWindow = new(new NoticeHistoryPage(historyFeed, new NoticeHistoryApp
            {
                Live = entry => NoticeUpdates.Live(entry, updater),
                Words = NoticeUpdates.Words,
                Icon = kind => kind == "delivery" ? (PDGlyph.Inbox, PDMark.Square) : NoticeUpdates.Icon(kind)
            }));
            historyWindow.Closed += (_, _) => historyWindow = null;
        }
        historyWindow.Bring();
    }

    private void OpenSettings()
    {
        if (settings is null)
        {
            usage.Count(UsageCounter.SettingsOpened);
            var groups = new List<UIElement> { UpdateSettings.Group(updater) };
            if (UsageSettings.Group(usage, "Never anything you type.") is { } shared) groups.Add(shared);
            settings = new PDWindow($"{kit.Name} Settings", new PDPane([.. groups]), 560);
            settings.Closed += (_, _) => settings = null;
        }
        settings.Bring();
    }

    private void EveryMinute()
    {
        var now = DateTimeOffset.UtcNow;
        _ = usage.SendIfDueAsync(now, installed);
        cards!.MaybeShow(new(now, installed, kit.Version, FeedbackUses: 0, SupportUses: 0, Calm: !busy && DesktopQuiet.Read().Settled)
        {
            CardShowing = guide.IsShowing || settings is not null
        }, () => new("The sample ran.", [("Price paid", "$0.00")], "A made-up line.", "Another made-up line."));
    }

    private static readonly GuidePage[] Tour =
    [
        new()
        {
            Id = "tray", Introduced = "1.0", Title = "It lives in the tray",
            Text = "Right-click the icon in the corner of the taskbar for the menu.",
            Picture = "A label that says the sample is running.",
            Art = () => new PDPill("The sample is running", PDGlyph.Check, PDRole.Ready)
        }
    ];

    public void Dispose()
    {
        minute.Stop();
        cards?.Close();
        guide.Dispose();
        updateHistory.Dispose();
        updateWindow.Dispose();
        updater.Dispose();
        usage.Stop();
        tray.Dispose();
    }
}

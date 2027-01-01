using System.Globalization;
using System.Text.Json;
using static PadinaKit.Tests.RelayTests;

namespace PadinaKit.Tests;

public sealed class UsageTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 20, 22, 30, 0, TimeSpan.Zero);
    private static readonly Guid Id = Guid.Parse("abcdef00-1234-4567-89ab-1234abcdef00");
    private static readonly UsageUpdateSettings Update = new(false, true, true);

    private static UsageData Usage(KitStore store, HttpClient? http = null, KitApp? app = null, Func<Guid>? id = null) =>
        new(app ?? App(), store, 42, () => Update, newId: id ?? (() => Id)) { Http = http ?? ContactRelay.Http };

    [Fact]
    public async Task BuildsWithoutAnEndpointKeepNoUsageState()
    {
        var store = new KitStore(null);
        var data = Usage(store, app: App(null));
        data.Enabled = true;
        data.Start(Start);
        data.Count(UsageCounter.SettingsOpened);
        Assert.False(await data.SendIfDueAsync(Start.AddDays(9), Start, TestContext.Current.CancellationToken));
        Assert.False(data.HasEndpoint);
        Assert.False(data.Enabled);
        Assert.Null(store.Node("usage.state"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SetupChoiceIsUsedBeforeCountingAndOnlyOnce(bool hasSetup)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"contact-test-{Guid.NewGuid():N}"));
        try
        {
            var path = Path.Combine(folder.FullName, "setup.json");
            if (hasSetup) File.WriteAllText(path, """{"usageData":false}""");
            var app = App(path: folder.FullName);
            var store = KitStore.For(app);
            var data = Usage(store, app: app);
            data.Start(Start);
            data.Count(UsageCounter.SettingsOpened);
            Assert.Equal(!hasSetup, data.Enabled);
            Assert.Equal(hasSetup ? 0 : 2, store.Node("usage.state")!["Counts"]!.AsObject().Count);
            if (!hasSetup) File.WriteAllText(path, """{"usageData":false}""");
            data.Enabled = true;
            Assert.True(Usage(KitStore.For(app), app: app).Enabled);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task HeldSetupPausesUsageUntilRestartOrSettings(bool setupChoice, bool? settingsChoice)
    {
        var folder = Directory.CreateTempSubdirectory("contact-test-");
        try
        {
            var path = Path.Combine(folder.FullName, "setup.json");
            File.WriteAllText(path, JsonSerializer.Serialize(new { usageData = setupChoice }));
            var app = App(path: folder.FullName);
            var store = KitStore.For(app);
            store.Set("usage.state", JsonSerializer.SerializeToNode(new { FirstSeen = Start }));
            var before = store.Node("usage.state")!.ToJsonString();
            using var http = new HttpClient(new LocalHandler((_, _) => throw new InvalidOperationException("Unexpected report")));
            using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var data = Usage(store, http, app);
                Assert.False(data.Enabled);
                data.Start(Start);
                data.Count(UsageCounter.SettingsOpened);
                Assert.False(await data.SendIfDueAsync(Start.AddDays(1), Start, TestContext.Current.CancellationToken));
                Assert.Equal(before, store.Node("usage.state")!.ToJsonString());
                if (settingsChoice is bool choice)
                {
                    data.Enabled = choice;
                    Assert.Equal(choice, data.Enabled);
                }
            }
            Assert.Equal(settingsChoice ?? setupChoice, Usage(KitStore.For(app), app: app).Enabled);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task NothingIsSentBeforeWelcomeIsClosedAndASwitchOffThereStays()
    {
        var store = new KitStore(null);
        var sent = 0;
        using var http = new HttpClient(new LocalHandler((_, _) => { sent++; return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)); }));
        var data = Usage(store, http);
        data.AwaitingWelcome = true;
        data.Start(Start);
        Assert.False(await data.SendIfDueAsync(Start.AddDays(9), Start, TestContext.Current.CancellationToken));
        Assert.Equal(0, sent);
        data.AwaitingWelcome = false;
        Assert.True(await data.SendIfDueAsync(Start.AddDays(9), Start, TestContext.Current.CancellationToken));
        Assert.Equal(1, sent);
        data.Enabled = false;
        Assert.False(Usage(store, http).Enabled);
    }

    [Theory, InlineData(""), InlineData("{ not json"), InlineData("\0\0\0\0\0\0")]
    public void ADamagedStoreIsNotAYes(string text)
    {
        var folder = Directory.CreateTempSubdirectory("contact-test-");
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, "setup.json"), """{"usageData":true}""");
            File.WriteAllText(Path.Combine(folder.FullName, "kit.json"), text);
            var app = App(path: folder.FullName);
            Assert.False(Usage(KitStore.For(app), app: app).Enabled);
            var next = Usage(KitStore.For(app), app: app);
            Assert.False(next.Enabled);
            next.Enabled = true;
            Assert.True(Usage(KitStore.For(app), app: app).Enabled);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task AChoiceInAStoreThatCannotBeReadIsNotForgotten()
    {
        var folder = Directory.CreateTempSubdirectory("contact-test-");
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, "setup.json"), """{"usageData":true}""");
            var app = App(path: folder.FullName);
            Usage(KitStore.For(app), app: app).Enabled = false;
            using (File.Open(Path.Combine(folder.FullName, "kit.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                using var http = new HttpClient(new LocalHandler((_, _) => throw new InvalidOperationException("Unexpected report")));
                var data = Usage(KitStore.For(app), http, app);
                Assert.False(data.Enabled);
                data.Start(Start);
                Assert.False(await data.SendIfDueAsync(Start.AddDays(2), Start, TestContext.Current.CancellationToken));
            }
            Assert.False(Usage(KitStore.For(app), app: app).Enabled);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Theory]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("{\"usageData\":\"true\"}")]
    public async Task InvalidSetupStaysOffUntilEnabledInSettings(string content)
    {
        var folder = Directory.CreateTempSubdirectory("contact-test-");
        try
        {
            var path = Path.Combine(folder.FullName, "setup.json");
            File.WriteAllText(path, content);
            var app = App(path: folder.FullName);
            var store = KitStore.For(app);
            using var http = new HttpClient(new LocalHandler((_, _) => throw new InvalidOperationException("Unexpected report")));
            var data = Usage(store, http, app);
            Assert.False(data.Enabled);
            data.Start(Start);
            data.Count(UsageCounter.SettingsOpened);
            Assert.Empty(store.Node("usage.state")!["Counts"]!.AsObject());
            Assert.False(await data.SendIfDueAsync(Start.AddDays(1), Start, TestContext.Current.CancellationToken));

            File.WriteAllText(path, """{"usageData":true}""");
            data = Usage(KitStore.For(app), app: app);
            Assert.False(data.Enabled);
            data.Enabled = true;
            Assert.True(Usage(KitStore.For(app), app: app).Enabled);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task ReportsMatchTheRelayAndUseUtcDays()
    {
        var reports = new List<string>();
        using var http = new HttpClient(new LocalHandler(async (request, token) =>
        {
            Assert.Equal("/base/v1/events", request.RequestUri?.AbsolutePath);
            reports.Add(await request.Content!.ReadAsStringAsync(token));
            return Answer(204);
        }));
        var store = new KitStore(null);
        var data = Usage(store, http);
        var cancellation = TestContext.Current.CancellationToken;
        data.Start(Start);
        data.Start(Start);
        foreach (var counter in new[] { UsageCounter.SettingsOpened, UsageCounter.GuideOpened, UsageCounter.WhatsNewOpened,
            UsageCounter.FeedbackReport, UsageCounter.FeedbackNotNow, UsageCounter.FeedbackNever,
            UsageCounter.SupportTip, UsageCounter.SupportSnooze, UsageCounter.SupportNever })
            data.Count(counter);
        Assert.False(await data.SendIfDueAsync(Start.AddDays(1).AddSeconds(-1), Start, cancellation));
        Assert.True(await data.SendIfDueAsync(Start.AddDays(1).ToOffset(TimeSpan.FromHours(5)), Start.AddDays(-9), cancellation));
        Assert.False(await data.SendIfDueAsync(Start.AddDays(1).AddMinutes(5), Start, cancellation));
        Assert.True(await data.SendIfDueAsync(Start.AddDays(1).AddHours(2), Start, cancellation));

        using var first = JsonDocument.Parse(reports[0]);
        var report = first.RootElement;
        Assert.Equal(new[] { "app", "arch", "build", "counts", "day", "install", "installAge", "lang", "os", "otherApps", "settings", "version" },
            report.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
        Assert.Equal("2026-12-21", report.GetProperty("day").GetString());
        Assert.Equal("ABCDEF00-1234-4567-89AB-1234ABCDEF00", report.GetProperty("install").GetString());
        Assert.Equal("42", report.GetProperty("build").GetString());
        Assert.Equal("8-30", report.GetProperty("installAge").GetString());
        Assert.Matches("^(10|11)$", report.GetProperty("os").GetString()!);
        Assert.Matches("^(arm64|x86_64)$", report.GetProperty("arch").GetString()!);
        Assert.Matches(@"^([a-z]{2,3}|\?)$", report.GetProperty("lang").GetString()!);
        Assert.Empty(report.GetProperty("otherApps").EnumerateArray());
        var settings = report.GetProperty("settings");
        Assert.Equal("direct", settings.GetProperty("installSource").GetString());
        Assert.Equal("false", settings.GetProperty("updateChecks").GetString());
        Assert.Equal("true", settings.GetProperty("autoInstall").GetString());
        Assert.Equal("true", settings.GetProperty("skippedVersion").GetString());
        Assert.All(settings.EnumerateObject(), x => Assert.Matches("^[A-Za-z0-9+.-]{1,16}$", x.Value.GetString()!));
        var counts = report.GetProperty("counts").EnumerateObject().ToDictionary(x => x.Name, x => x.Value.GetInt32());
        Assert.Equal(new[] { "feedbackCard_never", "feedbackCard_notNow", "feedbackCard_report", "guideOpened", "launches",
            "settingsOpened", "supportCard_never", "supportCard_snooze", "supportCard_tip", "whatsNewOpened" }, counts.Keys.Order(StringComparer.Ordinal));
        Assert.All(counts.Values, count => Assert.Equal(1, count));
        using var second = JsonDocument.Parse(reports[1]);
        Assert.Empty(second.RootElement.GetProperty("counts").EnumerateObject());
        Assert.Equal(reports[1], data.LastReport);
    }

    [Fact]
    public async Task ABetaIsReportedWithItsNumberOnly()
    {
        var report = "";
        using var http = new HttpClient(new LocalHandler(async (request, token) =>
        {
            report = await request.Content!.ReadAsStringAsync(token);
            return Answer(204);
        }));
        var data = Usage(new KitStore(null), http, App() with { Version = "1.4.2-beta" });
        data.Start(Start);
        Assert.True(await data.SendIfDueAsync(Start.AddDays(1), Start, TestContext.Current.CancellationToken));
        using var json = JsonDocument.Parse(report);
        Assert.Equal("1.4.2", json.RootElement.GetProperty("version").GetString());
    }

    [Fact]
    public void TheSwitchNamesOnlyWhatIsSent()
    {
        static UsageData Data(Dictionary<string, string>? others, Func<IReadOnlyDictionary<string, string>>? own) =>
            new(App(), new KitStore(null), 1, () => new(true, false, false), others, appSettings: own);
        var little = Data(null, null).Explanation("Never names of docks.");
        Assert.DoesNotContain("features", little);
        Assert.DoesNotContain("other apps", little);
        Assert.Contains("your PC. Never names of docks. Turning this off", little);
        var all = Data(new() { ["pier-windows"] = "Pier" }, () => new Dictionary<string, string>()).Explanation("Never names of docks.");
        Assert.Contains("which features are on", all);
        Assert.Contains("which of my other apps are installed", all);
    }

    [Fact]
    public async Task FailureRetriesAfterAnHourAndSuccessKeepsNewCounters()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reply = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = 0;
        using var http = new HttpClient(new LocalHandler(async (_, token) =>
        {
            if (++attempts == 1) return Answer(503);
            started.SetResult();
            return await reply.Task.WaitAsync(token);
        }));
        var store = new KitStore(null);
        var data = Usage(store, http);
        var cancellation = TestContext.Current.CancellationToken;
        data.Start(Start);
        var due = Start.AddDays(1);
        Assert.False(await data.SendIfDueAsync(due, Start, cancellation));
        Assert.Null(data.LastReport);
        data = Usage(store, http);
        Assert.False(await data.SendIfDueAsync(due.AddHours(1).AddSeconds(-1), Start, cancellation));
        Assert.Equal(1, attempts);
        var send = data.SendIfDueAsync(due.AddHours(1), Start, cancellation);
        await started.Task.WaitAsync(cancellation);
        data.Count(UsageCounter.Launches);
        data.Count(UsageCounter.SettingsOpened);
        Assert.False(await data.SendIfDueAsync(due.AddHours(2), Start, cancellation));
        reply.SetResult(Answer(201));
        Assert.True(await send);
        var pending = store.Node("usage.state")!["Counts"]!;
        Assert.Equal(1L, (long)pending["launches"]!);
        Assert.Equal(1L, (long)pending["settingsOpened"]!);
    }

    [Fact]
    public async Task OptingOutDiscardsAnInFlightReportAndRotatesTheId()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reply = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var newId = Guid.Parse("f0000000-0000-0000-0000-000000000001");
        var ids = new Queue<Guid>([Id, newId]);
        var optOutAttempts = 0;
        using var http = new HttpClient(new LocalHandler(async (_, _) =>
        {
            if (++optOutAttempts > 1) return Answer(201);
            started.SetResult();
            return await reply.Task;
        }));
        var store = new KitStore(null);
        var data = Usage(store, http, id: ids.Dequeue);
        var cancellation = TestContext.Current.CancellationToken;
        data.Start(Start);
        var old = data.SendIfDueAsync(Start.AddDays(1), Start, cancellation);
        await started.Task.WaitAsync(cancellation);
        data.Enabled = false;
        Assert.Null(store.Node("usage.state")!["Install"]?.GetValue<string>());
        Assert.Empty(store.Node("usage.state")!["Counts"]!.AsObject());
        data.Enabled = true;
        data.Count(UsageCounter.SettingsOpened);
        reply.SetResult(Answer(201));
        Assert.False(await old);
        Assert.Null(data.LastReport);
        Assert.Equal(1L, (long)store.Node("usage.state")!["Counts"]!["settingsOpened"]!);
        Assert.True(await data.SendIfDueAsync(Start.AddDays(2), Start, cancellation));
        Assert.Contains(newId.ToString("D").ToUpperInvariant(), data.LastReport!);
    }

    [Theory]
    [InlineData(false, false, 1, 0)]
    [InlineData(true, false, 2, 1)]
    [InlineData(true, true, 2, 0)]
    public void LaunchAndUncleanExitCounts(bool leftRunning, bool anotherCopy, long launches, long crashes)
    {
        var store = new KitStore(null);
        var first = Usage(store);
        first.Start(Start);
        if (!leftRunning)
            first.Stop();
        else
            Usage(store).Start(Start.AddMinutes(1), anotherCopy);
        var counts = store.Node("usage.state")!["Counts"]!;
        Assert.Equal(launches, (long)counts["launches"]!);
        Assert.Equal(crashes, counts["uncleanExits"] is { } count ? (long)count : 0);
    }

    [Fact]
    public async Task ReportMergesAppSettingsAndSkipsValuesAndNamesTheRelayCannotAccept()
    {
        using var http = new HttpClient(new LocalHandler((_, _) => Task.FromResult(Answer(204))));
        var data = new UsageData(App(), new KitStore(null), 42, () => Update,
            appSettings: () => new Dictionary<string, string>
            {
                ["updateChecks"] = "true",
                ["autoInstall"] = "private setting",
                ["feature_mode"] = "2-7",
                ["bad name"] = "true",
                ["tooLong"] = "abcdefghijklmnopq",
                ["empty"] = "",
                ["unicode"] = "é",
                ["lineBreak"] = "true\n",
                [new string('k', 65)] = "true"
            }) { Http = http };
        data.Start(Start);
        data.Count("messagesSent", by: 3);
        data.Count("messagesSent", by: 2);
        data.Count("missing setting");
        data.Count("9badName");
        data.Count(new string('c', 65));
        data.Count("zero", by: 0);
        Assert.True(await data.SendIfDueAsync(Start.AddDays(1), Start, TestContext.Current.CancellationToken));
        using var json = JsonDocument.Parse(data.LastReport!);
        var settings = json.RootElement.GetProperty("settings");
        Assert.Equal("true", settings.GetProperty("updateChecks").GetString());
        Assert.Equal("2-7", settings.GetProperty("feature_mode").GetString());
        Assert.Equal(new[] { "feature_mode", "installSource", "skippedVersion", "updateChecks" },
            settings.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        var counts = json.RootElement.GetProperty("counts");
        Assert.Equal(5, counts.GetProperty("messagesSent").GetInt32());
        Assert.Equal(new[] { "launches", "messagesSent" },
            counts.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void WindowsBuildAndUpdaterSnapshotMatchRelayVocabulary()
    {
        Assert.Equal("10", UsageData.WindowsVersion(21999));
        Assert.Equal("11", UsageData.WindowsVersion(22000));
        Assert.Equal("he", UsageData.Language(CultureInfo.GetCultureInfo("he-IL")));
        Assert.Equal("?", UsageData.Language(CultureInfo.InvariantCulture));
        Assert.Equal("none", UsageData.Settings(false, () => throw new InvalidOperationException())["updateChecks"]);
        Assert.Equal("unset", UsageData.Settings(true, () => new(null, false, false))["updateChecks"]);
        Assert.Equal("true", UsageData.Settings(true, () => new(true, false, false))["updateChecks"]);
        Assert.Equal("false", UsageData.Settings(true, () => new(true, false, false))["autoInstall"]);
    }
    [Theory]
    [InlineData(false, UpdatePopUp.WhenOut, "off")]
    [InlineData(true, UpdatePopUp.WhenOut, "rightAway")]
    [InlineData(true, UpdatePopUp.Weekly, "weekly")]
    [InlineData(true, UpdatePopUp.Never, "never")]
    public void UpdateNoticeChoiceIsReportedWhenSupplied(bool checks, UpdatePopUp choice, string expected) =>
        Assert.Equal(expected, UsageData.Settings(true, () => new(checks, false, false, choice))["updateChecks"]);

}

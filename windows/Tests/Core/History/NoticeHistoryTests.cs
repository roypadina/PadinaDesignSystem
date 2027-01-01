using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using static PadinaKit.NoticeWhat;

namespace PadinaKit.Tests;

public sealed partial class NoticeHistoryTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly CultureInfo British = CultureInfo.GetCultureInfo("en-GB");
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;
    private readonly string folder = Directory.CreateTempSubdirectory("notice-history-").FullName;
    private string Store => Path.Combine(folder, "notices.jsonl");
    private string Broken => Path.Combine(folder, "notices.broken.jsonl");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private static NoticeEntry Notice(string title = "Fictional task", DateTimeOffset? at = null,
        string what = Shown, string? code = null) => new()
    {
        Kind = "test", Title = title, Place = "Example", Steps = [new(at ?? Start, what, NoticeWho.App, code)]
    };

    [Fact]
    public void SharedVectors()
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "History", "vectors.json")));
        foreach (var vector in json.RootElement.GetProperty("files").EnumerateArray())
        {
            var lines = vector.GetProperty("lines").EnumerateArray().Select(line => line.GetString());
            File.WriteAllText(Store, string.Join("\r\n", lines) + "\r\n");
            var history = new NoticeHistory(Store);
            Check(history.LoadNow(), vector);
            var expected = vector.GetProperty("expected");
            if (expected.GetArrayLength() != 0)
            {
                var removed = history.Remove(_ => true);
                Assert.Empty(new NoticeHistory(Store).LoadNow().Entries);
                history.Restore(removed);
            }
            Check(new NoticeHistory(Store).LoadNow(), vector);
        }

        foreach (var vector in json.RootElement.GetProperty("sentences").EnumerateArray())
        {
            var step = NoticeJson.Step(vector.GetProperty("step"));
            Assert.Equal(vector.GetProperty("sentence").GetString(), NoticeWords.Sentence(step, culture: British, zone: Utc));
            Assert.Equal("App wording", NoticeWords.Sentence(step, _ => "App wording"));
        }
        foreach (var vector in json.RootElement.GetProperty("ids").EnumerateArray())
            Assert.Equal(vector.GetProperty("id").GetGuid(), NoticeHistory.Id(vector.GetProperty("input").GetString()!));

        static void Check(NoticeHistory.Loaded loaded, JsonElement vector)
        {
            Assert.Equal(vector.TryGetProperty("problem", out var problem) ? problem.GetString() : null, loaded.Problem);
            var expected = vector.GetProperty("expected").EnumerateArray().ToArray();
            Assert.Equal(expected.Select(item => NoticeJson.Entry(item.GetProperty("entry"))), loaded.Entries);
            foreach (var (item, entry) in expected.Zip(loaded.Entries))
            {
                var outcome = entry.Outcome(item.GetProperty("showing").GetBoolean());
                Assert.Equal(item.GetProperty("outcome").GetString(), outcome.Kind.ToString().ToLowerInvariant());
                Assert.Equal(item.GetProperty("pill").GetString(), NoticeWords.Pill(outcome, entry.OutcomeStep, culture: British, zone: Utc));
            }
        }
    }

    [Fact]
    public void OutcomeWitnessesAndOrder()
    {
        var history = new NoticeHistory(null);
        var hidden = Notice("Paused", Start.AddSeconds(1), NotShown, "paused");
        var shown = Notice("Shown");
        history.Begin(hidden);
        history.Begin(shown);
        history.Step(shown.Id, new(Start.AddSeconds(8), Snoozed, NoticeWho.You, Until: Start.AddHours(1)));
        history.Step(shown.Id, new(Start.AddSeconds(9), TimedOut, NoticeWho.App));
        var initial = history.LoadNow().Entries;
        Assert.Equal(new[] { hidden.Id, shown.Id }, initial.Select(entry => entry.Id));
        Assert.Equal(NoticeOutcomeKind.Missed, initial[^1].Outcome(false).Kind);

        foreach (var what in new[] { Acted, Dismissed, Closed, RunStarted, AgentMark, PhoneAnswered, Resolved })
        {
            var copy = shown with { Steps = [.. shown.Steps, new(Start, what, NoticeWho.Elsewhere), new(Start, TimedOut, NoticeWho.App)] };
            Assert.Equal(NoticeOutcomeKind.Quiet, copy.Outcome(false).Kind);
        }
        history.Present(shown, at: Start.AddSeconds(10));
        var latest = history.LoadNow().Entries[0];
        Assert.Equal(ShownAgain, latest.Steps[^1].What);
        Assert.Equal("Shown, Example, Showing", latest.Spoken(true));

        var nextDay = new NoticeStep(Start, Snoozed, NoticeWho.You, Until: Start.AddDays(1));
        Assert.Equal("Back Sat 10:00", NoticeWords.Pill(new(NoticeOutcomeKind.Snoozed, nextDay.Until), nextDay, culture: British, zone: Utc));
    }

    [Fact]
    public void RoundTripRepairsTornTail()
    {
        var entry = Notice();
        var path = Path.Combine(folder, "private", "notices.jsonl");
        var history = new NoticeHistory(path);
        history.Present(entry, "known", NoticeWho.Rule, Start.AddMilliseconds(125));
        history.Present(entry, at: Start.AddSeconds(1));
        Assert.True(history.Flush());
        var first = Assert.Single(history.LoadNow().Entries);
        var content = File.ReadAllText(path);
        Assert.StartsWith("{\"notices\":1}\n", content);
        Assert.Contains(".125Z", content);
        Assert.Equal(new[] { Shown, ShownAgain }, first.Steps.Select(s => s.What));
        Assert.Equal(NoticeWho.Rule, first.Steps[0].Who);
        if (!OperatingSystem.IsWindows())
        {
            const UnixFileMode file = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            Assert.Equal(file, File.GetUnixFileMode(path));
            Assert.Equal(file, File.GetUnixFileMode(path + ".lock"));
            Assert.Equal(file | UnixFileMode.UserExecute, File.GetUnixFileMode(Path.GetDirectoryName(path)!));
        }

        File.AppendAllText(path, $$$"""
            {bad line}
            {"id":"{{{entry.Id:D}}}","step":{"at":"2027-01-01T08:00:00.000Z","what":"timedOut","who":"app"}}
            """);
        Assert.True(history.ChangedOnDisk());
        Assert.Equal(first, Assert.Single(history.LoadNow().Entries));
        Assert.False(history.ChangedOnDisk());
        history.StepNow(entry.Id, new(Start, Acted, NoticeWho.You, "done"));
        Assert.Equal(new[] { Shown, ShownAgain, Acted }, Assert.Single(new NoticeHistory(path).LoadNow().Entries).Steps.Select(s => s.What));
    }

    [Theory]
    [InlineData("""{"notices":2}""")]
    [InlineData("""{"notices":1e100}""")]
    public void NewerAndBrokenFilesAndDrafts(string newer)
    {
        File.WriteAllText(Store, newer);
        var history = new NoticeHistory(Store);
        history.BeginNow(Notice());
        var newerFile = history.LoadNow();
        Assert.Equal("This history was written by a newer version of the app.", newerFile.Problem);
        Assert.True(newerFile.NewerFile);
        Assert.False(history.ChangedOnDisk());
        Assert.Throws<NoticeHistoryException>(history.Clear);
        Assert.Equal(newer, File.ReadAllText(Store));

        File.WriteAllText(Store, "broken\n");
        Assert.Empty(history.LoadNow().Entries);
        Assert.Equal("broken\n", File.ReadAllText(Broken));
        File.SetLastWriteTimeUtc(Broken, Start.UtcDateTime.AddDays(-9));
        var oldDraft = Draft();
        File.SetLastWriteTimeUtc(oldDraft, Start.UtcDateTime.AddDays(-2));
        var recentDraft = Draft();
        File.SetLastWriteTimeUtc(recentDraft, Start.UtcDateTime.AddHours(-1));
        var unrelated = Path.Combine(folder, $"other.{Guid.NewGuid():N}.tmp");
        File.WriteAllText(unrelated, "");
        Assert.Equal(0, history.Trim(7, Start));
        Assert.False(File.Exists(Broken));
        Assert.False(File.Exists(oldDraft));
        Assert.True(File.Exists(recentDraft));

        File.WriteAllText(Store, "broken again\n");
        history.Clear();
        Assert.False(File.Exists(Broken));
        Assert.False(File.Exists(recentDraft));
        Assert.True(File.Exists(unrelated));
        Assert.Equal("{\"notices\":1}\n", File.ReadAllText(Store));

        File.WriteAllText(Store, """{"notices":1}""");
        history.BeginNow(Notice("Header with no newline"));
        Assert.Single(new NoticeHistory(Store).LoadNow().Entries);
    }

    private string Draft()
    {
        var path = $"{Store}.{Guid.NewGuid():N}.tmp";
        File.WriteAllText(path, "abandoned draft");
        return path;
    }

    [Fact]
    public async Task ClearDropsQueuedStepsAndChangedHandlersAreIndependent()
    {
        var history = new NoticeHistory(Store);
        var entry = Notice();
        var observed = new TaskCompletionSource<NoticeHistory.Loaded>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Throw() => throw new InvalidOperationException();
        void Read() => observed.TrySetResult(history.LoadNow());
        history.Changed += Throw;
        history.Changed += Read;
        history.Begin(entry);
        Assert.Equal(entry, Assert.Single((await observed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).Entries));
        history.Changed -= Throw;
        history.Changed -= Read;

        history.Step(entry.Id, new(Start, Snoozed, NoticeWho.You));
        history.Clear();
        history.Step(entry.Id, new(Start, Acted, NoticeWho.You));
        Assert.Empty(history.LoadNow().Entries);
        Assert.Empty(new NoticeHistory(Store).LoadNow().Entries);
    }

    [Fact]
    public async Task ClearAsyncIsOrderedBeforeRecordingsMadeAfterTheCall()
    {
        var history = new NoticeHistory(Store);
        history.Begin(Notice("Before clear"));
        var cleared = history.ClearAsync();
        var after = Notice("After clear");
        history.Begin(after);
        Assert.True(history.Flush());
        await cleared;
        Assert.Equal(after, Assert.Single(history.LoadNow().Entries));
    }

    [Fact]
    public async Task QueuedRecordingUsesTheTimeOfTheCall()
    {
        var clock = new HistoryClock { Now = Start };
        var history = new NoticeHistory(null, clock);
        history.BeginNow(Notice("First"));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        history.InterruptOpen(_ =>
        {
            entered.TrySetResult();
            release.Wait(TimeSpan.FromSeconds(5));
            return false;
        });
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            var pending = Notice("Second");
            history.Present(pending);
            clock.Now = Start.AddHours(1);
            release.Set();
            Assert.Equal(Start, Assert.Single(history.LoadNow().Entries, entry => entry.Id == pending.Id).LastShown);
        }
        finally { release.Set(); }
    }

    private sealed class HistoryClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void DeleteRestoreTrimAndInterruptUseTheSameCutoff()
    {
        var history = new NoticeHistory(Store);
        var old = Notice("Old", Start.AddDays(-10));
        var boundary = Notice("Boundary", Start.AddDays(-7));
        var kept = Notice("Snoozed", Start.AddDays(-10));
        var open = Notice("Shown");
        history.Begin(old);
        history.Begin(boundary);
        history.Begin(kept);
        history.Begin(open);
        history.Step(kept.Id, new(Start.AddSeconds(-1), Snoozed, NoticeWho.You, Until: Start.AddSeconds(30)));
        Assert.Equal(1, history.Count(7, Start));
        var removed = history.Remove(entry => entry.Id == open.Id);
        Assert.Equal(open, Assert.Single(removed));
        history.StepNow(open.Id, new(Start, Acted, NoticeWho.App));
        history.Restore(removed);
        Assert.Equal(1, history.Trim(7, Start));
        history.InterruptOpen(entry => entry.Id == open.Id, Start.AddSeconds(5));
        history.InterruptOpen(entry => entry.Id == open.Id, Start.AddSeconds(6));
        var entries = history.LoadNow().Entries;
        Assert.Equal(new[] { open.Id, boundary.Id, kept.Id }, entries.Select(entry => entry.Id));
        Assert.Equal(new[] { Shown, Interrupted }, entries[0].Steps.Select(step => step.What));
        Assert.Equal(new(NoticeOutcomeKind.Snoozed, Start.AddSeconds(30)), entries[^1].Outcome(false));

        history.InterruptOpen(_ => throw new InvalidOperationException(), Start);
        history.InterruptOpen(entry => entry.Id == kept.Id, Start.AddSeconds(7));
        var ended = history.LoadNow().Entries[^1];
        Assert.Equal(NoticeOutcomeKind.Quiet, ended.Outcome(false).Kind);
        Assert.Equal("Interrupted: the app was closed", NoticeWords.Pill(ended.Outcome(false), ended.OutcomeStep));
    }

    [Theory]
    [InlineData("שלום Dana", true)]
    [InlineData("12:30 פגישה", true)]
    [InlineData("مرحبا", true)]
    [InlineData("Hello שלום", false)]
    [InlineData("HOT: החשבונית", true)]
    [InlineData("123", false)]
    [InlineData("", false)]
    public void DirectionFollowsTheLetters(string text, bool rightToLeft) =>
        Assert.Equal(rightToLeft, NoticeWords.IsRightToLeft(text));

    [Fact]
    public void CountingLeavesAnUnseenChangeUnseen()
    {
        var page = new NoticeHistory(Store);
        var other = new NoticeHistory(Store);
        page.BeginNow(Notice("First"));
        Assert.Single(page.LoadNow().Entries);
        other.BeginNow(Notice("Second"));
        Assert.Equal(2, page.Count(1, Start.AddDays(2)));
        Assert.True(page.ChangedOnDisk());
    }

    [Fact]
    public void TimesSurviveEveryDayOfALeapYear()
    {
        var entries = Enumerable.Range(0, 1500).Select(i =>
            Notice(i.ToString(CultureInfo.InvariantCulture), Start.AddDays(i).AddSeconds(i * 37 % 86_400).AddMilliseconds(i % 1000))).ToArray();
        new NoticeHistory(Store).Restore(entries);
        var loaded = new NoticeHistory(Store).LoadNow();
        Assert.Equal(entries.Reverse(), loaded.Entries);
    }

    [Fact]
    public void LimitsKeepOutcomeAndNewestEntries()
    {
        var initial = Notice("Crowded");
        var entry = initial with
        {
            Steps = [.. initial.Steps, new(Start.AddSeconds(1), Acted, NoticeWho.Agent),
                new(Start.AddSeconds(2), Acted, NoticeWho.You), new(Start.AddSeconds(3), ShownAgain, NoticeWho.App),
                .. Enumerable.Range(4, 62).Select(i => new NoticeStep(Start.AddSeconds(i), PhoneSent, NoticeWho.Phone)),
                new(Start.AddSeconds(70), TimedOut, NoticeWho.App)]
        };
        new NoticeHistory(Store).BeginNow(entry);
        var kept = Assert.Single(new NoticeHistory(Store).LoadNow().Entries);
        Assert.Equal(50, kept.Steps.Count);
        Assert.Equal(NoticeOutcomeKind.Quiet, kept.Outcome(false).Kind);
        Assert.Equal(Start.AddSeconds(3), kept.LastShown);
        Assert.Equal(entry.Steps[0], kept.Steps[0]);
        Assert.Equal(entry.Steps[^1], kept.Steps[^1]);
        Assert.Contains(kept.Steps, step => step.Who == NoticeWho.You);

        var timer = Stopwatch.StartNew();
        var history = new NoticeHistory(Store);
        history.Clear();
        var many = Enumerable.Range(0, 50_001).Select(i => Notice($"Entry {i}", Start.AddSeconds(i))).ToArray();
        history.Restore(many);
        var loaded = new NoticeHistory(Store).LoadNow();
        Assert.True(loaded.Limited);
        Assert.Equal(50_000, loaded.Entries.Count);
        Assert.Equal("Entry 50000", loaded.Entries[0].Title);
        Assert.Equal("Entry 1", loaded.Entries[^1].Title);
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(20), timer.Elapsed.ToString());
        history.Clear();
        var empty = history.LoadNow();
        Assert.Empty(empty.Entries);
        Assert.False(empty.Limited);
        Assert.Null(empty.Problem);
    }

    [Fact]
    public void OnlySuppliedFieldsAreRecordedAndLimitsKeepWholeLetters()
    {
        var source = new Dictionary<string, string> { ["title"] = "Safe title", ["place"] = "Safe place",
            ["name"] = "Safe name", ["id"] = "opaque-id" };
        foreach (var key in new[] { "prompt", "output", "command", "error", "message", "folder", "link", "token", "pairing", "signIn" })
            source[key] = "MARKER_" + key;
        const string letter = "👩🏽‍🔬";
        var title = source["title"] + string.Concat(Enumerable.Repeat(letter, 210));
        var place = source["place"] + string.Concat(Enumerable.Repeat(letter, 210));
        var name = source["name"] + string.Concat(Enumerable.Repeat(letter, 90));
        var refs = new Dictionary<string, string> { ["object"] = source["id"] };
        var steps = new List<NoticeStep> { new(Start, RunFailed, NoticeWho.Rule, "exit", name) };
        var entry = new NoticeEntry { Kind = "fictional", Title = title, Place = place, Refs = refs, Steps = steps };
        var history = new NoticeHistory(Store);
        history.Begin(entry);
        refs["object"] = "MARKER_REF";
        steps.Clear();
        Assert.True(history.Flush());
        Assert.DoesNotContain("MARKER_", File.ReadAllText(Store));
        var loaded = Assert.Single(new NoticeHistory(Store).LoadNow().Entries);
        Assert.Equal(200, new StringInfo(loaded.Title).LengthInTextElements);
        Assert.Equal(200, new StringInfo(loaded.Place).LengthInTextElements);
        Assert.Equal(80, new StringInfo(Assert.Single(loaded.Steps).Name!).LengthInTextElements);
        Assert.EndsWith(letter, loaded.Title);
        Assert.EndsWith(letter, loaded.Place);
        Assert.EndsWith(letter, loaded.Steps[0].Name);
        Assert.Equal(entry, loaded);
        Assert.Equal(entry.GetHashCode(), loaded.GetHashCode());
    }
}

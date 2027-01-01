namespace PadinaKit.Tests;

public sealed class NoticeViewTests
{
    [Fact]
    public void ARefillKeepsTheSelectionAndOpenCardIndependently()
    {
        var (first, selected, open, newest) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal((selected, open), NoticeViewRules.Refill([first, selected, open], [newest, open, selected], selected, open));
        Assert.Equal((open, open), NoticeViewRules.Refill([first, selected, open], [newest, open, first], selected, open));
        Assert.Equal(((Guid?)first, null), NoticeViewRules.Refill([first, selected, open], [first], open, open));
        Assert.Equal(((Guid?)newest, null), NoticeViewRules.Refill([first, selected], [newest], selected, first));
        Assert.Equal((null, null), NoticeViewRules.Refill([first], [], first, first));
    }

    [Fact]
    public void AClickRunsOnlyTheCurrentAnswerWithTheSameIdentityAndWords()
    {
        var calls = 0;
        var entry = new NoticeEntry { Kind = "message", Title = "Pier lights" };
        var old = new NoticeButton("open", "Open", () => throw new InvalidOperationException(), Stamp: "first");
        var current = old with { Run = () => calls++ };
        Assert.True(NoticeViewRules.Invoke(_ => new([current]), entry, old));
        foreach (var changed in new[] { current with { Id = "new" }, current with { Title = "Open elsewhere" },
            current with { Stamp = "second" }, current with { Enabled = false }, current with { Run = null } })
            Assert.False(NoticeViewRules.Invoke(_ => new([changed]), entry, old));
        Assert.False(NoticeViewRules.Invoke(_ => new(), entry, old));
        Assert.False(NoticeViewRules.Invoke(_ => throw new InvalidOperationException(), entry, old));
        Assert.False(NoticeViewRules.Invoke(_ => new([old]), entry, old));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void AMenuClickChecksBothTheMenuAndTheItemAtTheTimeOfTheClick()
    {
        var calls = 0;
        var entry = new NoticeEntry { Kind = "message", Title = "Tide posted" };
        var item = new NoticeMenuItem("next", "Tomorrow", () => throw new InvalidOperationException(), Stamp: "next");
        var shown = new NoticeButton("wait", "Later", Menu: [item], Stamp: "first");
        var fresh = item with { Run = () => calls++ };
        Assert.True(NoticeViewRules.Invoke(_ => new([shown with { Menu = [fresh] }]), entry, shown, item));
        foreach (var changed in new[] { fresh with { Id = "next2" }, fresh with { Title = "Next week" },
            fresh with { Stamp = "moved" }, fresh with { Enabled = false } })
            Assert.False(NoticeViewRules.Invoke(_ => new([shown with { Menu = [changed] }]), entry, shown, item));
        Assert.False(NoticeViewRules.Invoke(_ => new([shown with { Stamp = "second", Menu = [fresh] }]), entry, shown, item));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void TheDayHeadingUsesTheLocalDayAndTheCulturesMonthOrder()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(2), "Test", "Test");
        var at = new DateTimeOffset(2027, 1, 1, 23, 0, 0, TimeSpan.Zero);
        var today = NoticeViewRules.Day(at, zone);
        Assert.Equal(new DateTime(2027, 1, 2), today);
        Assert.Equal("Today", NoticeViewRules.DayName(today, today));
        Assert.Equal("Yesterday", NoticeViewRules.DayName(today.AddDays(-1), today));
        Assert.Equal("Thursday, Dec 31", NoticeViewRules.DayName(today.AddDays(-2), today, new("en-US")));
        Assert.Equal("Thursday, 31 Dec", NoticeViewRules.DayName(today.AddDays(-2), today, new("en-GB")));
    }

    [Fact]
    public void TransientReadErrorsKeepTheLastGoodListForTenSeconds()
    {
        var reads = new NoticeReadState();
        var good = new NoticeHistory.Loaded([new() { Title = "Dock report", Kind = "report" }], Limited: true, Problem: null);
        var failure = new NoticeHistory.Loaded([], false, "The notification history could not be read.");
        var newer = new NoticeHistory.Loaded([], false, "Written by a newer app.") { NewerFile = true };
        Assert.Same(failure, reads.Display(failure, TimeSpan.Zero));
        Assert.Same(good, reads.Display(good, TimeSpan.FromSeconds(1)));
        Assert.Same(good, reads.Display(failure, TimeSpan.FromSeconds(2)));
        Assert.Same(good, reads.Display(failure, TimeSpan.FromSeconds(11)));
        Assert.Same(failure, reads.Display(failure, TimeSpan.FromSeconds(12)));
        Assert.Same(good, reads.Display(good, TimeSpan.FromSeconds(13)));
        Assert.Same(good, reads.Display(failure, TimeSpan.FromSeconds(14)));
        Assert.Same(newer, reads.Display(newer, TimeSpan.FromSeconds(15)));
    }

    [Fact]
    public void RetentionWordsUseSingularDayAndEntryIndependently()
    {
        Assert.Equal("Kept on this PC for 1 day", NoticeDaysWords.Retention(1));
        Assert.Equal("Kept on this PC for 7 days", NoticeDaysWords.Retention(7));
        Assert.Equal("Keeping history for 1 day will delete 12 entries.", NoticeDaysWords.Question(1, 12));
        Assert.Equal("Keeping history for 3 days will delete 1 entry.", NoticeDaysWords.Question(3, 1));
        Assert.Equal("Delete 1 Entry", NoticeDaysWords.Confirm(1));
        Assert.Equal("Delete 12 Entries", NoticeDaysWords.Confirm(12));
    }
}

using System.Text.Json;
using System.Text.Json.Nodes;

namespace PadinaKit;

public sealed partial class Updater
{
    private const string PopUpSetting = "updates.popUp";
    private const string LastPopUp = "updates.lastPopUp";
    private const string Reminders = "updates.reminders";
    private static readonly TimeSpan PopUpWeek = TimeSpan.FromDays(7);
    private readonly Lock notices = new();
    private readonly Dictionary<string, Reminder> reminders;
    private Version? noticeNumber;
    private bool noticePresented;
    private string? onScreen;

    private sealed record Reminder(bool Closed = false, DateTimeOffset? Until = null);

    /// <summary>The user's notice choice, defaulting to Never when updates install automatically.</summary>
    public UpdatePopUp PopUp
    {
        get => store.Text(PopUpSetting) switch
        {
            "rightAway" => UpdatePopUp.WhenOut,
            "weekly" => UpdatePopUp.Weekly,
            "never" => UpdatePopUp.Never,
            _ => InstallAutomatically ? UpdatePopUp.Never : UpdatePopUp.WhenOut
        };
        set
        {
            store.Set(PopUpSetting, PopUpValue(value));
            SettingsChanged();
        }
    }

    /// <summary>The current offer or the one found on the last run, until the feed is checked again.</summary>
    public string? OfferedVersion
    {
        get
        {
            if (!Enabled) return null;
            var current = State.Version;
            var number = UpdateFeed.Number(current ?? store.Text(Offered));
            if (number is null || number <= Running || number == UpdateFeed.Number(store.Text(Skipped))) return null;
            var spelling = current ?? store.Text(OfferedSpelling);
            return UpdateFeed.Number(spelling) == number ? spelling : DisplayVersion(number);
        }
    }

    private static string DisplayVersion(Version number) =>
        number.Revision != 0 ? number.ToString(4) : number.Build != 0 ? number.ToString(3) :
        number.Minor != 0 ? number.ToString(2) : number.ToString(1);

    internal static string PopUpValue(UpdatePopUp choice) => choice switch
    {
        UpdatePopUp.WhenOut => "rightAway",
        UpdatePopUp.Weekly => "weekly",
        UpdatePopUp.Never => "never",
        _ => throw new ArgumentOutOfRangeException(nameof(choice))
    };

    internal event Action? SettingsUpdated;
    internal event Action? NoticeChanged;

    internal enum NoticeAction { Shown, Closed, Later, Opened }
    internal sealed record NoticeObservation(string Version, NoticeAction Action, DateTimeOffset At, DateTimeOffset? Until = null);
    internal event Action<NoticeObservation>? NoticeObserved;
    private string? openingNotice;

    internal void NoticeWindowShown(string version)
    {
        if (openingNotice != version || OfferedVersion != version || stop.IsCancellationRequested) return;
        openingNotice = null;
        Observe(version, NoticeAction.Opened, clock.GetUtcNow());
    }

    internal bool IsNoticeShowing(string version)
    {
        lock (notices) return onScreen == version && IsActiveNotice(version);
    }

    internal void NoticeHidden(string version)
    {
        lock (notices)
            if (onScreen == version) onScreen = null;
    }

    private void Observe(string version, NoticeAction action, DateTimeOffset at, DateTimeOffset? until = null)
    {
        if (NoticeObserved is not { } observers) return;
        foreach (Action<NoticeObservation> observer in observers.GetInvocationList())
            try { observer(new(version, action, at, until)); }
            catch (Exception) { }
    }

    internal UpdateState? Notice
    {
        get
        {
            lock (notices)
            {
                var current = State;
                return noticeNumber is not null && CanKeepNotice(current, noticeNumber) ? current : null;
            }
        }
    }

    internal bool NoticeInstallsAutomatically =>
        UpdateFeed.Number(State.Version) is { } number && InstallsAutomatically(number);

    private bool InstallsAutomatically(Version number) =>
        InstallAutomatically && !automaticPaused && !LastCheckFailed && store.Flag(FailedKey(number)) != true;

    private bool CanKeepNotice(UpdateState state, Version version) => !stop.IsCancellationRequested && CheckAutomatically &&
        PopUp != UpdatePopUp.Never && state.Status != UpdateStatus.Installing && UpdateFeed.Number(state.Version) == version;

    private void RefreshNotice()
    {
        lock (notices)
            if (noticeNumber is not null && !CanKeepNotice(State, noticeNumber)) noticeNumber = null;
    }

    private void SettingsChanged()
    {
        RefreshNotice();
        host.OnAppThread(() =>
        {
            SettingsUpdated?.Invoke();
            NoticeChanged?.Invoke();
        });
        wake.Writer.TryWrite(true);
    }

    private bool NoticeDue(UpdateRelease current)
    {
        if (noticeNumber is not null || !CanKeepNotice(State, current.Number) ||
            State.Status is not (UpdateStatus.Available or UpdateStatus.Ready or UpdateStatus.WaitingFor)) return false;
        return NoticeEligible(current.Number);
    }

    private bool NoticeEligible(Version number)
    {
        var reminder = reminders.GetValueOrDefault(number.ToString());
        if (reminder?.Closed == true) return false;
        if (noticePresented && noticeNumber == number) return true;
        return reminder?.Until is { } later ? later <= clock.GetUtcNow() :
            PopUp != UpdatePopUp.Weekly || Since(store.Date(LastPopUp)) >= PopUpWeek;
    }

    internal bool MayShowNotice(string version)
    {
        lock (notices)
            if (!IsActiveNotice(version) || !NoticeEligible(noticeNumber!)) return false;
        try { return host.BusyWith() is null; }
        catch (Exception) { return false; }
    }

    private async Task AskAbout(UpdateRelease current)
    {
        lock (notices)
            if (NoticeChanged is null || !NoticeDue(current)) return;

        await OnAppThread(() =>
        {
            if (host.BusyWith() is not null) return false;
            lock (notices)
            {
                if (NoticeChanged is null || !NoticeDue(current)) return false;
                noticeNumber = current.Number;
                noticePresented = false;
            }
            NoticeChanged?.Invoke();
            return true;
        });
    }

    internal void NoticePresented(string version, bool newPopup = false)
    {
        lock (notices)
        {
            if (noticeNumber is not { } number || number != UpdateFeed.Number(version) ||
                !CanKeepNotice(State, number)) return;
            var offered = State.Version ?? version;
            onScreen = offered;
            if (noticePresented && !newPopup) return;
            var at = clock.GetUtcNow();
            if (!noticePresented)
            {
                noticePresented = true;
                store.Set(LastPopUp, at);
                if (reminders.Remove(number.ToString())) SaveReminders();
            }
            Observe(offered, NoticeAction.Shown, at);
        }
    }

    internal void DismissNotice(string version)
    {
        lock (notices)
        {
            if (IsActiveNotice(version))
            {
                var offered = State.Version ?? version;
                AnswerOffer(version);
                if (noticePresented) Observe(offered, NoticeAction.Closed, clock.GetUtcNow());
            }
        }
        host.OnAppThread(() => NoticeChanged?.Invoke());
    }

    internal void OfferShownInWindow(string version)
    {
        if (UpdateFeed.Number(version) is not { } number || UpdateFeed.Number(State.Version) != number) return;
        AnswerOffer(version);
        NoticeChanged?.Invoke();
    }

    private void AnswerOffer(string? version)
    {
        if (UpdateFeed.Number(version) is not { } number) return;
        lock (notices)
        {
            reminders[number.ToString()] = new(Closed: true);
            SaveReminders();
            store.Set(Shown, number.ToString());
            if (noticeNumber == number) noticeNumber = null;
        }
    }

    internal void SnoozeNotice(string version, TimeSpan delay)
    {
        lock (notices)
            if (IsActiveNotice(version)) SnoozeOffer(State.Version ?? version, delay);
        host.OnAppThread(() => NoticeChanged?.Invoke());
        wake.Writer.TryWrite(true);
    }

    private bool IsActiveNotice(string version) =>
        noticeNumber is { } number && number == UpdateFeed.Number(version) && CanKeepNotice(State, number);

    private void SnoozeOffer(string version, TimeSpan delay)
    {
        var number = UpdateFeed.Number(version)!;
        lock (notices)
        {
            var at = clock.GetUtcNow();
            var until = at + delay;
            reminders[number.ToString()] = new(Until: until);
            SaveReminders();
            if (UpdateFeed.Number(store.Text(Shown)) == number) store.Remove(Shown);
            if (noticeNumber == number) noticeNumber = null;
            Observe(version, NoticeAction.Later, at, until);
        }
    }

    private Dictionary<string, Reminder> LoadReminders()
    {
        Dictionary<string, Reminder> saved;
        try { saved = store.Node(Reminders)?.Deserialize<Dictionary<string, Reminder>>() ?? []; }
        catch (JsonException) { saved = []; }

        var count = saved.Count;
        foreach (var key in saved.Keys.ToArray())
            if (!(UpdateFeed.Number(key) > Running)) saved.Remove(key);
        if (saved.Count != count) store.Set(Reminders, JsonSerializer.SerializeToNode(saved));
        if (UpdateFeed.Number(store.Text(Shown)) is { } previous)
        {
            if (previous > Running) saved.TryAdd(previous.ToString(), new(Closed: true));
            else store.Remove(Shown);
        }
        return saved;
    }

    private void SaveReminders() => store.Set(Reminders, JsonSerializer.SerializeToNode(reminders));
}

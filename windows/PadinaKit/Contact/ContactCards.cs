using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using PadinaDesign;
using static PadinaDesign.PD;

namespace PadinaKit;

/// <summary>The receipt copy and rows that describe the app's work.</summary>
public sealed record SupportReceipt(string Headline, IReadOnlyList<(string Label, string Value)> Lines, string Pitch, string QuietNote);

/// <summary>Presents and records the two nonactivating contact cards and their tray commands.</summary>
public sealed class ContactCards
{
    internal const double Width = 390;
    private readonly KitApp app;
    private readonly KitStore store;
    private readonly UsageData usage;
    private readonly Uri tipAddress;
    private readonly Func<DateTimeOffset> clock;
    private readonly FeedbackPromptState feedback;
    private readonly SupportPromptState support;
    private PDPopup? popup;
    private FrameworkElement? card;
    private IReadOnlyList<PDMenuEntry> entries = [];
    private DateTimeOffset? shownAt;
    private Action? defer;
    private DateTimeOffset? tipOpened;
    private int presentation;

    /// <summary>Creates the card presenter and its shared report window.</summary>
    public ContactCards(KitApp app, KitStore store, UsageData usage, Uri tipAddress, int build,
        Func<IReadOnlyList<string>>? diagnostics = null, Func<DateTimeOffset>? clock = null)
    {
        this.app = app;
        this.store = store;
        this.usage = usage;
        this.tipAddress = tipAddress;
        this.clock = clock ?? (() => DateTimeOffset.UtcNow);
        feedback = FeedbackPromptState.Load(store);
        support = SupportPromptState.Load(store);
        Report = new ReportWindow(app, build, diagnostics, () =>
        {
            feedback.RecordBugSent(this.clock(), app.Version);
            feedback.Save(store);
        });
    }

    /// <summary>The same report window opened by the tray and feedback card.</summary>
    public ReportWindow Report { get; }

    /// <summary>The current card's actions, available from the tray while it is on screen.</summary>
    public IReadOnlyList<PDMenuEntry> Entries() => card?.IsVisible == true ? entries : [];

    /// <summary>The app's own support button or menu entry: opens the tip page and counts like the card's Tip, so the card stays away.</summary>
    public void OpenTip()
    {
        tipOpened = clock();
        support.Record(SupportAnswer.Tip, tipOpened.Value, app.Version);
        support.Save(store);
        ContactLinks.Open(tipAddress);
    }

    /// <summary>Tries once at a calm app tick. A closed or timed-out card does not take keyboard focus.</summary>
    public void MaybeShow(CardMoment moment, Func<SupportReceipt> receipt, DateTimeOffset? buildDate = null)
    {
        if (popup is not null)
        {
            if (shownAt is null && (!moment.Calm || moment.CardShowing)) Close();
            return;
        }
        if (tipOpened > moment.TipOpened || moment.TipOpened is null) moment = moment with { TipOpened = tipOpened };
        switch (moment.Choose(feedback, support))
        {
            case ContactCard.Feedback: ShowFeedback(buildDate); break;
            case ContactCard.Support: ShowSupport(receipt()); break;
        }
    }

    /// <summary>Defers the current card when another app window needs the user's attention.</summary>
    public void Close()
    {
        if (shownAt is not null) defer?.Invoke();
        else popup?.Close();
    }

    private void ShowFeedback(DateTimeOffset? buildDate)
    {
        var current = ++presentation;
        void Answer(FeedbackAnswer answer)
        {
            if (popup is null || presentation != current) return;
            var answered = clock();
            popup.Close();
            feedback.Record(answer, answered);
            feedback.Save(store);
            usage.Count(answer switch
            {
                FeedbackAnswer.NotNow => UsageCounter.FeedbackNotNow,
                FeedbackAnswer.Never => UsageCounter.FeedbackNever,
                _ => UsageCounter.FeedbackReport
            });
            if (answer is FeedbackAnswer.ReportBug or FeedbackAnswer.RequestFeature)
                Report.Show(answer == FeedbackAnswer.ReportBug ? FeedbackKind.Bug : FeedbackKind.Feature);
        }
        entries = FeedbackEntries(Answer);
        Show(Feedback(app, entries, buildDate is { } built ? (int)(clock() - built).TotalDays : null),
            $"{app.Name} is actively developed", () =>
            {
                feedback.RecordShown(clock());
                feedback.Save(store);
            }, () => Answer(FeedbackAnswer.NotNow));
    }

    private void ShowSupport(SupportReceipt receipt)
    {
        var current = ++presentation;
        void Answer(SupportAnswer answer)
        {
            if (popup is null || presentation != current) return;
            var answered = clock();
            popup.Close();
            if (answer != SupportAnswer.Tip)
            {
                support.Record(answer, answered, app.Version);
                support.Save(store);
            }
            usage.Count(answer switch
            {
                SupportAnswer.Tip => UsageCounter.SupportTip,
                SupportAnswer.Snooze => UsageCounter.SupportSnooze,
                _ => UsageCounter.SupportNever
            });
            if (answer == SupportAnswer.Tip) OpenTip();
        }
        entries = SupportEntries(Answer);
        Show(Support(app, receipt, entries, clock()), $"{app.Name} receipt", () =>
        {
            support.RecordShown(clock());
            support.Save(store);
        }, () => Answer(SupportAnswer.Snooze));
    }

    private void Show(FrameworkElement body, string title, Action recordShown, Action giveUp)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        card = body;
        defer = giveUp;
        body.Loaded += (_, _) =>
        {
            if (card != body || shownAt is not null) return;
            shownAt = clock();
            recordShown();
            timer.Start();
        };
        timer.Tick += (_, _) =>
        {
            if (clock() - shownAt >= TimeSpan.FromMinutes(5) ||
                DesktopQuiet.SecondsSinceInput() > 120 || DesktopQuiet.MicrophoneInUse())
                giveUp();
        };
        popup = PDPopup.Show(new PDPopupContent(new PDSign(PDRole.Quiet, new PDIcon(PDGlyph.Info)), title)
        {
            Look = PDPopupLook.Own, Body = body
        }, closed: _ =>
        {
            timer.Stop();
            popup = null;
            card = null;
            defer = null;
            shownAt = null;
            entries = [];
        });
    }

    internal static IReadOnlyList<PDMenuEntry> FeedbackEntries(Action<FeedbackAnswer> answer) =>
    [
        new("Report a Bug", () => answer(FeedbackAnswer.ReportBug)),
        new("Request a Feature", () => answer(FeedbackAnswer.RequestFeature)),
        new("Not Now", () => answer(FeedbackAnswer.NotNow)),
        new("Don't Ask Again", () => answer(FeedbackAnswer.Never))
    ];

    internal static IReadOnlyList<PDMenuEntry> SupportEntries(Action<SupportAnswer> answer) =>
    [
        new("Tip", () => answer(SupportAnswer.Tip)),
        new("Ask Me in 2 Weeks", () => answer(SupportAnswer.Snooze)),
        new("Don't Ask Again", () => answer(SupportAnswer.Never))
    ];

    internal static FrameworkElement Feedback(KitApp app, IReadOnlyList<PDMenuEntry> actions, int? days = null)
    {
        var words = V(4, Text($"{app.Name} is actively developed", PDFont.Title, wrap: true).Heading(1),
            Text("Found a bug, or missing a feature? Tell me. Reports are very welcome, and fixes and new features usually ship fast.",
                PDFont.Meta, PDColor.SecondaryInk, wrap: true),
            days is >= 0 and <= 14 ? Text(days switch
            {
                0 => "Latest update: today", 1 => "Latest update: yesterday", _ => $"Latest update: {days} days ago"
            }, PDFont.Caption, PDColor.SecondaryInk) : null);
        return Surface(V(10, Fill(words, left: AppIcon(36).Margin(0, 0, 12)),
            Pair(Button(actions[0], kind: PDButtonKind.Filled), Button(actions[1], kind: PDButtonKind.Tinted)),
            Pair(Button(actions[2]), Button(actions[3])),
            Text(app.FeedbackEndpoint is null ? "Opens GitHub in your browser. A GitHub account is needed."
                : "No GitHub account needed. Your report becomes a public GitHub issue.", PDFont.Caption, PDColor.SecondaryInk, wrap: true)));
    }

    internal static FrameworkElement Support(KitApp app, SupportReceipt receipt, IReadOnlyList<PDMenuEntry> actions, DateTimeOffset date)
    {
        var paper = V(6, AppIcon(24), Text($"{app.Name.ToUpperInvariant()} ★ RECEIPT", PDFont.Code, wrap: true).Heading(1),
            Text(date.ToLocalTime().ToString("MMM d, yyyy"), PDFont.Caption, PDColor.SecondaryInk));
        foreach (var (label, value) in (ReadOnlySpan<(string, string)>)[.. receipt.Lines, ("TIP?", "☕ optional")])
        {
            var amount = Said(value, PDFont.Code, wrap: true);
            amount.TextAlignment = TextAlignment.Right;
            paper.Children.Add(Pair(Said(label, PDFont.Code, wrap: true), amount));
        }
        paper.Children.Add(Said(receipt.Headline, PDFont.BodyStrong, wrap: true));
        paper.Children.Add(Said(receipt.Pitch, PDFont.Meta, PDColor.SecondaryInk, wrap: true));
        var slot = Box(null, PDColor.Track, PDRadius.Group);
        slot.Height = 7;
        return Surface(V(10, V(0, slot, Box(paper, PDColor.Soft, PDRadius.Group, 14, 12).Margin(8, 0, 8)),
            Button(actions[0], kind: PDButtonKind.Filled), Pair(Button(actions[1]), Button(actions[2])),
            Said(receipt.QuietNote, PDFont.Caption, PDColor.SecondaryInk, wrap: true)));
    }

    private static Border Surface(UIElement content)
    {
        var border = Box(content, PDColor.Hero, PDRadius.Window, 16, 16, PDColor.Stroke);
        border.Width = Width;
        return border;
    }

    private static FrameworkElement AppIcon(double size) => PDLook.AppIcon is { } icon
        ? new Image { Source = icon, Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Left }
        : new PDSign(PDRole.News, new PDIcon(PDGlyph.Info), size);

    private static PDButton Button(PDMenuEntry entry, PDButtonKind kind = PDButtonKind.Quiet) =>
        new(entry.Title, () => entry.Run?.Invoke(), entry.Title, kind, small: true);

    private static Grid Pair(UIElement left, UIElement right)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(right, 2);
        row.Children.Add(left);
        row.Children.Add(right);
        return row;
    }
}

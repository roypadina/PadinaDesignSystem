using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using PadinaDesign;
using static PadinaDesign.PD;

namespace PadinaKit;

/// <summary>The receipt copy and rows that describe the app's work.</summary>
public sealed record SupportReceipt(string Headline, IReadOnlyList<(string Label, string Value)> Lines, string Pitch, string QuietNote)
{
    /// <summary>"Dec 29, 2026" or "29 Dec 2026", in the order the PC writes dates: for the paper's date and a "since" in the headline.</summary>
    public static string Date(DateTimeOffset date)
    {
        var culture = CultureInfo.CurrentCulture;
        var order = culture.DateTimeFormat.ShortDatePattern;
        var (day, month, year) = (order.IndexOf('d'), order.IndexOf('M'), order.IndexOf('y'));
        return date.ToLocalTime().ToString(year < Math.Min(day, month) ? "yyyy MMM d" : month < day ? "MMM d, yyyy" : "d MMM yyyy", culture);
    }
}

/// <summary>Presents and records the two nonactivating contact cards and their tray commands.</summary>
public sealed class ContactCards
{
    internal const double Width = 390;
    // Paper is the same in light and dark, as on the Mac.
    private const uint Paper = 0xFAF7ED, Ink = 0x292621, Muted = 0x5C544A, SlotInk = 0x171512;
    // Deep red with white words, or in dark coral with dark words, as on the Mac.
    private static (uint Fill, uint Hover, uint Words) Kofi => PDLook.Dark ? (0xFF5E5Bu, 0xFF7F7Du, 0x0D1221u) : (0xC8302Du, 0xAB2926u, 0xFFFFFFu);
    private const string PaperFill = "PD.Contact.Paper", PaperInk = "PD.Contact.PaperInk",
        PaperMuted = "PD.Contact.PaperMuted";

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
    private Action<bool>? defer;  // true: the app closes the card, not the time
    private DateTimeOffset? tipOpened;
    private int presentation;

    /// <summary>Creates the card presenter and its shared report window.</summary>
    public ContactCards(KitApp app, KitStore store, UsageData usage, Uri tipAddress, int build,
        Func<IReadOnlyList<string>>? diagnostics = null, Func<DateTimeOffset>? clock = null, string? supporterNote = null)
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
        }, supporterNote);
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
        if (shownAt is not null && defer is { } giveUp) giveUp(true);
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
        entries = FeedbackEntries(app.Name, Answer);
        Show(Feedback(app, Answer, buildDate is { } built ? (int)(clock() - built).TotalDays : null),
            $"{app.Name} is actively developed", $"Found a bug, or missing a feature? {InTheMenu}", () =>
            {
                feedback.RecordShown(clock());
                feedback.Save(store);
            }, _ => Answer(FeedbackAnswer.NotNow));
    }

    private void ShowSupport(SupportReceipt receipt)
    {
        var current = ++presentation;
        void Answer(SupportAnswer answer)
        {
            if (popup is not { } active || card is not { } shown || presentation != current || defer is null) return;
            if (answer != SupportAnswer.Tip)
            {
                var answered = clock();
                active.Close();
                support.Record(answer, answered, app.Version);
                support.Save(store);
            }
            usage.Count(answer switch
            {
                SupportAnswer.Tip => UsageCounter.SupportTip,
                SupportAnswer.Snooze => UsageCounter.SupportSnooze,
                _ => UsageCounter.SupportNever
            });
            if (answer == SupportAnswer.Tip)
            {
                entries = [];
                defer = null;
                active.Update(PopupContent(SupportThanks(shown.ActualHeight), "Thank you! Opening Ko-fi…"), now: true);
                OpenTip();
                _ = CloseThanks(active);
            }
        }
        entries = SupportEntries(app.Name, Answer);
        Show(Support(app, receipt, Answer, clock()), $"{app.Name} receipt", $"{receipt.Headline.TrimEnd('.')}. Tip a coffee on Ko-fi? {InTheMenu}", () =>
        {
            support.RecordShown(clock());
            support.Save(store);
        }, byApp =>
        {
            if (byApp) support.ClosedByApp(clock());
            Answer(SupportAnswer.Snooze);
        });
    }

    private static async Task CloseThanks(PDPopup active)
    {
        await Task.Delay(TimeSpan.FromSeconds(2));
        active.Close();
    }

    /// <summary>For a screen reader: the card takes no keyboard focus.</summary>
    private string InTheMenu => $"The answers are in the {app.Name} menu: right-click its icon in the taskbar corner.";

    private void Show(FrameworkElement body, string title, string spoken, Action recordShown, Action<bool> giveUp)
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
                giveUp(false);
        };
        popup = PDPopup.Show(PopupContent(body, title) with { Text = spoken }, closed: _ =>
        {
            timer.Stop();
            popup = null;
            card = null;
            defer = null;
            shownAt = null;
            entries = [];
        });
    }

    private static PDPopupContent PopupContent(FrameworkElement body, string title) =>
        new(new PDSign(PDRole.Quiet, new PDIcon(PDGlyph.Info)), title) { Look = PDPopupLook.Own, Body = body };

    internal static IReadOnlyList<PDMenuEntry> FeedbackEntries(string appName, Action<FeedbackAnswer> answer) =>
    [
        new($"Feedback for {appName}", Enabled: false),
        new("Report a Bug…", () => answer(FeedbackAnswer.ReportBug)),
        new("Request a Feature…", () => answer(FeedbackAnswer.RequestFeature)),
        new("Not Now", () => answer(FeedbackAnswer.NotNow)),
        new("Don't Ask Again", () => answer(FeedbackAnswer.Never))
    ];

    internal static IReadOnlyList<PDMenuEntry> SupportEntries(string appName, Action<SupportAnswer> answer) =>
    [
        new($"Support {appName}", Enabled: false),
        new("Tip a Coffee on Ko-fi ☕", () => answer(SupportAnswer.Tip)),
        new("Ask Me in 2 Weeks", () => answer(SupportAnswer.Snooze)),
        new("Don't Ask Again", () => answer(SupportAnswer.Never))
    ];

    internal static FrameworkElement Feedback(KitApp app, Action<FeedbackAnswer> answer, int? days = null)
    {
        var words = V(4, Text($"{app.Name} is actively developed", PDFont.Title, wrap: true).Heading(1),
            Text("Found a bug, or missing a feature? Tell me. Reports are very welcome, and fixes and new features usually ship fast.",
                PDFont.Meta, PDColor.SecondaryInk, wrap: true),
            days is >= 0 and <= 14 ? Text(days switch
            {
                0 => "Latest update: today", 1 => "Latest update: yesterday", _ => $"Latest update: {days} days ago"
            }, PDFont.Caption, PDColor.SecondaryInk) : null);
        return Surface(V(10, Fill(words, left: AppIcon(36).Margin(0, 0, 12)),
            Pair(new PDButton("Report a Bug", () => answer(FeedbackAnswer.ReportBug), "Open a bug report",
                    PDButtonKind.Filled, small: true, glyph: "\uEBE8"),
                new PDButton("Request a Feature", () => answer(FeedbackAnswer.RequestFeature), "Open a feature request",
                    PDButtonKind.Filled, small: true, glyph: "\uEA80")),
            Pair(new PDButton("Not Now", () => answer(FeedbackAnswer.NotNow), "Dismiss this feedback card", small: true),
                new PDButton("Don't Ask Again", () => answer(FeedbackAnswer.Never), "Turn off feedback prompts", small: true)),
            Text(app.FeedbackEndpoint is null ? "Opens GitHub in your browser. A GitHub account is needed."
                : "No GitHub account needed. Your report becomes a public GitHub issue.", PDFont.Caption, PDColor.SecondaryInk, wrap: true)));
    }

    internal static FrameworkElement Support(KitApp app, SupportReceipt receipt, Action<SupportAnswer> answer, DateTimeOffset date)
    {
        var icon = AppIcon(24);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var paper = V(4, icon,
            Center(Said($"{app.Name.ToUpperInvariant()} ★ RECEIPT", PDFont.Code with { Weight = FontWeights.Bold }, PaperInk, wrap: true)).Heading(1),
            Center(Text(SupportReceipt.Date(date), PDFont.Code, PaperMuted, wrap: true)).Margin(0, 0, 0, 5));
        foreach (var (label, value) in receipt.Lines) paper.Children.Add(ReceiptRow(label, value));
        paper.Children.Add(Hairline().Color(Border.BackgroundProperty, PaperMuted).Margin(0, 2, 0, 2));
        paper.Children.Add(ReceiptRow("TIP?", "☕ optional", tip: true));
        paper.Children.Add(Center(Said(KeepLastTogether(receipt.Headline), PDFont.BodyStrong, PaperInk, wrap: true)).Margin(0, 6));
        paper.Children.Add(Center(Said(receipt.Pitch, PDFont.Meta, PaperMuted, wrap: true)));
        paper.Children.Add(Barcode());

        var slot = new Border { Height = 9, CornerRadius = new CornerRadius(5) };
        Panel.SetZIndex(slot, 1);
        var ticket = V(0, slot, V(0, Box(paper, PaperFill, 0, 14, 12), TornEdge()).Margin(8, -2, 8));
        var tip = new PDButton("Tip a coffee ☕", () => answer(SupportAnswer.Tip), "Open Ko-fi in your browser", PDButtonKind.Filled);
        var surface = Surface(V(6, ticket, tip,
            Pair(new PDButton("Ask me in 2 weeks", () => answer(SupportAnswer.Snooze), "Remind me in two weeks", small: true),
                new PDButton("Nope, don't ask again", () => answer(SupportAnswer.Never), "Turn off support prompts", small: true)),
            Center(Said(receipt.QuietNote, PDFont.Caption, PDColor.SecondaryInk, wrap: true)).Margin(0, 3)));

        void Paint()
        {
            var contrast = PDLook.HighContrast;
            ticket.Resources[PaperFill] = contrast ? SystemColors.WindowBrush : Brush(Paper);
            ticket.Resources[PaperInk] = contrast ? SystemColors.WindowTextBrush : Brush(Ink);
            ticket.Resources[PaperMuted] = contrast ? SystemColors.WindowTextBrush : Brush(Muted);
            slot.Background = contrast ? SystemColors.WindowTextBrush : Brush(SlotInk);
            tip.Resources[PDColor.Accent] = contrast ? SystemColors.HighlightBrush : Brush(Kofi.Fill);
            tip.Resources[PDColor.AccentHover] = contrast ? SystemColors.HighlightBrush : Brush(Kofi.Hover);
            tip.Resources[PDColor.OnAccent] = contrast ? SystemColors.HighlightTextBrush : Brush(Kofi.Words);
        }
        Paint();
        surface.Loaded += (_, _) => { Paint(); PDLook.Changed += Paint; };
        surface.Unloaded += (_, _) => PDLook.Changed -= Paint;
        return surface;
    }

    internal static Border SupportThanks(double height = 0)
    {
        var content = V(6, Icon("\uEB52", 30, PDColor.Accent),
            Center(Text("Thank you!", PDFont.Headline)),
            Center(Text("Opening Ko-fi…", PDFont.Meta, PDColor.SecondaryInk)));
        content.VerticalAlignment = VerticalAlignment.Center;
        var surface = Surface(content);
        surface.MinHeight = height;
        return surface;
    }

    /// <summary>An emoji at the end stays on the line of the word before it.</summary>
    internal static string KeepLastTogether(string text) => Regex.Replace(text, @" (?=[^\p{L}\p{N}\s]+$)", "\u00A0");

    private static DockPanel ReceiptRow(string label, string value, bool tip = false)
    {
        var font = tip ? PDFont.Code with { Weight = FontWeights.Bold } : PDFont.Code;
        var name = Said(label, font, PaperInk, wrap: true);
        var amount = Said(value, font, PaperInk, wrap: true).Margin(5);
        amount.MaxWidth = 132;
        amount.TextAlignment = TextAlignment.Right;
        // The number first, then the label, then the dots: each takes what the one before leaves.
        var row = new DockPanel();
        DockPanel.SetDock(amount, Dock.Right);
        DockPanel.SetDock(name, Dock.Left);
        row.Children.Add(amount);
        row.Children.Add(name);
        row.Children.Add(tip ? new Border() : new Line
        {
            X2 = 1, Stretch = Stretch.Fill, StrokeThickness = 1, StrokeDashArray = new DoubleCollection([1, 3]),
            VerticalAlignment = VerticalAlignment.Bottom
        }.Color(Shape.StrokeProperty, PaperMuted).Margin(5, 0, 0, 3));
        return row;
    }

    private static Path TornEdge()
    {
        const int teeth = 24;
        var edge = new StreamGeometry();
        using (var figure = edge.Open())
        {
            figure.BeginFigure(new Point(0, 0), isFilled: true, isClosed: true);
            for (int tooth = 0; tooth < teeth; tooth++)
            {
                figure.LineTo(new Point(tooth + 0.5, 1), true, false);
                figure.LineTo(new Point(tooth + 1, 0), true, false);
            }
        }
        return new Path { Data = edge, Height = 8, Stretch = Stretch.Fill }.Color(Shape.FillProperty, PaperFill);
    }

    private static Path Barcode()
    {
        var bars = new GeometryGroup();
        ReadOnlySpan<int> pattern = [2, 1, 1, 3, 2, 1, 3, 1, 1, 2, 1, 1, 2, 3, 1, 2];
        for (int i = 0, x = 0; i < 72; i++)
        {
            var width = pattern[i % pattern.Length];
            if (i % 2 == 0) bars.Children.Add(new RectangleGeometry(new Rect(x, 0, width, 1)));
            x += width + 1;
        }
        return new Path { Data = bars, Height = 22, Stretch = Stretch.Fill }.Color(Shape.FillProperty, PaperInk).Margin(22, 6, 22);
    }

    private static SolidColorBrush Brush(uint rgb) => new(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    private static TextBlock Center(TextBlock text)
    {
        text.TextAlignment = TextAlignment.Center;
        return text;
    }

    private static Border Surface(UIElement content)
    {
        var border = Box(content, PDColor.Window, PDRadius.Window, 16, 16, PDColor.Stroke);
        border.Width = Width;
        return border;
    }

    private static FrameworkElement AppIcon(double size) => PDLook.AppIcon is { } icon
        ? new DecorativeImage { Source = icon, Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }.Smooth()
        : new PDSign(PDRole.News, new PDIcon(PDGlyph.Info), size);

    private sealed class DecorativeImage : Image
    {
        protected override AutomationPeer? OnCreateAutomationPeer() => null;
    }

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

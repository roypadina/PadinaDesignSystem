using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PadinaDesign;
using static PadinaDesign.PD;

namespace PadinaKit;

internal sealed class NoticeCard
{
    private readonly NoticeEntry entry;
    private readonly NoticeHistoryApp app;
    private readonly NoticeHistoryList list;
    private readonly NoticeLive live;
    private readonly NoticeButton[] buttons;
    private readonly Dictionary<(string? Id, bool More), PDButton> controls = [];
    private NoticeTimeline? timeline;
    private TextBlock? message, reason;

    internal NoticeCard(NoticeEntry entry, NoticeHistoryApp app, NoticeHistoryList list, bool open, bool selected)
    {
        (this.entry, this.app, this.list) = (entry, app, list);
        live = NoticeViewRules.ReadLive(app.Live, entry);
        buttons = live.Buttons?.ToArray() ?? [];
        var outcome = entry.Outcome(live.Showing);
        var role = outcome.Kind switch
        {
            NoticeOutcomeKind.Showing => PDRole.Turn,
            NoticeOutcomeKind.Snoozed => PDRole.Waiting,
            NoticeOutcomeKind.Missed when live.HasAction => PDRole.Turn,
            NoticeOutcomeKind.Failed => PDRole.Fix,
            NoticeOutcomeKind.Handled => PDRole.Done,
            _ => PDRole.Quiet
        };
        Spoken = entry.Spoken(live.Showing, app.Words);
        var status = NoticeWords.Pill(outcome, entry.OutcomeStep, app.Words);
        var at = entry.LastShown ?? entry.Steps.FirstOrDefault()?.At;
        (PDIcon icon, PDMark mark) sign;
        try { sign = app.Icon(entry.Kind); }
        catch (Exception) { sign = (PDGlyph.Bell, PDMark.Circle); }
        var tileRole = outcome.Kind is NoticeOutcomeKind.Missed or NoticeOutcomeKind.Showing ||
            outcome.Kind == NoticeOutcomeKind.Failed && !live.CurrentFailure ? PDRole.Quiet : role;
        var pill = open ? null : new PDPill(status, NoticeTimeline.Glyph(entry.OutcomeStep), role,
            outcome.Kind == NoticeOutcomeKind.Failed && live.CurrentFailure);
        if (pill?.Child is PDStack pillLine && pillLine.Children[^1] is TextBlock pillWords)
            pillWords.TextWrapping = TextWrapping.Wrap;
        Row = new PDRow(sign.mark == PDMark.Circle ? new PDSign(tileRole, sign.icon) : new PDSign(sign.mark, sign.icon),
            entry.Title, when: at is { } shown ? NoticeWords.Time(shown) : "",
            line: entry.Place.Length == 0 ? null : Said(entry.Place, PDFont.Meta, PDColor.SecondaryInk, wrap: true),
            status: pill is null ? null : [pill],
            details: open ? Details(outcome.Kind) : null, titleLines: 3)
        {
            Toggle = () => list.Toggle(entry.Id),
            Selected = selected
        }.Named(Spoken);
    }

    internal PDRow Row { get; }
    internal string Spoken { get; }

    private UIElement Details(NoticeOutcomeKind outcome)
    {
        if (entry.Text is { } text)
        {
            var right = NoticeWords.IsRightToLeft(text);
            var lines = right ? "\u200F" + text.ReplaceLineEndings("\n").Replace("\n", "\n\u200F", StringComparison.Ordinal) : text;
            message = Text(lines, PDFont.Body, wrap: true).Named(text);
            message.FlowDirection = right ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        }
        if (live.Why is { } explanation)
            reason = Said(explanation, PDFont.Meta, PDColor.SecondaryInk, wrap: true);
        var why = reason is null ? null : Fill(reason, left: Icon(PDGlyph.Info, 12, PDColor.SecondaryInk).Margin(0, 2, 6));
        var actions = Buttons(outcome);
        var hasSteps = entry.Steps.Count > 0;
        return new PDDetails
        {
            Child = V(9, message, actions, why, hasSteps && (actions is not null || why is not null) ? Hairline() : null,
                hasSteps ? timeline = new NoticeTimeline(entry, app.Words) : null)
        };
    }

    private PDFlow? Buttons(NoticeOutcomeKind outcome)
    {
        if (buttons.Length == 0) return null;
        var flow = new PDFlow(6);
        var prominent = outcome is NoticeOutcomeKind.Handled or NoticeOutcomeKind.Quiet ? null :
            buttons.Take(3).FirstOrDefault(button => button.Enabled && button.Prominent);
        foreach (var button in buttons.Take(3))
        {
            var kind = ReferenceEquals(prominent, button) ? PDButtonKind.Filled : PDButtonKind.Quiet;
            PDButton? control = null;
            void Click()
            {
                if (button.Menu is null) list.Invoke(entry.Id, button);
                else list.OpenMenu(control!, MenuItems(button, all: true), PlacementMode.Bottom);
            }
            control = new PDButton(button.Title, Click, string.IsNullOrEmpty(button.Tip) ? button.Title : button.Tip, kind, glyph: button.Glyph, menu: button.Menu is not null)
            {
                Height = double.NaN, MinHeight = 32,
                IsEnabled = button.Enabled && (button.Menu?.Count > 0 || button.Run is not null)
            };
            var label = control.Content as TextBlock ??
                (control.Content as PDStack)?.Children.OfType<TextBlock>().FirstOrDefault(words => words.Text == button.Title);
            if (label is not null) label.TextWrapping = TextWrapping.Wrap;
            controls.TryAdd((button.Id, false), control);
            flow.Children.Add(control);
        }
        if (buttons.Length > 3)
        {
            PDButton? more = null;
            more = PDButton.OnlyIcon(PDGlyph.More, "More actions", () =>
                list.OpenMenu(more!, buttons.Skip(3).Select(button => MenuButton(button, all: true)), PlacementMode.Bottom));
            controls[(null, true)] = more;
            flow.Children.Add(more);
        }
        return flow;
    }

    internal bool Context(PlacementMode placement)
    {
        var entries = buttons.Where(button => button.Enabled &&
            (button.Menu?.Any(item => item.Enabled) ?? button.Run is not null)).Select(button => MenuButton(button, all: false));
        return list.OpenMenu(Row, entries, placement);
    }

    private PDMenuEntry MenuButton(NoticeButton button, bool all) => new(button.Title,
        button.Menu is null ? () => list.Invoke(entry.Id, button) : null, Glyph: button.Glyph,
        Enabled: button.Enabled && (button.Menu?.Count > 0 || button.Run is not null),
        Items: button.Menu is null ? null : MenuItems(button, all));

    private PDMenuEntry[] MenuItems(NoticeButton button, bool all) => button.Menu!
        .Where(item => all || item.Enabled)
        .Select(item => new PDMenuEntry(item.Title, () => list.Invoke(entry.Id, button, item), Glyph: item.Glyph, Enabled: item.Enabled))
        .ToArray();

    internal (string? Id, bool More)? FocusedButton() => controls
        .Where(pair => pair.Value.IsKeyboardFocusWithin).Select(pair => ((string?, bool)?)pair.Key).FirstOrDefault();

    internal bool FocusButton((string? Id, bool More) key) => controls.TryGetValue(key, out var button) && button.Focus();

    internal List<AutomationPeer> Children()
    {
        var peers = new List<AutomationPeer>();
        if (message is not null) peers.Add(UIElementAutomationPeer.CreatePeerForElement(message));
        peers.AddRange(controls.Values.Select(UIElementAutomationPeer.CreatePeerForElement));
        if (reason is not null) peers.Add(UIElementAutomationPeer.CreatePeerForElement(reason));
        if (timeline is not null) peers.AddRange(timeline.StepPeers());
        return peers;
    }
}

using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using PadinaDesign;
using static PadinaDesign.PD;

namespace PadinaKit;

/// <summary>Every step, oldest first. An app can also use this in its own list.</summary>
public sealed class NoticeTimeline : StackPanel
{
    public NoticeTimeline(NoticeEntry entry, Func<NoticeStep, string?>? words = null)
    {
        var day = NoticeViewRules.Day(entry.LastShown ?? entry.Steps.FirstOrDefault()?.At ?? DateTimeOffset.MinValue);
        var times = entry.Steps.Select(step =>
        {
            var local = TimeZoneInfo.ConvertTime(step.At, TimeZoneInfo.Local);
            var prefix = local.Date == day ? "" : local.ToString("ddd", CultureInfo.CurrentCulture) + " ";
            return prefix + NoticeWords.Time(step.At);
        }).ToArray();
        var width = times.Any(time => time.Length > 8) ? 88 : 61;
        for (var i = 0; i < times.Length; i++)
            Children.Add(new StepLine(entry.Steps[i], times[i], width, i == times.Length - 1, words));
    }

    internal IEnumerable<AutomationPeer> StepPeers() =>
        Children.OfType<StepLine>().Select(line => UIElementAutomationPeer.CreatePeerForElement(line));

    internal static string Glyph(NoticeStep? step) => step?.Who switch
    {
        NoticeWho.You => PDGlyph.Person,
        NoticeWho.Agent => PDGlyph.Sparkles,
        NoticeWho.Rule => PDGlyph.Gears,
        NoticeWho.Phone => PDGlyph.Phone,
        NoticeWho.Elsewhere => PDGlyph.Globe,
        _ => step?.What switch
        {
            NoticeWhat.Closed or NoticeWhat.TimedOut or NoticeWhat.Interrupted => PDGlyph.Clock,
            NoticeWhat.NotShown => PDGlyph.BellOff,
            NoticeWhat.Joined => PDGlyph.Add,
            NoticeWhat.RunStarted or NoticeWhat.RunFailed => PDGlyph.Gears,
            NoticeWhat.Snoozed => PDGlyph.Moon,
            _ => PDGlyph.Bell
        }
    };

    private sealed class StepLine : Border
    {
        private readonly string name;

        internal StepLine(NoticeStep step, string time, double timeWidth, bool last, Func<NoticeStep, string?>? words)
        {
            var sentence = NoticeWords.Sentence(step, words);
            name = time + ". " + sentence;
            var bad = step.What is NoticeWhat.RunFailed or NoticeWhat.PhoneFailed;
            var you = step.Who == NoticeWho.You;
            var ink = bad ? PDColor.RoleInk(PDRole.Fix) : you ? PDColor.Accent : PDColor.SecondaryInk;
            var fill = bad ? PDColor.RolePill(PDRole.Fix) : you ? PDColor.AccentPale : PDColor.Surface;
            var clock = Text(time, PDFont.Meta, PDColor.SecondaryInk).Margin(0, 2, 8);
            Typography.SetNumeralAlignment(clock, FontNumeralAlignment.Tabular);
            (clock.Width, clock.TextAlignment, clock.VerticalAlignment) = (timeWidth, TextAlignment.Right, VerticalAlignment.Top);
            var circle = Box(Icon(bad ? PDGlyph.Important : Glyph(step), 11, ink), fill, 11);
            (circle.Width, circle.Height) = (22, 22);
            if (!bad && !you)
            {
                circle.BorderThickness = new(1);
                circle.Color(BorderBrushProperty, PDColor.Stroke);
            }
            var rail = Fill(new Border { Width = 1, HorizontalAlignment = HorizontalAlignment.Center,
                Visibility = last ? Visibility.Collapsed : Visibility.Visible }.Color(BackgroundProperty, PDColor.Stroke),
                top: circle).Margin(0, 0, 9);
            Child = Fill(Fill(Said(sentence, last ? PDFont.BodyStrong : PDFont.Body, bad ? ink : PDColor.Ink, wrap: true)
                .Margin(0, 2, 0, last ? 0 : 8), left: rail), left: clock);
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(StepLine line) : FrameworkElementAutomationPeer(line)
        {
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
            protected override string GetNameCore() => line.name;
            protected override List<AutomationPeer>? GetChildrenCore() => null;
        }
    }
}

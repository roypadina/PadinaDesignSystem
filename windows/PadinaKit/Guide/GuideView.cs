using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PadinaDesign;
using static PadinaDesign.PD;

namespace PadinaKit;

internal sealed record GuideLabel(string? Badge, string? Changed = null);

internal sealed class GuideView : Grid
{
    // 40 more than on the Mac: the words are 14 pt here, and the longest text the rules allow must fit without scrolling.
    internal const double PageWidth = 560, PageHeight = 560;
    private const double PictureHeight = 250;
    private readonly IReadOnlyList<GuidePage> pages;
    private readonly GuideLabel[] labels;
    private readonly string appName;
    private readonly bool isNews;
    private readonly GuideSummary? summary;
    private readonly Border frame;
    private readonly Action releaseNotes;
    private readonly Action<string> showInGuide;
    private readonly Grid stage = new() { ClipToBounds = true };
    private readonly Grid words = new() { ClipToBounds = true };
    private readonly PDButton back;
    private readonly PDButton next;
    private readonly PDButton[] dots;
    private TextBlock? heading;

    internal GuideView(string appName, IReadOnlyList<GuidePage> pages, GuideLabel[] labels, int index, bool isNews,
        Action releaseNotes, Action<string> showInGuide, GuideSummary? summary = null)
    {
        (this.appName, this.pages, this.labels, this.isNews, this.releaseNotes, this.showInGuide) =
            (appName, pages, labels, isNews, releaseNotes, showInGuide);
        this.summary = summary;
        Height = PageHeight;
        SetResourceReference(BackgroundProperty, PDColor.Window);
        UseLayoutRounding = true;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        frame = new Border
        {
            Height = PictureHeight, CornerRadius = new CornerRadius(PDRadius.Group), BorderThickness = new Thickness(1),
            Margin = new Thickness(24, 24, 24, 0), Child = stage,
        }.Color(Border.BackgroundProperty, PDColor.Hero).Color(Border.BorderBrushProperty, PDColor.Stroke);
        stage.SizeChanged += (_, _) => stage.Clip = new RectangleGeometry(new Rect(stage.RenderSize),
            PDRadius.Group - 1, PDRadius.Group - 1);
        Children.Add(frame);

        words.Margin = new Thickness(24, 20, 24, 6);
        SetRow(words, 1);
        Children.Add(words);

        var skip = new PDButton("Skip", () => CloseRequested?.Invoke(),
            $"Close (Esc); the {appName} Guide stays in the app's menus");
        back = new PDButton("Back", () => GoTo(Index - 1), "Previous page (←)");
        next = new PDButton("Next", Advance, "Next page (→ or Enter)", PDButtonKind.Filled).Default();
        dots = PageCount == 1 ? [] : Enumerable.Range(0, PageCount).Select(MakeDot).ToArray();

        var footer = new Grid { Margin = new Thickness(24, 0, 24, 24) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition());
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var indicators = new PDFlow(0, dots);
        indicators.HorizontalAlignment = HorizontalAlignment.Center;
        indicators.VerticalAlignment = VerticalAlignment.Center;
        var actions = H(8, PageCount > 1 ? back : null, next);
        SetColumn(indicators, 1);
        SetColumn(actions, 2);
        footer.Children.Add(skip);
        footer.Children.Add(indicators);
        footer.Children.Add(actions);
        SetRow(footer, 2);
        Children.Add(footer);

        Draw(index, animate: false);
        Loaded += (_, _) => Announce();
    }

    internal event Action? CloseRequested;
    internal int Index { get; private set; }
    private int SummaryCount => summary is null ? 0 : 1;
    private int PageCount => pages.Count + SummaryCount;
    internal bool IsLast => Index == PageCount - 1;
    internal void FocusNext() => next.Focus();

    private void Advance()
    {
        if (IsLast) CloseRequested?.Invoke();
        else GoTo(Index + 1);
    }

    internal void GoTo(int index)
    {
        index = Math.Clamp(index, 0, PageCount - 1);
        if (index != Index) Draw(index, animate: IsLoaded && !PDLook.Still);
    }

    private void Draw(int index, bool animate)
    {
        var forward = index >= Index;
        Index = index;
        var wordsHadFocus = words.IsKeyboardFocusWithin;
        var at = index - SummaryCount;
        string? badge = null;
        FrameworkElement copy;
        if (at < 0)
        {
            frame.Visibility = Visibility.Collapsed;
            stage.Children.Clear();
            copy = MakeSummary(summary!, out heading);
        }
        else
        {
            frame.Visibility = Visibility.Visible;
            var page = pages[at];
            var label = labels[at];
            badge = label.Badge;
            Replace(stage, new GuidePicture(page.Picture, page.Art()), animate, forward);
            copy = MakeCopy(page, label, out heading);
        }
        AutomationProperties.SetLiveSetting(heading, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(heading,
            $"Page {index + 1} of {PageCount}: {PageTitle(index)}." + (badge is null ? "" : $" {badge}."));
        Replace(words, new PDScroll(copy), animate, forward);

        for (var i = 0; i < dots.Length; i++)
        {
            var current = i == index;
            var marked = !isNews && i >= SummaryCount && labels[i - SummaryCount].Badge is not null;
            dots[i].Content = Dot(current, marked);
            dots[i].Width = current ? 35 : 24;  // the long dot is 11 wider: the gaps stay even
            AutomationProperties.SetItemStatus(dots[i], current ? "Current page" : marked ? labels[i - SummaryCount].Badge! : "");
        }
        if (wordsHadFocus || (index == 0 && back.IsKeyboardFocused)) FocusNext();
        back.IsEnabled = index > 0;
        next.Label(IsLast ? "Done" : "Next");
        var tip = IsLast ? "Close (Enter)" : "Next page (→ or Enter)";
        next.Tip(tip);
        AutomationProperties.SetHelpText(next, tip);
        if (IsLoaded) Announce();
    }

    private void Announce()
    {
        var current = heading!;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (IsLoaded && heading == current)
                UIElementAutomationPeer.CreatePeerForElement(current)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        });
    }

    private string PageTitle(int index) => index < SummaryCount ? summary!.Title : pages[index - SummaryCount].Title;

    private FrameworkElement MakeSummary(GuideSummary page, out TextBlock title)
    {
        title = Text(page.Title, PDFont.Page, wrap: true).Heading(1);
        return V(12, title, ReleaseNotesView.Sections(page.Releases),
            Link("All Release Notes", releaseNotes, "Every change, fixes too, in the release notes"));
    }

    private FrameworkElement MakeCopy(GuidePage page, GuideLabel label, out TextBlock title)
    {
        title = Said(page.Title, PDFont.Page, wrap: true);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        FrameworkElement headline = title;
        if (!isNews && label.Badge is { } capsule)
        {
            var mark = new PDCapsule
            {
                Child = Text(capsule, PDFont.SmallStrong, PDColor.Accent),
                Padding = new Thickness(6, 1, 6, 1), VerticalAlignment = VerticalAlignment.Center,
                BorderThickness = new Thickness(1)
            }.Color(Border.BorderBrushProperty, PDColor.Accent);
            var rtl = title.FlowDirection == FlowDirection.RightToLeft;
            headline = rtl ? Fill(title, left: mark.Margin(0, 0, 8)) : Fill(title, right: mark.Margin(8));
        }

        return V(6, isNews && label.Badge is { } badge ? Text(badge, PDFont.BodyStrong, PDColor.Accent) : null,
            headline, label.Changed is { } change ? Said(change, PDFont.Body, wrap: true) : null,
            Said(page.Text, PDFont.Body, PDColor.SecondaryInk, wrap: true),
            isNews ? H(16,
                page.ShowInGuide is { } id ? Link("Show in Guide", () => showInGuide(id),
                    $"Open the {appName} Guide at the page about this") : null,
                Link("All Release Notes", releaseNotes, "Every change, fixes too, in the release notes")) : null);
    }

    private static PDButton Link(string text, Action click, string tip)
    {
        var link = new PDButton(text, click, tip, PDButtonKind.Plain) { Padding = new Thickness(0), Cursor = Cursors.Hand };
        return link.Color(Control.ForegroundProperty, PDColor.Accent);
    }

    private PDButton MakeDot(int index)
    {
        var dot = new PDButton("", () => GoTo(index), $"Go to page {index + 1}: {PageTitle(index)}", PDButtonKind.Plain)
        {
            Width = 24, Height = 24, Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        AutomationProperties.SetName(dot, $"Page {index + 1} of {PageCount}");
        return dot;
    }

    private static FrameworkElement Dot(bool current, bool marked)
    {
        var dot = new PDCapsule
        {
            Width = current ? 18 : 7, Height = 7,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        }.Color(Border.BackgroundProperty, current ? PDColor.Accent : PDColor.SecondaryInk);
        if (!marked || current) return dot;
        return new PDCapsule
        {
            Width = 13, Height = 13, BorderThickness = new Thickness(1.5), Child = dot,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        }.Color(Border.BorderBrushProperty, PDColor.Accent);
    }

    private static void Replace(Grid slot, FrameworkElement page, bool animate, bool forward)
    {
        var previous = slot.Children.Count > 0 ? (FrameworkElement)slot.Children[^1] : null;
        slot.Children.Clear();
        if (animate && previous is not null)
        {
            var slide = PDLook.Motion;
            var duration = TimeSpan.FromSeconds(slide ? 0.32 : 0.2);
            var distance = slide ? (forward ? 1 : -1) * slot.ActualWidth : 0;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

            // Paint the departing page without leaving its controls in the tab order or UI Automation tree.
            previous.BeginAnimation(OpacityProperty, null);
            previous.RenderTransform = Transform.Identity;
            var departing = new Border
            {
                Background = new VisualBrush(previous) { AutoLayoutContent = false },
                IsHitTestVisible = false,
            };
            slot.Children.Add(departing);
            Animate(departing, 1, 0, 0, -distance).Completed += (_, _) => slot.Children.Remove(departing);
            Animate(page, 0, 1, distance, 0);

            AnimationClock Animate(FrameworkElement face, double from, double to, double start, double end)
            {
                var fade = new DoubleAnimation(from, to, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
                var clock = fade.CreateClock();
                face.ApplyAnimationClock(OpacityProperty, clock);
                if (slide)
                {
                    var transform = new TranslateTransform();
                    face.RenderTransform = transform;
                    transform.BeginAnimation(TranslateTransform.XProperty,
                        new DoubleAnimation(start, end, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
                }
                return clock;
            }
        }
        slot.Children.Add(page);
    }

    private sealed class GuidePicture : Border
    {
        internal GuidePicture(string description, FrameworkElement content)
        {
            Child = content;
            IsHitTestVisible = false;
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.None);
            KeyboardNavigation.SetControlTabNavigation(this, KeyboardNavigationMode.None);
            KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.None);
            AutomationProperties.SetName(this, description);
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new PicturePeer(this);

        private sealed class PicturePeer(GuidePicture owner) : FrameworkElementAutomationPeer(owner)
        {
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
            protected override List<AutomationPeer>? GetChildrenCore() => null;
        }
    }
}

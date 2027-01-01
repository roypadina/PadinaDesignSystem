using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PadinaDesign;

/// <summary>Glyphs of Segoe Fluent Icons the parts and apps use, by what they mean. Any other glyph works too.</summary>
public static class PDGlyph
{
    public const string Gear = "\uE713", Bell = "\uEA8F", BellOff = "\uE7ED", Globe = "\uE774", Info = "\uE946", Check = "\uE73E", Close = "\uE711", Warning = "\uE7BA", Copy = "\uE8C8",
        Send = "\uE724", Search = "\uE721", More = "\uE712", Refresh = "\uE72C", Down = "\uE70D", Up = "\uE70E", Right = "\uE76C", Add = "\uE710", Remove = "\uE738", Folder = "\uE8B7", Picture = "\uE8B9",
        File = "\uE8A5", Link = "\uE71B", Open = "\uE8A7", Download = "\uE896", Clipboard = "\uE77F", Clock = "\uE823", Filter = "\uE71C", People = "\uE716", Person = "\uE77B", Chat = "\uE8BD",
        Keyboard = "\uE765", Shield = "\uEA18", Undo = "\uE7A7", Power = "\uE7E8", Pause = "\uE769", Edit = "\uE70F", Delete = "\uE74D", Offline = "\uF384", Inbox = "\uE715", Text = "\uE8D2", Important = "\uE8C9",
        Sparkles = "\uEA21", Gears = "\uE9F5", Phone = "\uE8EA", Moon = "\uE708", History = "\uE81C";
}

/// <summary>Building blocks. <c>using static PadinaDesign.PD;</c> makes a screen read like its picture.</summary>
public static class PD
{
    /// <summary>At 125% a line's width is rounded to whole pixels, often down: without this its last letter loses its edge.</summary>
    internal static readonly Thickness Spare = new(0, 0, 1, 0);

    /// <summary>The space over an icon beside small words: the middle of the letters is about 1 lower than the middle of their line.</summary>
    internal const double Lower = 2;

    /// <summary>Words in one of the look's fonts and colours. One line that ends in "…", or as many lines as needed with <paramref name="wrap"/>.</summary>
    public static TextBlock Text(string text, PDFont font, string color = PDColor.Ink, bool wrap = false, int lines = 0)
    {
        var t = new PDLinedText(lines > 1 ? font.Size * 1.36 : 0)
        {
            FontFamily = font.Family, FontSize = font.Size, FontWeight = font.Weight, VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = wrap || lines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        if (lines > 1) t.MaxHeight = Math.Ceiling(font.Size * 1.36) * (lines + 0.4);
        else if (!wrap) t.Padding = Spare;
        t.SetResourceReference(TextBlock.ForegroundProperty, color);
        PDEmoji.Fill(t, text);
        return t;
    }

    /// <summary>Words inside a control, in the control's own font and colour. An emoji's size needs <paramref name="size"/>, the font size there.</summary>
    internal static TextBlock Inside(string text, double size)
    {
        var t = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        if (PDEmoji.Split(text).Any(part => part.Emoji)) t.FontSize = size;
        PDEmoji.Fill(t, text);
        return t;
    }

    /// <summary>The app's own explaining words, with `code` between backticks drawn as code. Not for words from outside: those keep their backticks with <see cref="Text"/>.</summary>
    public static TextBlock Marked(string text, PDFont font, string color = PDColor.Ink, bool wrap = false, int lines = 0)
    {
        var t = Text("", font, color, wrap, lines);
        Mark(t, text);
        return t;
    }

    internal static void Mark(TextBlock t, string text)
    {
        if (!CodeMarks.IsMatch(text))
        {
            t.ClearValue(AutomationProperties.NameProperty);
            PDEmoji.Fill(t, text);
            return;
        }
        t.Inlines.Clear();
        var at = 0;
        foreach (Match code in CodeMarks.Matches(text))
        {
            Plain(text[at..code.Index]);
            // With a hyphen that does not break: "-p" stays whole. The screen reader gets the plain one below.
            t.Inlines.Add(new Run(code.Groups[1].Value.Replace('-', '\u2011')) { FontFamily = PDFont.MonoFamily, FontSize = Math.Round(t.FontSize * PDFont.Code.Size / PDFont.Body.Size, 1), FlowDirection = FlowDirection.LeftToRight });
            at = code.Index + code.Length;
        }
        Plain(text[at..]);
        AutomationProperties.SetName(t, Unmarked(text));

        void Plain(string words)
        {
            if (words.Length > 0) t.Inlines.AddRange(PDEmoji.Inlines(t, words) ?? [new Run(words)]);
        }
    }

    /// <summary>For a screen reader: the same words without the backticks.</summary>
    internal static string Unmarked(string text) => CodeMarks.Replace(text, "$1");
    private static readonly Regex CodeMarks = new("(?<!`)`(?!`)([^`\n]+)`(?!`)", RegexOptions.Compiled);


    /// <summary>Words that came from outside, in their own direction: Hebrew and Arabic start at the right.</summary>
    public static TextBlock Said(string text, PDFont font, string color = PDColor.Ink, bool wrap = false, int lines = 0)
    {
        var t = Text(text, font, color, wrap, lines);
        t.FlowDirection = Direction(text);
        return t;
    }

    /// <summary>By the first letter that has a direction.</summary>
    public static FlowDirection Direction(string? text)
    {
        foreach (var c in text ?? "")
        {
            if (c is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFC') return FlowDirection.RightToLeft;
            if (char.IsLetter(c)) return FlowDirection.LeftToRight;
        }
        return FlowDirection.LeftToRight;
    }

    public static TextBlock Icon(string glyph, double size, string color = PDColor.Ink)
    {
        var t = new PDGlyphText { Text = glyph, FontFamily = PDFont.IconFamily, FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        t.SetResourceReference(TextBlock.ForegroundProperty, color);
        return t;
    }

    public static PDStack V(double gap, params UIElement?[] children) => new PDStack(gap, children);
    public static PDStack H(double gap, params UIElement?[] children) => new PDStack(gap, children) { Orientation = Orientation.Horizontal };

    /// <summary><paramref name="fill"/> takes the room the others leave, at the left and right (or, with <see cref="Dock"/>, above and below).</summary>
    public static DockPanel Fill(UIElement fill, UIElement? left = null, UIElement? right = null, UIElement? top = null, UIElement? bottom = null)
    {
        var p = new DockPanel();
        foreach (var (e, d) in new[] { (top, Dock.Top), (bottom, Dock.Bottom), (left, Dock.Left), (right, Dock.Right) })
        {
            if (e is null) continue;
            DockPanel.SetDock(e, d);
            p.Children.Add(e);
        }
        p.Children.Add(fill);
        return p;
    }

    /// <summary>One value is the left side only. The same on all sides: <c>e.Margin = new(20)</c>.</summary>
    public static T Margin<T>(this T e, double left, double top = 0, double right = 0, double bottom = 0) where T : FrameworkElement
    {
        e.Margin = new Thickness(left, top, right, bottom);
        return e;
    }

    /// <summary>For a large picture drawn small, such as the app's icon: without it the edges are jagged.</summary>
    public static T Smooth<T>(this T e) where T : FrameworkElement
    {
        RenderOptions.SetBitmapScalingMode(e, BitmapScalingMode.HighQuality);
        return e;
    }

    public static T Color<T>(this T e, DependencyProperty property, string key) where T : FrameworkElement
    {
        e.SetResourceReference(property, key);
        return e;
    }

    public static T Tip<T>(this T e, string tip) where T : FrameworkElement
    {
        if (tip.Length == 0) return e;
        e.ToolTip = tip;
        ToolTipService.SetInitialShowDelay(e, 500);
        return e;
    }

    /// <summary>The wheel scrolls the page behind it while <paramref name="when"/> says so: over a closed drop-down, or a list with nothing to scroll.</summary>
    internal static void PassWheelOn(this UIElement e, Func<bool> when) => e.PreviewMouseWheel += (_, turn) =>
    {
        if (turn.Handled || !when()) return;
        turn.Handled = true;
        (VisualTreeHelper.GetParent(e) as UIElement)?.RaiseEvent(new MouseWheelEventArgs(turn.MouseDevice, turn.Timestamp, turn.Delta) { RoutedEvent = UIElement.MouseWheelEvent });
    };

    internal static bool Scrolls(ListBox list) => list.Template?.FindName("PART_ScrollViewer", list) is ScrollViewer { ScrollableHeight: > 0 };

    /// <summary>What a screen reader calls it.</summary>
    public static T Named<T>(this T e, string name, string help = "") where T : FrameworkElement
    {
        AutomationProperties.SetName(e, name);
        if (help.Length > 0) AutomationProperties.SetHelpText(e, help);
        return e;
    }

    public static T Heading<T>(this T e, int level) where T : FrameworkElement
    {
        AutomationProperties.SetHeadingLevel(e, level == 1 ? AutomationHeadingLevel.Level1 : AutomationHeadingLevel.Level2);
        return e;
    }

    /// <summary>A rounded box on one of the look's colours.</summary>
    public static Border Box(UIElement? child, string background, double radius, double padX = 0, double padY = 0, string? stroke = null)
    {
        var b = new Border { Child = child, CornerRadius = new CornerRadius(radius), Padding = new Thickness(padX, padY, padX, padY) };
        b.SetResourceReference(Border.BackgroundProperty, background);
        if (stroke is not null)
        {
            b.BorderThickness = new Thickness(1);
            b.SetResourceReference(Border.BorderBrushProperty, stroke);
        }
        return b;
    }

    public static Border Hairline() => new Border { Height = 1, SnapsToDevicePixels = true }.Color(Border.BackgroundProperty, PDColor.Stroke);

    /// <summary>A line of small words with links' colour on the part in the middle, and so on: runs in one text.</summary>
    public static TextBlock Runs(PDFont font, params (string Text, string Color, bool Strong)[] runs)
    {
        var t = Text("", font, PDColor.SecondaryInk);
        foreach (var (text, color, strong) in runs)
        {
            var r = new Run(text) { FontWeight = strong ? FontWeights.SemiBold : font.Weight };
            r.SetResourceReference(TextElement.ForegroundProperty, color);
            t.Inlines.Add(r);
        }
        return t;
    }
}

/// <summary>An icon: screen readers skip it, the words beside it or the button's name say it.</summary>
internal sealed class PDGlyphText : TextBlock
{
    protected override System.Windows.Automation.Peers.AutomationPeer? OnCreateAutomationPeer() => null;
}

/// <summary>Children one after the other with a gap between them; hidden ones take no gap.</summary>
public sealed class PDStack : Panel
{
    public double Gap { get; }
    public Orientation Orientation { get; init; } = Orientation.Vertical;

    public PDStack(double gap, params UIElement?[] children)
    {
        Gap = gap;
        foreach (var c in children)
            if (c is not null) Children.Add(c);
    }

    private bool Down => Orientation == Orientation.Vertical;

    protected override Size MeasureOverride(Size room)
    {
        double along = 0, across = 0;
        foreach (UIElement c in InternalChildren)
        {
            if (c.Visibility == Visibility.Collapsed) continue;
            if (along > 0) along += Gap;
            c.Measure(Down ? new Size(room.Width, double.PositiveInfinity) : new Size(Math.Max(0, room.Width - along), room.Height));
            along += Down ? c.DesiredSize.Height : c.DesiredSize.Width;
            across = Math.Max(across, Down ? c.DesiredSize.Width : c.DesiredSize.Height);
        }
        return Down ? new Size(across, along) : new Size(along, across);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double at = 0;
        foreach (UIElement c in InternalChildren)
        {
            if (c.Visibility == Visibility.Collapsed) continue;
            var d = c.DesiredSize;
            c.Arrange(Down ? new Rect(0, at, size.Width, d.Height) : new Rect(at, 0, d.Width, size.Height));
            at += (Down ? d.Height : d.Width) + Gap;
        }
        return size;
    }
}

/// <summary>
/// Text for a set number of lines. WPF puts the "…" one line early when the next line misses the room by a fraction of a pixel, as it does at 125% with most heights:
/// here a line is a whole number of pixels at the scale it is drawn with.
/// </summary>
internal sealed class PDLinedText : TextBlock
{
    private readonly double _line;

    public PDLinedText(double line)
    {
        _line = line;
        if (line > 0) Loaded += (_, _) => Fit();
        Fit();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Fit();
    }

    private void Fit()
    {
        if (_line <= 0) return;
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
        LineHeight = Math.Ceiling(Math.Ceiling(_line) * scale - 0.001) / scale;
    }
}

/// <summary>A box with round ends, whatever its height.</summary>
public sealed class PDCapsule : Border
{
    protected override Size ArrangeOverride(Size size)
    {
        if (CornerRadius.TopLeft != size.Height / 2) CornerRadius = new CornerRadius(size.Height / 2);
        return base.ArrangeOverride(size);
    }
}

/// <summary>Left to right, on as many lines as they need; a lower part sits in the middle of its line.</summary>
public sealed class PDFlow : Panel
{
    private readonly double _gap;

    public PDFlow(double gap, params UIElement?[] children)
    {
        _gap = gap;
        foreach (var c in children)
            if (c is not null) Children.Add(c);
    }

    protected override Size MeasureOverride(Size room) => Lay(room.Width, true);

    protected override Size ArrangeOverride(Size size)
    {
        Lay(size.Width, false);
        return size;
    }

    private Size Lay(double width, bool measure)
    {
        double x = 0, y = 0, line = 0, widest = 0;
        var row = new List<(UIElement Child, double X)>();
        foreach (UIElement c in InternalChildren)
        {
            if (measure) c.Measure(new Size(width, double.PositiveInfinity));
            if (c.Visibility == Visibility.Collapsed) continue;
            var d = c.DesiredSize;
            if (x > 0 && x + d.Width > width + 0.5)
            {
                Place();
                (x, y, line) = (0, y + line + _gap, 0);
            }
            row.Add((c, x));
            widest = Math.Max(widest, x + d.Width);
            x += d.Width + _gap;
            line = Math.Max(line, d.Height);
        }
        Place();
        return new Size(Math.Min(widest, width), y + line);

        // Only a full line knows how high it is.
        void Place()
        {
            if (!measure)
                foreach (var (c, at) in row) c.Arrange(new Rect(at, y + (line - c.DesiredSize.Height) / 2, Math.Min(c.DesiredSize.Width, width), c.DesiredSize.Height));
            row.Clear();
        }
    }
}

/// <summary>The example words in an empty field.</summary>
public static class PDHint
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached("Text", typeof(string), typeof(PDHint), new PropertyMetadata(""));
    public static string GetText(DependencyObject o) => (string)o.GetValue(TextProperty);
    public static void SetText(DependencyObject o, string value) => o.SetValue(TextProperty, value);

    /// <summary>A password box tells nobody that it is empty: this does.</summary>
    public static readonly DependencyProperty TrackProperty = DependencyProperty.RegisterAttached("Track", typeof(bool), typeof(PDHint), new PropertyMetadata(false, (o, e) =>
    {
        if (o is PasswordBox box && e.NewValue is true) box.PasswordChanged += (_, _) => box.SetValue(FilledProperty, box.SecurePassword.Length > 0);
    }));
    public static bool GetTrack(DependencyObject o) => (bool)o.GetValue(TrackProperty);
    public static void SetTrack(DependencyObject o, bool value) => o.SetValue(TrackProperty, value);

    public static readonly DependencyProperty FilledProperty = DependencyProperty.RegisterAttached("Filled", typeof(bool), typeof(PDHint), new PropertyMetadata(false));
    public static bool GetFilled(DependencyObject o) => (bool)o.GetValue(FilledProperty);
    public static void SetFilled(DependencyObject o, bool value) => o.SetValue(FilledProperty, value);
}

/// <summary>What the icon in a circle or on a tile is: a glyph, or one or two letters.</summary>
public readonly record struct PDIcon(string Text, bool Letters = false)
{
    public static implicit operator PDIcon(string glyph) => new(glyph);
    public static PDIcon Initials(string letters) => new((letters.Length > 2 ? letters[..2] : letters).ToUpperInvariant(), true);

    internal TextBlock Draw(double size, double share, string color)
    {
        var t = PD.Icon(Text, Math.Round(size * (Letters ? Text.Length > 1 ? 0.38 : 0.46 : share)), color);
        t.FontWeight = FontWeights.Bold;  // Windows' icons are hairlines: too thin on a full colour
        if (Letters) t.FontFamily = PDFont.TextFamily;
        return t;
    }
}

/// <summary>An item's sign: a circle in its role's colour, or its kind's own tile, and a dot while it is new. Screen readers skip it: the row says it in words.</summary>
public sealed class PDSign : Grid
{
    /// <summary>32 in a list, 26 in a slim row, 56 in an empty state.</summary>
    public PDSign(PDRole role, PDIcon icon, double size = 32, bool isNew = false) : this(PDColor.RoleCircle(role), PDColor.CircleInk, null, icon, size, isNew) { }
    public PDSign(PDMark mark, PDIcon icon, double size = 32, bool isNew = false) : this(PDColor.MarkTile(mark), PDColor.MarkIcon(mark), mark, icon, size, isNew) { }
    /// <summary>In colours of the app's own (keys of its resources): a priority, a brand.</summary>
    public PDSign(string fill, string ink, PDIcon icon, double size = 32, bool isNew = false) : this(fill, ink, null, icon, size, isNew) { }

    private PDSign(string fill, string ink, PDMark? mark, PDIcon icon, double size, bool isNew)
    {
        (Width, Height, VerticalAlignment, HorizontalAlignment) = (size, size, VerticalAlignment.Top, HorizontalAlignment.Left);
        Children.Add(new Path { Data = Outline(mark, size) }.Color(Shape.FillProperty, fill));
        var glyph = icon.Draw(size, 0.5, ink);
        if (mark == PDMark.Bubble) glyph.Margin = new Thickness(0, 0, 0, size * 0.14);
        Children.Add(glyph);
        if (!isNew) return;
        var dot = new Ellipse { Width = 13, Height = 13, StrokeThickness = 2, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -4, -4, 0) };
        Children.Add(dot.Color(Shape.FillProperty, PDColor.Accent).Color(Shape.StrokeProperty, PDColor.Surface));
    }

    private static Geometry Outline(PDMark? mark, double s)
    {
        switch (mark)
        {
            case PDMark.Square: return new RectangleGeometry(new Rect(s * 0.035, s * 0.035, s * 0.93, s * 0.93), s * 0.26, s * 0.26);
            case PDMark.Bubble:
                var body = new RectangleGeometry(new Rect(0, s * 0.04, s, s * 0.78), s * 0.3, s * 0.3);
                var tail = new PathGeometry([new PathFigure(new Point(s * 0.16, s * 0.66), [new LineSegment(new Point(s * 0.14, s), false), new LineSegment(new Point(s * 0.52, s * 0.82), false)], true)]);
                return new CombinedGeometry(GeometryCombineMode.Union, body, tail);
            default: return new EllipseGeometry(new Rect(0, 0, s, s));
        }
    }
}

/// <summary>A status in an icon and words, on its role's pale fill; <c>filled</c>: why the item needs the user, read first.</summary>
public sealed class PDPill : Border
{
    public PDPill(string text, string glyph, PDRole role, bool filled = false)
    {
        var ink = filled ? PDColor.CircleInk : PDColor.RoleInk(role);
        Child = PD.H(5, glyph.Length > 0 ? PD.Icon(glyph, 11, ink).Margin(0, PD.Lower) : null, PD.Text(text, PDFont.SmallStrong, ink));
        Padding = new Thickness(9, 2, 10, 3);
        CornerRadius = new CornerRadius(11);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Center;
        SetResourceReference(BackgroundProperty, filled ? PDColor.RoleCircle(role) : PDColor.RolePill(role));
    }
}

public enum PDButtonKind { Quiet, Tinted, Filled, Danger, Plain, OnHero }

/// <summary>A pill-shaped button. One <c>Filled</c> per panel or sheet: the next step. <c>Tinted</c>: the same step on a card that is not first. Each says in its tooltip what it does and its key.</summary>
public class PDButton : Button
{
    private readonly PDButtonKind _kind;
    private readonly bool _small, _menu;

    /// <param name="menu">It opens a menu: a small arrow after the words says so.</param>
    public PDButton(string text, Action click, string tip, PDButtonKind kind = PDButtonKind.Quiet, bool small = false, string? glyph = null, bool menu = false)
    {
        (_kind, _small, _menu) = (kind, small, menu);
        SetResourceReference(StyleProperty, "PD." + kind);
        if (small && kind is not (PDButtonKind.Plain or PDButtonKind.OnHero)) (Height, FontSize, Padding) = (26, 12.5, new Thickness(11, 0, 11, 1));
        Label(text, glyph);
        this.Tip(tip);
        AutomationProperties.SetHelpText(this, tip);
        ToolTipService.SetShowOnDisabled(this, true);
        Click += (_, _) => click();
    }

    /// <summary>New words on it ("Copied ✓").</summary>
    public void Label(string text, string? glyph = null)
    {
        AutomationProperties.SetName(this, text);
        var words = text.Length > 0 ? PD.Inside(text, FontSize) : null;
        if (words is not null) words.Padding = PD.Spare;
        Content = glyph is null && !_menu ? words : PD.H(words is null ? 0 : 7, glyph is null ? null : Glyph(glyph, _small ? 12 : 13).Margin(0, words is null ? 0 : PD.Lower), words, _menu ? Glyph(PDGlyph.Down, 10).Margin(0, words is null ? 0 : PD.Lower) : null);
    }

    /// <summary>Only an icon: <paramref name="name"/> is its tooltip and what a screen reader says. <c>OnHero</c>: bold and in the accent colour, for a panel's header.</summary>
    public static PDButton OnlyIcon(string glyph, string name, Action click, PDButtonKind kind = PDButtonKind.Plain, double size = 15)
    {
        var icon = Glyph(glyph, size);
        UIElement face = icon;
        if (kind == PDButtonKind.OnHero)
        {
            icon.FontWeight = FontWeights.Bold;
            if (glyph == PDGlyph.More)
            {
                icon.FontSize = 8;
                face = new Grid { Children = { new Ellipse { Width = 14, Height = 14, StrokeThickness = 1.2 }.Color(Shape.StrokeProperty, PDColor.Accent), icon } };
            }
        }
        var b = new PDButton("", click, name, kind, small: true) { Content = face };
        if (kind == PDButtonKind.OnHero) b.SetResourceReference(ForegroundProperty, PDColor.Accent);
        AutomationProperties.SetName(b, name);
        AutomationProperties.SetHelpText(b, "");
        if (kind is PDButtonKind.Plain or PDButtonKind.OnHero) (b.Padding, b.Width, b.Height) = (new Thickness(0), 30, 28);
        else (b.Padding, b.Width) = (new Thickness(0), 36);
        return b;
    }

    // In the button's own colour, whatever its state.
    private static PDGlyphText Glyph(string glyph, double size) => new()
    {
        Text = glyph, FontFamily = PDFont.IconFamily, FontSize = size, FontWeight = FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
    };

    public PDButton Default() { IsDefault = true; return this; }
    public PDButton Cancel() { IsCancel = true; return this; }
}

/// <summary>Entries of a menu. <c>null</c> in a list is a line between groups.</summary>
public sealed record PDMenuEntry(string Title, Action? Run = null, string Key = "", string? Glyph = null, bool On = false, bool Enabled = true, IReadOnlyList<PDMenuEntry?>? Items = null);

public static class PDMenu
{
    public static ContextMenu Make(IEnumerable<PDMenuEntry?> entries)
    {
        var menu = new ContextMenu();
        Add(menu, entries);
        return menu;
    }

    private static void Add(ItemsControl to, IEnumerable<PDMenuEntry?> entries)
    {
        foreach (var e in entries)
        {
            if (e is null)
            {
                if (to.Items.Count > 0 && to.Items[^1] is not Separator) to.Items.Add(new Separator());
                continue;
            }
            var item = new MenuItem { Header = PD.Inside(e.Title, PDFont.Body.Size), InputGestureText = e.Key, IsChecked = e.On, IsEnabled = e.Enabled && (e.Run is not null || e.Items is not null) };
            AutomationProperties.SetName(item, e.Title);
            if (e.Glyph is not null) item.Icon = PD.Icon(e.Glyph, 14, PDColor.SecondaryInk);
            if (e.Items is not null) Add(item, e.Items);
            else item.Click += (_, _) => e.Run?.Invoke();
            to.Items.Add(item);
        }
    }

    /// <summary>Opens below <paramref name="from"/>, its right edges in line when <paramref name="right"/>.</summary>
    public static void Below(FrameworkElement from, IEnumerable<PDMenuEntry?> entries, bool right = false, Action? closed = null) =>
        ShowBelow(from, Make(entries), right, closed);

    internal static void ShowBelow(FrameworkElement from, ContextMenu menu, bool right, Action? closed)
    {
        var window = Window.GetWindow(from);
        void Away(object? s, EventArgs e) => menu.IsOpen = false;
        if (window is not null) window.Deactivated += Away;
        menu.Closed += (_, _) =>
        {
            if (window is not null) window.Deactivated -= Away;
            closed?.Invoke();
        };
        menu.PlacementTarget = from;
        menu.Placement = PlacementMode.Custom;
        // The menu has an 8 pt invisible edge for its shadow.
        menu.CustomPopupPlacementCallback = (popup, target, _) =>
        [
            new CustomPopupPlacement(new Point(right ? target.Width - popup.Width + 8 * Scale(from) : -8 * Scale(from), target.Height), PopupPrimaryAxis.Horizontal),
            new CustomPopupPlacement(new Point(right ? target.Width - popup.Width + 8 * Scale(from) : -8 * Scale(from), -popup.Height), PopupPrimaryAxis.Horizontal),
        ];
        menu.IsOpen = true;
    }

    private static double Scale(Visual v) => VisualTreeHelper.GetDpi(v).DpiScaleX;

    /// <summary>The "…" button of a card or a header.</summary>
    public static PDButton Button(Func<IEnumerable<PDMenuEntry?>> entries, string tip = "More", PDButtonKind kind = PDButtonKind.Plain)
    {
        PDButton? b = null;
        b = PDButton.OnlyIcon(PDGlyph.More, tip, () => Below(b!, entries(), right: true), kind, 16);
        return b;
    }
}

/// <summary>A count and its role, for the ring and the legend. <c>Words</c> come after the count: "to fix".</summary>
public sealed record PDCount(PDRole Role, int Count, string Words);

/// <summary>How much of what is open needs you, around the app's icon: an arc per role that does, from the top, and an empty track for the rest.</summary>
public sealed class PDRing : FrameworkElement
{
    private readonly IReadOnlyList<PDCount> _counts;

    public PDRing(IEnumerable<PDCount> counts, double size)
    {
        _counts = [.. counts.Where(c => c.Count > 0)];
        (Width, Height) = (size, size);
        this.Smooth();
    }

    /// <summary>What the arcs and the legend show: with something to do, only that.</summary>
    internal static List<PDCount> Colored(IReadOnlyList<PDCount> counts)
    {
        var mine = counts.Where(c => c.Count > 0 && c.Role is PDRole.Fix or PDRole.Turn or PDRole.Ready).ToList();
        return mine.Count > 0 ? mine : [.. counts.Where(c => c.Count > 0)];
    }

    protected override void OnRender(DrawingContext d)
    {
        double s = Width, w = s * 0.11, r = (s - w) / 2;
        var mid = new Point(s / 2, s / 2);
        d.DrawEllipse(null, new Pen((Brush)FindResource(PDColor.Track), w), mid, r, r);
        var colored = Colored(_counts);
        double total = _counts.Sum(c => c.Count), at = 0;
        var several = colored.Count > 1 || colored.Sum(c => c.Count) < total;
        foreach (var c in colored)
        {
            double share = Math.Max(0.03, c.Count / total), gap = several ? 0.007 : 0;
            var pen = new Pen((Brush)FindResource(PDColor.RoleCircle(c.Role)), w);
            if (share >= 0.999) d.DrawEllipse(null, pen, mid, r, r);
            else
            {
                Point On(double part) => new(mid.X + r * Math.Sin(part * 2 * Math.PI), mid.Y - r * Math.Cos(part * 2 * Math.PI));
                var g = new PathGeometry([new PathFigure(On(at + gap), [new ArcSegment(On(at + share - gap), new Size(r, r), 0, share - 2 * gap > 0.5, SweepDirection.Clockwise, true)], false)]);
                d.DrawGeometry(null, pen, g);
            }
            at += share;
        }
        if (PDLook.AppIcon is { } icon)
        {
            var side = s * 0.6;
            d.DrawImage(icon, new Rect((s - side) / 2, (s - side) / 2, side, side));
        }
    }
}

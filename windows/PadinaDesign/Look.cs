using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace PadinaDesign;

/// <summary>Whose turn something is: warm = it needs you, cool = it doesn't. Always shown with an icon or a word too.</summary>
public enum PDRole { Fix, Turn, Ready, Waiting, Quiet, Done, News }

/// <summary>What an item is, where a list mixes kinds: navy circle, pink square, teal speech bubble. Never a role's colour.</summary>
public enum PDMark { Circle, Square, Bubble }

/// <summary>The one colour an app may choose: the filled button, links, the selection and the "new" dot. A deep one for light, a pale one for dark.</summary>
public sealed record PDAccent(uint Light, uint Dark)
{
    public static readonly PDAccent Sky = new(0x2F66A8, 0xA3CBF5);
    internal uint PaleLight => PDContrast.Mix(Light, 0xFFFFFF, 0.88);
    internal uint PaleDark => PDContrast.Mix(Dark, 0x1D253A, 0.9);
}

/// <summary>Resource keys of every colour the parts draw with. Use them with <c>SetResourceReference</c> or <c>DynamicResource</c>, so they follow light and dark.</summary>
public static class PDColor
{
    public const string Accent = "PD.Accent", OnAccent = "PD.OnAccent", AccentPale = "PD.AccentPale", AccentHover = "PD.AccentHover";
    /// <summary>The page, a card on it, and quotes, groups, soft buttons and chips on that.</summary>
    public const string Window = "PD.Window", Surface = "PD.Surface", Soft = "PD.Soft", SoftHover = "PD.SoftHover";
    /// <summary>The header's gradient and its two ends, and the ring's empty part on it.</summary>
    public const string Hero = "PD.Hero", HeroTop = "PD.HeroTop", HeroBottom = "PD.HeroBottom", Track = "PD.Track";
    public const string Stroke = "PD.Stroke", Ink = "PD.Ink", SecondaryInk = "PD.SecondaryInk", CircleInk = "PD.CircleInk";
    /// <summary>The edge of a switch, a field or a box one can tick: 3:1 against what is behind it.</summary>
    public const string ControlEdge = "PD.ControlEdge";

    public static string RoleInk(PDRole r) => $"PD.{r}.Ink";
    public static string RolePill(PDRole r) => $"PD.{r}.Pill";
    public static string RoleCircle(PDRole r) => $"PD.{r}.Circle";
    public static string MarkInk(PDMark m) => $"PD.{m}.MarkInk";
    public static string MarkTile(PDMark m) => $"PD.{m}.Tile";
    public static string MarkIcon(PDMark m) => $"PD.{m}.Icon";
}

/// <summary>Segoe UI Variable, and nothing under 12.</summary>
public sealed record PDFont(double Size, FontWeight Weight, bool Display = false, bool Mono = false)
{
    public static readonly FontFamily TextFamily = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily DisplayFamily = new("Segoe UI Variable Display, Segoe UI");
    public static readonly FontFamily MonoFamily = new("Cascadia Mono, Consolas");
    public static readonly FontFamily IconFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    /// <summary>A page's name, the header's sentence, a notice's or an empty state's.</summary>
    public static readonly PDFont Page = new(26, FontWeights.Bold, true), Sentence = new(23, FontWeights.Bold, true), Headline = new(18, FontWeights.SemiBold, true);
    /// <summary>A row's title (bold while it needs you) and a group's.</summary>
    public static readonly PDFont Title = new(15, FontWeights.SemiBold), TitleCalm = new(15, FontWeights.Normal), Body = new(14, FontWeights.Normal), BodyStrong = new(14, FontWeights.SemiBold);
    /// <summary>Where and when; the smallest words.</summary>
    public static readonly PDFont Meta = new(13, FontWeights.Normal), Caption = new(12.5, FontWeights.Normal), Small = new(12, FontWeights.Normal), SmallStrong = new(12, FontWeights.SemiBold);
    /// <summary>A code, a number to copy, a path.</summary>
    public static readonly PDFont Code = new(13, FontWeights.Normal, Mono: true);

    public FontFamily Family => Mono ? MonoFamily : Display ? DisplayFamily : TextFamily;
}

public static class PDRadius
{
    public const double Quote = 10, Chip = 9, Field = 7, Group = 12, Card = 14, Window = 8;
}

/// <summary>Contrast, computed (WCAG): never judge a colour by eye.</summary>
public static class PDContrast
{
    public static double Ratio(uint a, uint b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static double Luminance(uint c)
    {
        static double Linear(double v) => v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        return 0.2126 * Linear((c >> 16 & 0xFF) / 255.0) + 0.7152 * Linear((c >> 8 & 0xFF) / 255.0) + 0.0722 * Linear((c & 0xFF) / 255.0);
    }

    /// <summary>White or night, whichever reads better on it.</summary>
    public static uint Readable(uint on) => Ratio(0xFFFFFF, on) >= Ratio(0x151B2B, on) ? 0xFFFFFFu : 0x151B2Bu;

    public static uint Mix(uint a, uint b, double share)
    {
        uint Channel(int shift)
        {
            double x = a >> shift & 0xFF, y = b >> shift & 0xFF;
            return (uint)Math.Round(x + (y - x) * share) << shift;
        }
        return Channel(16) | Channel(8) | Channel(0);
    }

    /// <summary>What an accent makes unreadable, in words; empty = every text reaches 4.5:1 in light and dark.</summary>
    public static List<string> Problems(PDAccent a)
    {
        var bad = new List<string>();
        void Check(string what, uint text, uint behind)
        {
            if (Ratio(text, behind) < 4.5) bad.Add($"{what}: {Ratio(text, behind):0.0}:1");
        }
        foreach (var (look, accent, behind) in new[]
                 {
                     ("light", a.Light, new[] { 0xFFFFFFu, 0xF4F9FEu, 0xCFE6FBu, 0xFFE6D9u, a.PaleLight }),
                     ("dark", a.Dark, new[] { 0x151B2Bu, 0x1D253Au, 0x263049u, 0x1C2540u, 0x443C5Cu, a.PaleDark }),
                 })
        {
            foreach (var b in behind) Check($"accent on #{b:X6}, {look}", accent, b);
            Check($"the filled button's words, {look}", Readable(accent), accent);
        }
        return bad;
    }
}

/// <summary>Call <see cref="Start"/> once: it puts the look into the app's resources and follows Windows' light, dark and contrast themes while the app runs.</summary>
public static class PDLook
{
    private static readonly Uri Fluent = new("pack://application:,,,/PresentationFramework.Fluent;component/Themes/");
    private static readonly ResourceDictionary Look = [];
    private static PDAccent _accent = PDAccent.Sky;

    public static string AppName { get; private set; } = "App";
    /// <summary>The app's own picture, for the header's ring and drawn title bars.</summary>
    public static ImageSource? AppIcon { get; private set; }
    public static bool Dark { get; private set; }
    public static bool HighContrast { get; private set; }
    /// <summary>Whether things may move: Windows' "Animation effects" is on.</summary>
    public static bool Motion => SystemParameters.ClientAreaAnimation && !Still;
    /// <summary>For pictures: no motion.</summary>
    public static bool Still { get; set; }

    private static readonly Dictionary<string, (uint Light, uint Dark)> Own = [];

    /// <summary>A colour of the app's own that follows light and dark like the others: a priority, a brand. Before <see cref="Start"/>. A key that ends in "Ink" is for words and icons on another one.</summary>
    public static void Add(string key, uint light, uint dark) => Own[key] = (light, dark);

    /// <summary>After light and dark changed: windows colour their title bars again.</summary>
    public static event Action? Changed;

    /// <param name="dark">null: as Windows is, live. Set for pictures.</param>
    public static void Start(Application app, string name, PDAccent? accent = null, ImageSource? icon = null, bool? dark = null)
    {
        (AppName, _accent, AppIcon) = (name, accent ?? PDAccent.Sky, icon);
        // In one dictionary of our own: WPF moves a Fluent one that lies directly in the app's.
        app.Resources.MergedDictionaries.Add(Look);
        Use(dark ?? SystemDark(), dark is null && SystemParameters.HighContrast);
        if (dark is not null) return;
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.VisualStyle or UserPreferenceCategory.Color or UserPreferenceCategory.Accessibility)
                app.Dispatcher.BeginInvoke(() =>
                {
                    if (SystemDark() != Dark || SystemParameters.HighContrast != HighContrast) Use(SystemDark(), SystemParameters.HighContrast);
                });
        };
    }

    /// <summary>Light or dark now. For pictures; an app follows Windows.</summary>
    public static void Use(bool dark, bool highContrast = false)
    {
        (Dark, HighContrast) = (dark, highContrast);
        var fluent = new ResourceDictionary { Source = new Uri(Fluent, highContrast ? "Fluent.HC.xaml" : dark ? "Fluent.Dark.xaml" : "Fluent.Light.xaml") };
        var colors = highContrast ? Contrast() : Colors(dark);
        var all = Look.MergedDictionaries;
        if (all.Count == 0)
        {
            all.Add(fluent);
            all.Add(colors);
            all.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/PadinaDesign;component/Styles.xaml") });
        }
        else (all[0], all[1]) = (fluent, colors);
        Changed?.Invoke();
    }

    private static bool SystemDark() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;

    internal static Color Rgb(uint c) => Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);

    private static ResourceDictionary Colors(bool dark)
    {
        var d = new ResourceDictionary();
        void Set(string key, uint light, uint night) => d[key] = Frozen(new SolidColorBrush(Rgb(dark ? night : light)));
        uint accent = dark ? _accent.Dark : _accent.Light;
        Set(PDColor.Accent, _accent.Light, _accent.Dark);
        Set(PDColor.OnAccent, PDContrast.Readable(_accent.Light), PDContrast.Readable(_accent.Dark));
        Set(PDColor.AccentPale, _accent.PaleLight, _accent.PaleDark);
        Set(PDColor.AccentHover, PDContrast.Mix(accent, 0x000000, 0.12), PDContrast.Mix(accent, 0xFFFFFF, 0.25));
        Set(PDColor.Window, 0xFFFFFF, 0x151B2B);
        Set(PDColor.Surface, 0xFFFFFF, 0x1D253A);
        Set(PDColor.Soft, 0xF4F9FE, 0x263049);
        Set(PDColor.SoftHover, 0xE8F1FA, 0x303C5A);
        Set(PDColor.HeroTop, 0xCFE6FB, 0x1C2540);
        Set(PDColor.HeroBottom, 0xFFE6D9, 0x443C5C);
        Set(PDColor.Track, 0xF6FAFF, 0x3D4869);
        d["PD.HoverOnHero"] = Frozen(new SolidColorBrush(Color.FromArgb((byte)(dark ? 0x1A : 0x73), 255, 255, 255)));
        Set(PDColor.Stroke, 0xE0EAF5, 0x35415F);
        Set(PDColor.ControlEdge, 0x7D8AA5, 0x7F8CAB);
        Set(PDColor.Ink, 0x2B3857, 0xEDF2FB);
        Set(PDColor.SecondaryInk, 0x55617D, 0xB4BFD6);
        Set(PDColor.CircleInk, 0x2B3857, 0x2B3857);
        d[PDColor.Hero] = Frozen(new LinearGradientBrush(Rgb(dark ? 0x1C2540u : 0xCFE6FBu), Rgb(dark ? 0x443C5Cu : 0xFFE6D9u), 90));

        foreach (var (key, (light, night)) in Own) Set(key, light, night);

        void Role(PDRole r, uint ink, uint inkDark, uint pill, uint pillDark, uint circle)
        {
            Set(PDColor.RoleInk(r), ink, inkDark);
            Set(PDColor.RolePill(r), pill, pillDark);
            Set(PDColor.RoleCircle(r), circle, circle);
        }
        Role(PDRole.Fix, 0x99452D, 0xFCC9BA, 0xFFECE6, 0x503430, 0xF4856F);
        Role(PDRole.Turn, 0x775614, 0xF8DDA3, 0xFFF4DC, 0x483D25, 0xF6C445);
        Role(PDRole.Ready, 0x1B6345, 0xA8EBC8, 0xE0F6EA, 0x1D4635, 0x86DDB0);
        Role(PDRole.Waiting, 0x355A99, 0xBFD4F8, 0xE7EFFC, 0x2A3A5C, 0x95AEF5);
        Role(PDRole.Quiet, 0x55617D, 0xB4BFD6, 0xEDF1F7, 0x2C3650, 0xCBD5E4);
        Role(PDRole.Done, 0x5F4A99, 0xD6C8F5, 0xF0EBFB, 0x383252, 0xBFADE6);
        Role(PDRole.News, 0x2F66A8, 0xA3CBF5, 0xE3F0FC, 0x26314C, 0x95AEF5);

        void Mark(PDMark m, uint ink, uint inkDark, uint tile, uint tileDark, uint icon, uint iconDark)
        {
            Set(PDColor.MarkInk(m), ink, inkDark);
            Set(PDColor.MarkTile(m), tile, tileDark);
            Set(PDColor.MarkIcon(m), icon, iconDark);
        }
        Mark(PDMark.Circle, 0x2B3857, 0xEDF2FB, 0x2B3857, 0xF2F5FC, 0xFFFFFF, 0x2B3857);
        Mark(PDMark.Square, 0x96286C, 0xF7B6DB, 0xC23B87, 0xD9569A, 0xFFFFFF, 0x14060F);
        Mark(PDMark.Bubble, 0x0B6270, 0x8FDDE6, 0x0F7A8A, 0x63D2DC, 0xFFFFFF, 0x0E1F2A);
        return d;
    }

    /// <summary>A Windows contrast theme: the user's own few colours for everything.</summary>
    private static ResourceDictionary Contrast()
    {
        Brush page = SystemColors.WindowBrush, words = SystemColors.WindowTextBrush, chosen = SystemColors.HighlightBrush, onChosen = SystemColors.HighlightTextBrush;
        var d = new ResourceDictionary();
        foreach (var k in new[] { PDColor.Window, PDColor.Surface, PDColor.Soft, PDColor.Hero, PDColor.HeroTop, PDColor.HeroBottom, PDColor.Track, PDColor.AccentPale, PDColor.OnAccent }) d[k] = page;
        foreach (var k in new[] { PDColor.Ink, PDColor.SecondaryInk, PDColor.Stroke, PDColor.ControlEdge }) d[k] = words;
        foreach (var k in new[] { PDColor.Accent, PDColor.AccentHover }) d[k] = SystemColors.HotTrackBrush;
        d[PDColor.SoftHover] = d["PD.HoverOnHero"] = page;
        d[PDColor.CircleInk] = onChosen;
        foreach (var key in Own.Keys) d[key] = key.EndsWith("Ink", StringComparison.Ordinal) ? onChosen : chosen;
        foreach (var r in Enum.GetValues<PDRole>()) (d[PDColor.RoleInk(r)], d[PDColor.RolePill(r)], d[PDColor.RoleCircle(r)]) = (words, page, chosen);
        foreach (var m in Enum.GetValues<PDMark>()) (d[PDColor.MarkInk(m)], d[PDColor.MarkTile(m)], d[PDColor.MarkIcon(m)]) = (words, chosen, onChosen);
        return d;
    }

    private static Brush Frozen(Brush b)
    {
        b.Freeze();
        return b;
    }
}

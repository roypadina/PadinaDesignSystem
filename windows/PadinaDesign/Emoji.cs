using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PadinaDesign;

/// <summary>Colour emoji for WPF text, with the original words as a fallback.</summary>
public static class PDEmoji
{
    private const double Room = 1.4;

    [ThreadStatic] private static Dictionary<(string Cluster, double Size), ImageSource?>? _images;

    /// <summary>Splits words into plain runs and individual emoji graphemes.</summary>
    public static IEnumerable<(string Text, bool Emoji)> Split(string text)
    {
        if (string.IsNullOrEmpty(text)) yield break;
        int plain = 0;
        for (int at = 0; at < text.Length;)
        {
            int length = StringInfo.GetNextTextElementLength(text.AsSpan(at));
            if (IsEmoji(text.AsSpan(at, length)))
            {
                if (at > plain) yield return (text[plain..at], false);
                yield return (text.Substring(at, length), true);
                plain = at + length;
            }
            at += length;
        }
        if (plain < text.Length) yield return (text[plain..], false);
    }

    private static bool IsEmoji(ReadOnlySpan<char> element)
    {
        if (element.Length == 1 && element[0] < 0x231A) return false;
        int at = 0;
        foreach (var rune in element.EnumerateRunes())
        {
            int c = rune.Value;
            bool first = at == 0;
            at += rune.Utf16SequenceLength;
            var rest = element[at..];
            char next = rest.IsEmpty ? '\0' : rest[0];
            if (next == '\uFE0E') continue;
            if (c is '#' or '*' or >= '0' and <= '9' &&
                (next == '\u20E3' || next == '\uFE0F' && rest.Length > 1 && rest[1] == '\u20E3')) return true;
            if (DefaultEmoji(c) || next == '\uFE0F' && EmojiVariationBase(c) || first && SkinTone(c)) return true;
            if (next == '\u200D' && JoinTextSymbols(c, rest[1..])) return true;
            if (Regional(c) || c is 0x261D or 0x26F9 or >= 0x270C and <= 0x270D or >= 0x1F3CB and <= 0x1F3CC or >= 0x1F574 and <= 0x1F575 or 0x1F590)
            {
                Rune.DecodeFromUtf16(rest, out var following, out _);
                if (Regional(c) ? Regional(following.Value) : SkinTone(following.Value)) return true;
            }
        }
        return false;
    }

    private static bool Regional(int c) => c is >= 0x1F1E6 and <= 0x1F1FF;
    private static bool SkinTone(int c) => c is >= 0x1F3FB and <= 0x1F3FF;

    // These sequences also occur with the presentation selectors omitted.
    private static bool JoinTextSymbols(int c, ReadOnlySpan<char> rest)
    {
        Rune.DecodeFromUtf16(rest, out var joined, out _);
        return (c, joined.Value) is (0x1F441, 0x1F5E8) or (0x1F3F3, 0x26A7)
            or (0x26F9 or >= 0x1F3CB and <= 0x1F3CC or 0x1F575, 0x2640 or 0x2642);
    }

    // Assigned emoji presentation ranges, with flag letters and skin tones handled above.
    private static bool DefaultEmoji(int c) => c is
        >= 0x231A and <= 0x231B or >= 0x23E9 and <= 0x23EC or 0x23F0 or 0x23F3 or >= 0x25FD and <= 0x25FE or >= 0x2614 and <= 0x2615 or >= 0x2648 and <= 0x2653 or 0x267F or 0x2693 or 0x26A1 or >= 0x26AA and <= 0x26AB
        or >= 0x26BD and <= 0x26BE or >= 0x26C4 and <= 0x26C5 or 0x26CE or 0x26D4 or 0x26EA or >= 0x26F2 and <= 0x26F3 or 0x26F5 or 0x26FA or 0x26FD or 0x2705 or >= 0x270A and <= 0x270B or 0x2728 or 0x274C or 0x274E
        or >= 0x2753 and <= 0x2755 or 0x2757 or >= 0x2795 and <= 0x2797 or 0x27B0 or 0x27BF or >= 0x2B1B and <= 0x2B1C or 0x2B50 or 0x2B55 or 0x1F004 or 0x1F0CF or 0x1F18E or >= 0x1F191 and <= 0x1F19A
        or 0x1F201 or 0x1F21A or 0x1F22F or >= 0x1F232 and <= 0x1F236 or >= 0x1F238 and <= 0x1F23A or >= 0x1F250 and <= 0x1F251
        or >= 0x1F300 and <= 0x1F320 or >= 0x1F32D and <= 0x1F335 or >= 0x1F337 and <= 0x1F37C or >= 0x1F37E and <= 0x1F393 or >= 0x1F3A0 and <= 0x1F3CA or >= 0x1F3CF and <= 0x1F3D3 or >= 0x1F3E0 and <= 0x1F3F0
        or 0x1F3F4 or >= 0x1F3F8 and <= 0x1F3FA or >= 0x1F400 and <= 0x1F43E or 0x1F440 or >= 0x1F442 and <= 0x1F4FC or >= 0x1F4FF and <= 0x1F53D or >= 0x1F54B and <= 0x1F54E or >= 0x1F550 and <= 0x1F567
        or 0x1F57A or >= 0x1F595 and <= 0x1F596 or 0x1F5A4 or >= 0x1F5FB and <= 0x1F64F or >= 0x1F680 and <= 0x1F6C5 or 0x1F6CC or >= 0x1F6D0 and <= 0x1F6D2 or >= 0x1F6D5 and <= 0x1F6D8 or >= 0x1F6DC and <= 0x1F6DF
        or >= 0x1F6EB and <= 0x1F6EC or >= 0x1F6F4 and <= 0x1F6FC or >= 0x1F7E0 and <= 0x1F7EB or 0x1F7F0 or >= 0x1F90C and <= 0x1F93A or >= 0x1F93C and <= 0x1F945 or >= 0x1F947 and <= 0x1F9FF
        or >= 0x1FA70 and <= 0x1FA7C or >= 0x1FA80 and <= 0x1FA8A or >= 0x1FA8E and <= 0x1FAC6 or 0x1FAC8 or >= 0x1FACD and <= 0x1FADC or >= 0x1FADF and <= 0x1FAEA or >= 0x1FAEF and <= 0x1FAF8;

    // Text-default pictographs with emoji forms. Reserved pictographs have no glyph to request.
    private static bool EmojiVariationBase(int c) => c is
        0xA9 or 0xAE or 0x203C or 0x2049 or 0x2122 or 0x2139 or >= 0x2194 and <= 0x2199 or >= 0x21A9 and <= 0x21AA or 0x2328 or 0x23CF or >= 0x23ED and <= 0x23EF or >= 0x23F1 and <= 0x23F2 or >= 0x23F8 and <= 0x23FA
        or 0x24C2 or >= 0x25AA and <= 0x25AB or 0x25B6 or 0x25C0 or >= 0x25FB and <= 0x25FC or >= 0x2600 and <= 0x2604 or 0x260E or 0x2611 or 0x2618 or 0x261D or 0x2620 or >= 0x2622 and <= 0x2623 or 0x2626 or 0x262A
        or >= 0x262E and <= 0x262F or >= 0x2638 and <= 0x263A or 0x2640 or 0x2642 or >= 0x265F and <= 0x2660 or 0x2663 or >= 0x2665 and <= 0x2666 or 0x2668 or 0x267B or 0x267E or 0x2692 or >= 0x2694 and <= 0x2697
        or 0x2699 or >= 0x269B and <= 0x269C or 0x26A0 or 0x26A7 or >= 0x26B0 and <= 0x26B1 or 0x26C8 or 0x26CF or 0x26D1 or 0x26D3 or 0x26E9 or >= 0x26F0 and <= 0x26F1 or 0x26F4 or >= 0x26F7 and <= 0x26F9
        or 0x2702 or >= 0x2708 and <= 0x2709 or >= 0x270C and <= 0x270D or 0x270F or 0x2712 or 0x2714 or 0x2716 or 0x271D or 0x2721 or >= 0x2733 and <= 0x2734 or 0x2744 or 0x2747 or >= 0x2763 and <= 0x2764 or 0x27A1
        or >= 0x2934 and <= 0x2935 or >= 0x2B05 and <= 0x2B07 or 0x3030 or 0x303D or 0x3297 or 0x3299 or >= 0x1F170 and <= 0x1F171 or >= 0x1F17E and <= 0x1F17F or 0x1F202 or 0x1F237 or 0x1F321 or >= 0x1F324 and <= 0x1F32C
        or 0x1F336 or 0x1F37D or >= 0x1F396 and <= 0x1F397 or >= 0x1F399 and <= 0x1F39B or >= 0x1F39E and <= 0x1F39F or >= 0x1F3CB and <= 0x1F3CE or >= 0x1F3D4 and <= 0x1F3DF or 0x1F3F3 or 0x1F3F5 or 0x1F3F7
        or 0x1F43F or 0x1F441 or 0x1F4FD or >= 0x1F549 and <= 0x1F54A or >= 0x1F56F and <= 0x1F570 or >= 0x1F573 and <= 0x1F579 or 0x1F587 or >= 0x1F58A and <= 0x1F58D or 0x1F590 or 0x1F5A5 or 0x1F5A8
        or >= 0x1F5B1 and <= 0x1F5B2 or 0x1F5BC or >= 0x1F5C2 and <= 0x1F5C4 or >= 0x1F5D1 and <= 0x1F5D3 or >= 0x1F5DC and <= 0x1F5DE or 0x1F5E1 or 0x1F5E3 or 0x1F5E8 or 0x1F5EF or 0x1F5F3 or 0x1F5FA
        or 0x1F6CB or >= 0x1F6CD and <= 0x1F6CF or >= 0x1F6E0 and <= 0x1F6E5 or 0x1F6E9 or 0x1F6F0 or 0x1F6F3;

    /// <summary>Draws a grapheme at four times the font size on the UI thread. Returns null when colour rendering is unavailable.</summary>
    public static ImageSource? Image(string cluster, double size)
    {
        try
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(6, 3) || Thread.CurrentThread.GetApartmentState() != ApartmentState.STA ||
                string.IsNullOrEmpty(cluster) || !double.IsFinite(size) || size <= 0 || size > 256) return null;

            if (size > 64) return Draw(cluster, size);
            var images = _images ??= new();
            if (images.TryGetValue((cluster, size), out var image)) return image;
            if (images.Count == 64) images.Clear();
            return images[(cluster, size)] = Draw(cluster, size);
        }
        catch (Exception) { return null; }
    }

    /// <summary>Fills a text block with words and inline emoji images while keeping its full original automation name.</summary>
    public static void Fill(TextBlock t, string text)
    {
        if (BindingOperations.GetBinding(t, AutomationProperties.NameProperty)?.Converter is EmojiName)
            BindingOperations.ClearBinding(t, AutomationProperties.NameProperty);

        if (Inlines(t, text) is not { } inlines) { t.Text = text; return; }
        t.Inlines.Clear();
        t.Inlines.AddRange(inlines);
        // WPF leaves inline images out of Text. A later assignment to Text should still be read as written.
        t.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(TextBlock.Text))
        {
            RelativeSource = RelativeSource.Self, Mode = BindingMode.OneWay, Converter = new EmojiName(t.Text, text),
        });
    }

    /// <summary>The words with their emoji as pictures; null when there are none.</summary>
    internal static List<Inline>? Inlines(TextBlock t, string text)
    {
        List<Inline>? inlines = null;
        int at = 0, plain = 0;
        foreach (var (part, emoji) in Split(text))
        {
            if (emoji && Image(part, t.FontSize) is { } source)
            {
                inlines ??= [];
                if (at > plain) inlines.Add(new Run(text[plain..at]));
                double side = t.FontSize * 1.32;
                var image = new EmojiImage
                {
                    Source = source, Width = side, Height = Math.Min(side, t.FontSize * t.FontFamily.LineSpacing),
                    FlowDirection = FlowDirection.LeftToRight, IsHitTestVisible = false,
                };
                inlines.Add(new InlineUIContainer(image) { BaselineAlignment = BaselineAlignment.Center });
                plain = at + part.Length;
            }
            at += part.Length;
        }
        if (inlines is not null && plain < text.Length) inlines.Add(new Run(text[plain..]));
        return inlines;
    }

    private sealed class EmojiName(string inlineText, string original) : IValueConverter
    {
        public object Convert(object value, Type type, object parameter, CultureInfo culture) => Equals(value, inlineText) ? original : value;
        public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    private sealed class EmojiImage : Image
    {
        protected override System.Windows.Automation.Peers.AutomationPeer? OnCreateAutomationPeer() => null;

        protected override void OnVisualParentChanged(DependencyObject oldParent)
        {
            base.OnVisualParentChanged(oldParent);
            LayoutUpdated -= UpdateVisibility;
            if (VisualTreeHelper.GetParent(this) is not null) LayoutUpdated += UpdateVisibility;
        }

        private void UpdateVisibility(object? sender, EventArgs e)
        {
            LayoutUpdated -= UpdateVisibility;
            // WPF draws an inline image also where its line is cut off: then it must fit before the "…".
            if (Parent is InlineUIContainer { Parent: TextBlock t } inline && t.TextTrimming != TextTrimming.None && t.IsAncestorOf(this))
            {
                var at = TransformToAncestor(t).TransformBounds(new Rect(RenderSize));
                // More words after it on the last line, and no room for them: the "…" stands where the image would end.
                var room = inline.NextInline is not null && at.Bottom > t.RenderSize.Height - t.FontSize * 0.7 ? t.FontSize * 0.7 : -0.5;
                Opacity = at.Right > t.RenderSize.Width - room || at.Left < -0.5 || at.Top >= t.RenderSize.Height - 1 ? 0 : 1;
            }
            else Opacity = 1;
        }
    }

    private static BitmapSource? Draw(string cluster, double size)
    {
        // A glyph of Segoe UI Emoji is 1.37 em wide with the space around it.
        int side = (int)Math.Ceiling(size * 4 * Room), stride = side * 4;
        nint wic = 0, d2d = 0, dwrite = 0, bitmap = 0, target = 0, format = 0, layout = 0, brush = 0;
        Marshal.ThrowExceptionForHR(CoInitializeEx(0, 2)); // COINIT_APARTMENTTHREADED
        try
        {
            Marshal.ThrowExceptionForHR(CoCreateInstance(new Guid("cacaf262-9370-4615-a13b-9f5539da4c0a"), 0, 1,
                new Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70"), out wic)); // WICImagingFactory, in process
            Marshal.ThrowExceptionForHR(D2D1CreateFactory(0, new Guid("06152247-6f50-465a-9245-118bfd3b6007"), 0, out d2d));
            Marshal.ThrowExceptionForHR(DWriteCreateFactory(0, new Guid("b859ee5a-d838-4b5b-a2e8-1adc7d93db48"), out dwrite));
            Marshal.ThrowExceptionForHR(Method<CreateTextFormat>(dwrite, 15)(dwrite, "Segoe UI Emoji", 0, 400, 0, 5, (float)(size * 4), "en-US", out format));
            Marshal.ThrowExceptionForHR(Method<SetWordWrapping>(format, 5)(format, 1)); // DWRITE_WORD_WRAPPING_NO_WRAP
            Marshal.ThrowExceptionForHR(Method<CreateTextLayout>(dwrite, 18)(dwrite, cluster, cluster.Length, format, side, side, out layout));
            Marshal.ThrowExceptionForHR(Method<GetMetrics>(layout, 60)(layout, out var metrics));
            if (metrics.LineCount != 1 || metrics.Width > side) return null;

            var pbgra = new Guid("6fddc324-4e03-4bfe-b185-3d77768dc910"); // GUID_WICPixelFormat32bppPBGRA
            Marshal.ThrowExceptionForHR(Method<CreateBitmap>(wic, 17)(wic, side, side, pbgra, 2, out bitmap)); // WICBitmapCacheOnLoad
            var properties = new TargetProperties { Format = 87, Alpha = 1, DpiX = 96, DpiY = 96 }; // B8G8R8A8_UNORM, premultiplied
            Marshal.ThrowExceptionForHR(Method<CreateWicTarget>(d2d, 13)(d2d, bitmap, properties, out target));
            var black = new ColorF { A = 1 };
            Marshal.ThrowExceptionForHR(Method<CreateSolidBrush>(target, 8)(target, black, 0, out brush));
            var origin = new PointF { X = (side - metrics.Width) / 2 - metrics.Left, Y = (side - metrics.Height) / 2 - metrics.Top };
            Method<BeginDraw>(target, 48)(target);
            Method<Clear>(target, 47)(target, default);
            Method<DrawLayout>(target, 28)(target, origin, layout, brush, 4); // D2D1_DRAW_TEXT_OPTIONS_ENABLE_COLOR_FONT
            Marshal.ThrowExceptionForHR(Method<EndDraw>(target, 49)(target, 0, 0));

            var pixels = new byte[side * stride];
            Marshal.ThrowExceptionForHR(Method<CopyPixels>(bitmap, 7)(bitmap, 0, stride, pixels.Length, pixels));
            // A missing colour glyph can draw in the black fallback brush without returning an error.
            for (int i = 0; i < pixels.Length; i += 4)
            {
                if ((pixels[i] | pixels[i + 1] | pixels[i + 2]) == 0) continue;
                var source = BitmapSource.Create(side, side, 384, 384, PixelFormats.Pbgra32, null, pixels, stride);
                source.Freeze();
                return source;
            }
            return null;
        }
        finally
        {
            foreach (nint item in new[] { brush, target, bitmap, layout, format, dwrite, d2d, wic })
                if (item != 0) Marshal.Release(item);
            CoUninitialize();
        }
    }

    private static T Method<T>(nint self, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(self), slot * IntPtr.Size));

    [StructLayout(LayoutKind.Sequential)]
    private struct TargetProperties { public int Type, Format, Alpha; public float DpiX, DpiY; public int Usage, Level; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Metrics { public float Left, Top, Width, WidthWithTrailingSpace, Height, LayoutWidth, LayoutHeight; public uint BidiDepth, LineCount; }
    [StructLayout(LayoutKind.Sequential)]
    private struct PointF { public float X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct ColorF { public float R, G, B, A; }

    // Slots include IUnknown (0–2) and every inherited method. Delegates use the Windows calling convention.
    private delegate int CreateBitmap(nint self, int width, int height, in Guid pixelFormat, int cache, out nint bitmap); // IWICImagingFactory 17
    private delegate int CopyPixels(nint self, nint rect, int stride, int capacity, [Out] byte[] pixels); // IWICBitmapSource 7
    private delegate int CreateWicTarget(nint self, nint bitmap, in TargetProperties properties, out nint target); // ID2D1Factory 13
    private delegate int CreateSolidBrush(nint self, in ColorF color, nint properties, out nint brush); // ID2D1RenderTarget 8
    private delegate void DrawLayout(nint self, PointF origin, nint layout, nint brush, int options); // ID2D1RenderTarget 28
    private delegate void Clear(nint self, in ColorF color); // ID2D1RenderTarget 47
    private delegate void BeginDraw(nint self); // ID2D1RenderTarget 48
    private delegate int EndDraw(nint self, nint tag1, nint tag2); // ID2D1RenderTarget 49
    private delegate int CreateTextFormat(nint self, [MarshalAs(UnmanagedType.LPWStr)] string font, nint collection,
        int weight, int style, int stretch, float size, [MarshalAs(UnmanagedType.LPWStr)] string locale, out nint format); // IDWriteFactory 15
    private delegate int CreateTextLayout(nint self, [MarshalAs(UnmanagedType.LPWStr)] string text, int length, nint format,
        float width, float height, out nint layout); // IDWriteFactory 18
    private delegate int SetWordWrapping(nint self, int wrapping); // IDWriteTextFormat 5
    private delegate int GetMetrics(nint self, out Metrics metrics); // IDWriteTextLayout 60

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int CoInitializeEx(nint reserved, uint flags);
    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern void CoUninitialize();
    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);
    [DllImport("d2d1.dll", ExactSpelling = true)]
    private static extern int D2D1CreateFactory(int type, in Guid iid, nint options, out nint factory);
    [DllImport("dwrite.dll", ExactSpelling = true)]
    private static extern int DWriteCreateFactory(int type, in Guid iid, out nint factory);
}

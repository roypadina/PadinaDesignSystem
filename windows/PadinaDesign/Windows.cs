using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PadinaDesign;

/// <summary>A window with Windows' own title bar, in the header's colour, so the page's colours start at its top edge.</summary>
public class PDWindow : Window
{
    public PDWindow(string title, UIElement content, double width, double height = 0, bool resizes = true)
    {
        (Title, Content) = (title, content);
        if (PDLook.AppIcon is not null) Icon = PDLook.AppIcon;
        SetResourceReference(BackgroundProperty, PDColor.Window);
        FontFamily = PDFont.TextFamily;
        FontSize = 14;
        UseLayoutRounding = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (height <= 0)
        {
            (SizeToContent, ResizeMode) = (SizeToContent.WidthAndHeight, ResizeMode.NoResize);
            Content = new Border { Child = content, Width = width };
        }
        else
        {
            var room = SystemParameters.WorkArea;
            (Width, Height) = (Math.Min(width, room.Width), Math.Min(height, room.Height));
            (MinWidth, MinHeight) = (Math.Min(width * 0.8, room.Width), Math.Min(420, room.Height));
            if (!resizes) ResizeMode = ResizeMode.CanMinimize;
        }
        SourceInitialized += (_, _) => Paint();
        PDLook.Changed += Paint;
        Closed += (_, _) => PDLook.Changed -= Paint;
    }

    private void Paint() => Native.TitleBar(this);

    /// <summary>On screen and in front, also when it was minimised.</summary>
    public void Bring()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>"Are you sure?": what will happen, and the button that does it. Escape is no.</summary>
    public static bool Ask(Window? owner, string title, string text, string yes, bool danger = false, string no = "Cancel")
    {
        PDWindow? w = null;
        var ok = false;
        var cancel = new PDButton(no, () => w!.Close(), "Close and change nothing (Esc)").Cancel();
        var go = new PDButton(yes, () => { ok = true; w!.Close(); }, text, danger ? PDButtonKind.Danger : PDButtonKind.Filled);
        if (danger) cancel.IsDefault = true; else go.IsDefault = true;
        w = new PDWindow(PDLook.AppName, new PDSetupSheet(title, text, null, [cancel, go]), 420) { Owner = owner, ShowInTaskbar = owner is null, WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner };
        w.Loaded += (_, _) => (danger ? cancel : go).Focus();
        w.ShowDialog();
        return ok;
    }

    /// <summary>Something to read, and OK.</summary>
    public static void Tell(Window? owner, string title, string text)
    {
        PDWindow? w = null;
        var ok = new PDButton("OK", () => w!.Close(), "Close (Enter)", PDButtonKind.Filled) { IsDefault = true, IsCancel = true };
        w = new PDWindow(PDLook.AppName, new PDSetupSheet(title, text, null, [ok]), 460) { Owner = owner };
        w.ShowDialog();
    }
}

/// <summary>The panel over the tray: no title bar, at the screen's lower right corner like Windows' own; a click anywhere else, Escape or another window closes it.</summary>
public class PDPanelWindow : Window
{
    private bool _closing;

    /// <param name="height">At most; the screen may be lower.</param>
    public PDPanelWindow(double width, double height)
    {
        (Width, Height) = (width, height);
        Title = PDLook.AppName;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        UseLayoutRounding = true;
        FontFamily = PDFont.TextFamily;
        FontSize = 14;
        WindowStartupLocation = WindowStartupLocation.Manual;
        SetResourceReference(BackgroundProperty, PDColor.Window);
        SourceInitialized += (_, _) => Native.Rounded(this);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || Keyboard.FocusedElement is MenuItem) return;
            e.Handled = true;
            Close();
        };
        Deactivated += (_, _) => { if (StaysOpen?.Invoke() != true) Close(); };
    }

    /// <summary>true while it must not close by itself: a question of its own is open.</summary>
    public Func<bool>? StaysOpen { get; init; }

    protected override void OnClosing(CancelEventArgs e)
    {
        _closing = true;
        base.OnClosing(e);
    }

    public new void Close()
    {
        if (!_closing) base.Close();
    }

    public void ShowAtTray()
    {
        var room = SystemParameters.WorkArea;
        Height = Math.Min(Height, room.Height - 24);
        (Left, Top) = (room.Right - Width - 12, room.Bottom - Height - 12);
        Show();
        Activate();
        Native.Front(this);
    }
}

/// <summary>
/// The tray icon. A click calls <c>click</c>, a right click (or the menu key) opens <c>menu</c>. Dispose it, or the icon stays until the pointer passes.
/// </summary>
public sealed class PDTray : IDisposable
{
    private readonly System.Windows.Forms.NotifyIcon _icon = new();
    private readonly Func<IEnumerable<PDMenuEntry?>> _menu;
    private Window? _anchor;

    public PDTray(System.Drawing.Icon icon, Action click, Func<IEnumerable<PDMenuEntry?>> menu)
    {
        _menu = menu;
        _icon.Icon = icon;
        _icon.Text = PDLook.AppName;
        // Down, not up: the panel that this click closes (it loses the focus on the way down) must not open again.
        var closedAt = DateTime.MinValue;
        _icon.MouseDown += (_, e) => { if (e.Button == System.Windows.Forms.MouseButtons.Left) closedAt = PanelClosed; };
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == System.Windows.Forms.MouseButtons.Right) OpenMenu();
            else if (e.Button == System.Windows.Forms.MouseButtons.Left && DateTime.UtcNow - PanelClosed > TimeSpan.FromMilliseconds(400)) click();
        };
        _icon.Visible = true;
    }

    /// <summary>When the panel last closed: set it in its Closed event.</summary>
    public DateTime PanelClosed { get; set; } = DateTime.MinValue;

    public System.Drawing.Icon Icon { set => _icon.Icon = value; }

    /// <summary>Under the pointer: "NtfyBar, connected". Windows cuts it at 127 letters.</summary>
    public string Tip { set => _icon.Text = value.Length <= 127 ? value : value[..126] + "…"; }

    public void OpenMenu()
    {
        // A menu closes on a click elsewhere only when a window of ours was in front: a tiny one nobody sees.
        _anchor ??= new Window { Width = 1, Height = 1, WindowStyle = WindowStyle.None, AllowsTransparency = true, Opacity = 0, ShowInTaskbar = false, ShowActivated = true, Left = -32000, Top = -32000, Title = PDLook.AppName + " menu" };
        _anchor.Show();
        _anchor.Activate();
        Native.Front(_anchor);
        var menu = PDMenu.Make(_menu());
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        var anchor = _anchor;
        void Away(object? s, EventArgs e) => menu.IsOpen = false;
        anchor.Deactivated += Away;
        menu.Closed += (_, _) =>
        {
            anchor.Deactivated -= Away;
            anchor.Hide();
        };
        menu.IsOpen = true;
        menu.Focus();
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _anchor?.Close();
    }
}

/// <summary>Draws a screen to a PNG file, without a window: for a gallery, tests and pictures of an app with invented data. Also works over ssh.</summary>
public static class PDPicture
{
    /// <param name="title">Draws a title bar over it, as Windows would.</param>
    /// <param name="height">0: as high as the content.</param>
    public static void Save(FrameworkElement content, string path, double width, double height = 0, double scale = 2, string? title = null, bool rounded = false)
    {
        PDLook.Still = true;
        FrameworkElement all = title is null ? content : PD.Fill(content, top: Bar(title, height > 0));
        var root = new Border { Child = all, Width = width, UseLayoutRounding = true };
        if (height > 0) root.Height = height;
        root.SetResourceReference(Border.BackgroundProperty, PDColor.Window);
        TextOptions.SetTextFormattingMode(root, TextFormattingMode.Ideal);
        // A source that is never shown: Loaded runs, and what an open window would have done happens.
        using var source = new HwndSource(new HwndSourceParameters("picture") { Width = 10, Height = 10, WindowStyle = unchecked((int)0x80000000), PositionX = -32000, PositionY = -32000 }) { RootVisual = root };
        root.Measure(new Size(width, height > 0 ? height : double.PositiveInfinity));
        var size = new Size(width, height > 0 ? height : Math.Ceiling(root.DesiredSize.Height));
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        root.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        if (rounded) root.Clip = new RectangleGeometry(new Rect(size), PDRadius.Window, PDRadius.Window);
        var picture = new RenderTargetBitmap((int)Math.Round(size.Width * scale), (int)Math.Round(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(picture));
        using var file = File.Create(path);
        png.Save(file);
    }

    private static Border Bar(string title, bool resizes)
    {
        var buttons = PD.H(0, (resizes ? new[] { "\uE921", "\uE922", "\uE8BB" } : ["\uE8BB"]).Select(g => (UIElement)new Border { Width = 46, Child = PD.Icon(g, 10) }).ToArray());
        var icon = PDLook.AppIcon is null ? null : new Image { Source = PDLook.AppIcon, Width = 16, Height = 16 }.Margin(12, 0, 8);
        return new Border { Height = 32, Child = PD.Fill(PD.Text(title, PDFont.Small), left: icon, right: buttons) }.Color(Border.BackgroundProperty, PDColor.HeroTop);
    }
}

internal static class Native
{
    public static void TitleBar(Window w)
    {
        var handle = new WindowInteropHelper(w).Handle;
        if (handle == 0) return;
        Set(handle, 20, PDLook.Dark ? 1 : 0);  // DWMWA_USE_IMMERSIVE_DARK_MODE
        // Windows 11 only; Windows 10 keeps its plain bar. A contrast theme keeps the user's own.
        var plain = PDLook.HighContrast;
        Set(handle, 35, plain ? -1 : Bgr(PDColor.HeroTop));  // DWMWA_CAPTION_COLOR
        Set(handle, 36, plain ? -1 : Bgr(PDColor.Ink));      // DWMWA_TEXT_COLOR
    }

    public static void Rounded(Window w)
    {
        var handle = new WindowInteropHelper(w).Handle;
        Set(handle, 33, 2);  // DWMWA_WINDOW_CORNER_PREFERENCE: round, with the shadow that belongs to it
        Set(handle, 34, PDLook.HighContrast ? -1 : Bgr(PDColor.Stroke));  // DWMWA_BORDER_COLOR
    }

    public static void Front(Window w) => SetForegroundWindow(new WindowInteropHelper(w).Handle);

    private static int Bgr(string key)
    {
        var c = ((SolidColorBrush)Application.Current.FindResource(key)).Color;
        return c.R | c.G << 8 | c.B << 16;
    }

    private static void Set(nint handle, int what, int value) => _ = DwmSetWindowAttribute(handle, what, ref value, sizeof(int));

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint hwnd);
}

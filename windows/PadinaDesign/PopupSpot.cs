using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace PadinaDesign;

/// <summary>The place of one logical notification, even when its window changes. Use on the UI thread.</summary>
public sealed class PDPopupSpot
{
    private readonly Func<IReadOnlyList<PopupScreen>> _screens = Displays;
    private readonly DispatcherTimer _watch = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
    private PopupAnchor? _saved;
    private PDPixels? _normal;
    private Window? _window;
    private Action<bool>? _dragging;
    private Func<bool>? _menuOpen;
    private Func<DependencyObject, bool>? _blocksDrag;
    private PopupInset _inset;
    private Press? _press;
    private PopupPoint _pointer;
    private PDPixels? _dragFrame;
    private bool _captured, _capturing, _swallowUp;

    private sealed record Press(PopupPoint At, PopupPoint Grab, double Scale, PDPixels Frame, bool Promoted);

    public PDPopupSpot() => _watch.Tick += (_, _) => Watch();

    internal PDPopupSpot(PopupScreen screen, PopupPoint anchor) : this()
    {
        _screens = () => [screen];
        _saved = new(screen.Device, anchor);
    }

    public bool IsMoved => Screen is not null;
    public bool IsDragging { get; private set; }

    /// <summary>The saved screen's work area in its own units. Use its size before measuring the window.</summary>
    public Rect? Room => Screen is { } screen
        ? new Rect(screen.Work.X / screen.Scale, screen.Work.Y / screen.Scale, screen.Work.Width / screen.Scale, screen.Work.Height / screen.Scale)
        : null;

    internal PopupHome Home { get; set; }
    internal PopupScreen? Screen => _saved is { } saved ? FindScreen(saved) : null;

    private PopupScreen? FindScreen(PopupAnchor saved)
    {
        var screen = PopupGeometry.Find(_screens(), saved.Device);
        if (screen is null) _saved = null;
        return screen;
    }

    /// <summary>Forgets where the window was dropped. The next layout uses its normal place.</summary>
    public void Reset() => _saved = null;

    /// <summary>Connects a borderless window. The inset is the clear margin around the card in WPF units.</summary>
    /// <param name="menuOpen">For a window that opens its own menus, reports whether one is open.</param>
    /// <param name="blocksDrag">Called on the pressed element and its ancestors. Return true for the window's own selection controls.</param>
    public void Attach(Window window, Action<bool>? dragging = null, Thickness inset = default, Func<bool>? menuOpen = null,
        Func<DependencyObject, bool>? blocksDrag = null)
    {
        window.VerifyAccess();
        Detach();
        (_window, _dragging, _menuOpen, _blocksDrag) = (window, dragging, menuOpen, blocksDrag);
        Home = PopupHome.Card;
        _inset = new(inset.Left, inset.Top, inset.Right, inset.Bottom);
        _normal = null;
        window.AddHandler(Mouse.PreviewMouseDownEvent, (MouseButtonEventHandler)Down, true);
        window.AddHandler(Mouse.PreviewMouseUpEvent, (MouseButtonEventHandler)Up, true);
        window.AddHandler(Mouse.PreviewMouseMoveEvent, (MouseEventHandler)Move, true);
        window.AddHandler(Mouse.LostMouseCaptureEvent, (MouseEventHandler)LostCapture, true);
        window.IsVisibleChanged += VisibilityChanged;
        window.DpiChanged += DpiChanged;
        window.Closed += Closed;
    }

    /// <summary>Disconnects the window, keeping the place for its replacement.</summary>
    public void Detach()
    {
        if (_window is not { } window) return;
        window.VerifyAccess();
        window.RemoveHandler(Mouse.PreviewMouseDownEvent, (MouseButtonEventHandler)Down);
        window.RemoveHandler(Mouse.PreviewMouseUpEvent, (MouseButtonEventHandler)Up);
        window.RemoveHandler(Mouse.PreviewMouseMoveEvent, (MouseEventHandler)Move);
        window.RemoveHandler(Mouse.LostMouseCaptureEvent, (MouseEventHandler)LostCapture);
        window.IsVisibleChanged -= VisibilityChanged;
        window.DpiChanged -= DpiChanged;
        window.Closed -= Closed;
        var notify = _dragging;
        var wasDragging = IsDragging;
        Stop();
        (_window, _dragging, _menuOpen, _blocksDrag, _swallowUp) = (null, null, null, null, false);
        if (wasDragging) notify?.Invoke(false);
    }

    internal bool AttachedTo(Window window) => _window == window;
    internal void Detach(Window window) { if (AttachedTo(window)) Detach(); }

    /// <summary>Returns the frame for this layout. Pass the scale that was used for the normal frame, such as 1.5 for 144 DPI.</summary>
    public PDPixels Place(PDPixels normal, double normalScale)
    {
        if (!double.IsFinite(normalScale) || normalScale <= 0) throw new ArgumentOutOfRangeException(nameof(normalScale));
        _normal = normal;
        if (_dragFrame is { } dragging) return dragging;
        return Screen is { } screen ? Frame(screen, normal.Width / normalScale, normal.Height / normalScale) ?? normal : normal;
    }

    internal void SetHome(PDPixels normal) => _normal = normal;

    internal PDPixels? Frame(PopupScreen screen, double width, double height)
    {
        if (_saved is not { } saved) return null;
        var restored = PopupGeometry.Restore(saved, screen, width, height, _inset);
        return PopupGeometry.Fits(restored, screen.Work) ? restored : null;
    }

    private void Down(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || _window is not { } window) return;
        End(snap: false);
        _swallowUp = false;
        if (_menuOpen?.Invoke() == true || Mouse.Captured is MenuBase || Excluded(e.OriginalSource as DependencyObject)) return;
        var handle = new WindowInteropHelper(window).Handle;
        if (!GetWindowRect(handle, out var bounds)) return;
        var pointer = AtEvent(window, e);
        var scale = WindowScale(handle);
        if (!PopupGeometry.OnCard(bounds.Frame, pointer, _inset, scale)) return;
        _press = new(pointer, PopupGeometry.Grab(bounds.Frame, pointer, scale), scale, bounds.Frame, e.StylusDevice is not null);
        _watch.Start();
    }

    private bool Excluded(DependencyObject? source)
    {
        for (var part = source; part is not null; part = part switch
        {
            Visual or Visual3D => VisualTreeHelper.GetParent(part),
            FrameworkContentElement content => content.Parent,
            ContentElement content => ContentOperations.GetParent(content),
            _ => null,
        })
            if (part is ScrollBar or Thumb or Slider or PasswordBox or Selector or MenuBase or MenuItem or
                RepeatButton or ButtonBase { ClickMode: not ClickMode.Release } || _blocksDrag?.Invoke(part) == true) return true;
        return false;
    }

    private void Move(object sender, MouseEventArgs e)
    {
        if (_press is null || _capturing || _window is not { } window || e.LeftButton != MouseButtonState.Pressed) return;
        DragTo(AtEvent(window, e));
        if (_swallowUp) e.Handled = true;
    }

    private void Up(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (_press is not null && _window is { } window) DragTo(AtEvent(window, e));
        if (_swallowUp) e.Handled = true;
        End(snap: true);
        _swallowUp = false;
    }

    private static PopupPoint AtEvent(Window window, MouseEventArgs e)
    {
        var p = window.PointToScreen(e.GetPosition(window));
        return new(p.X, p.Y);
    }

    // A window that leaves the keys elsewhere may miss mouse messages outside its HWND.
    private void Watch()
    {
        if (!GetCursorPos(out var at)) { End(snap: false); return; }
        const int SwapButton = 23;
        if (_press?.Promoted == true)
        {
            if (Mouse.LeftButton != MouseButtonState.Pressed) End(snap: true);
            return;
        }
        SampleMouse(at.Point, GetAsyncKeyState(GetSystemMetrics(SwapButton) == 0 ? 1 : 2) < 0);
    }

    internal void SampleMouse(PopupPoint at, bool held)
    {
        // A queued release may reach WPF after the watch sees the button go up.
        DragTo(at);
        if (!held) End(snap: true);
    }

    private void DragTo(PopupPoint at, bool dpiChanged = false)
    {
        if (_press is not { } press || _window is not { } window || _menuOpen?.Invoke() == true) return;
        var began = !IsDragging;
        if (began ? !PopupGeometry.PassedThreshold(press.At, at, press.Scale) : !dpiChanged && at == _pointer) return;
        if (PopupGeometry.Nearest(_screens(), at) is not { } screen) return;
        var handle = new WindowInteropHelper(window).Handle;
        if (ReadScreen(MonitorFromWindow(handle, 2)) is { } current && current.Device == screen.Device)
            screen = screen with { Scale = WindowScale(handle) };
        _pointer = at;
        var frame = PopupGeometry.Drag(at, press.Grab, press.Frame.Width / press.Scale, press.Frame.Height / press.Scale, screen);
        _saved = PopupGeometry.Save(frame, screen, _inset);
        _dragFrame = frame;
        if (began)
        {
            IsDragging = _swallowUp = true;
            // WPF answers with a move at the last place it knows, which is behind when the watch saw the pointer first.
            _capturing = true;
            try { _captured = Mouse.Capture(window); }
            finally { _capturing = false; }
            if (!_captured && Mouse.Captured is DependencyObject child && Window.GetWindow(child) == window) Mouse.Capture(null);
            _dragging?.Invoke(true);
        }
        if (_window == window && IsDragging) MoveWindow(handle, frame);
    }

    private void DpiChanged(object sender, DpiChangedEventArgs e)
    {
        if (!IsDragging || sender is not Window window) return;
        window.Dispatcher.InvokeAsync(() =>
        {
            if (_window != window || !IsDragging) return;
            // Let WPF lay out at the new DPI before putting the grab point back.
            window.UpdateLayout();
            DragTo(_pointer, dpiChanged: true);
        }, DispatcherPriority.Loaded);
    }

    private void LostCapture(object sender, MouseEventArgs e)
    {
        if (_captured && ReferenceEquals(e.OriginalSource, _window)) End(snap: false);
    }

    private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender == _window && e.NewValue is false) End(snap: false);
    }

    private void Closed(object? sender, EventArgs e) { if (sender is Window window) Detach(window); }

    private void End(bool snap)
    {
        var wasDragging = IsDragging;
        var normal = _normal ?? _press?.Frame;
        var window = _window;
        var home = snap && _dragFrame is { } frame && normal is { } at && Screen is { } screen &&
            ReadScreen(MonitorFromRect(Edges.Of(at), 2)) is { } normalScreen &&
            PopupGeometry.NearHome(frame, screen, at, normalScreen, _inset, Home);
        Stop();
        if (home && window is not null && normal is { } target)
        {
            Reset();
            MoveWindow(new WindowInteropHelper(window).Handle, target);
        }
        if (wasDragging) _dragging?.Invoke(false);
    }

    private void Stop()
    {
        var captured = _captured;
        IsDragging = _captured = false;
        (_press, _dragFrame) = (null, null);
        _watch.Stop();
        if (captured && _window is not null && ReferenceEquals(Mouse.Captured, _window)) Mouse.Capture(null);
    }

    internal static PDPixels? Bounds(Window window) =>
        GetWindowRect(new WindowInteropHelper(window).Handle, out var bounds) ? bounds.Frame : null;

    internal static double PrimaryScale => ScaleOf(MonitorFromPoint(default, 1));

    private static double WindowScale(nint handle) => GetDpiForWindow(handle) is var dpi and > 0 ? dpi / 96.0 : 1;
    private static double ScaleOf(nint monitor) => PDScreen.ScaleOf(monitor);

    internal static void MoveWindow(nint handle, PDPixels frame)
    {
        const uint NoActivateOrReorder = 0x10 | 0x4;
        // WPF can apply Windows' suggested rectangle during the first move to a different DPI.
        for (var i = 0; i < 2; i++)
        {
            if (GetWindowRect(handle, out var now) && now.Frame == frame) return;
            if (!SetWindowPos(handle, 0, frame.X, frame.Y, frame.Width, frame.Height, NoActivateOrReorder)) return;
        }
    }

    private static List<PopupScreen> Displays()
    {
        var screens = new List<PopupScreen>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            if (ReadScreen(monitor) is { } screen) screens.Add(screen);
            return true;
        }, 0);
        return screens;
    }

    private static PopupScreen? ReadScreen(nint monitor)
    {
        var info = new Info { Size = Marshal.SizeOf<Info>() };
        return monitor != 0 && GetMonitorInfoW(monitor, ref info) && info.Work.Right > info.Work.Left && info.Work.Bottom > info.Work.Top
            ? new(info.Device, info.All.Frame, info.Work.Frame, ScaleOf(monitor))
            : null;
    }

    [StructLayout(LayoutKind.Sequential)] private struct At
    {
        public int X, Y;
        public readonly PopupPoint Point => new(X, Y);
    }
    [StructLayout(LayoutKind.Sequential)] private struct Edges
    {
        public int Left, Top, Right, Bottom;
        public readonly PDPixels Frame => new(Left, Top, Right - Left, Bottom - Top);
        public static Edges Of(PDPixels p) => new() { Left = p.X, Top = p.Y, Right = p.Right, Bottom = p.Bottom };
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct Info
    {
        public int Size;
        public Edges All, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    private delegate bool MonitorCallback(nint monitor, nint dc, nint rect, nint data);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorCallback enumerate, nint data);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool GetMonitorInfoW(nint monitor, ref Info info);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(At point, uint otherwise);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint handle, uint otherwise);
    [DllImport("user32.dll")] private static extern nint MonitorFromRect(in Edges bounds, uint otherwise);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out At at);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint handle, out Edges bounds);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int metric);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint handle);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint handle, nint after, int x, int y, int width, int height, uint flags);
}

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;

namespace PadinaDesign;

/// <summary>The room for windows, in the units of <see cref="Window.Left"/>. <c>SystemParameters.WorkArea</c> goes wrong after a scale change: it divides by the scale the app started with.</summary>
public static class PDScreen
{
    /// <summary>The work area, without the taskbar, of the screen the window stands on; of the main one without a window, or before it has a handle.</summary>
    public static Rect Room(Window? window = null) => MadeUp ??
        (window is not null && new WindowInteropHelper(window).Handle is var handle and not 0
            ? Of(MonitorFromWindow(handle, Nearest)) : Of(MonitorFromPoint(default, Primary)));

    /// <summary>Where Windows centres a new window: the screen with the pointer.</summary>
    internal static Rect RoomAtPointer() => MadeUp is { } room ? room : GetCursorPos(out var at) ? Of(MonitorFromPoint(at, Nearest)) : Room();

    /// <summary>For tests: another work area than the real one. Null again afterwards.</summary>
    public static Rect? MadeUp { get; set; }

    /// <summary>For tests, with a window that is shown: what of it nobody can reach. Its edges outside the room, and controls that are cut off and not in anything that scrolls.</summary>
    public static IReadOnlyList<string> Unreachable(Window window)
    {
        window.UpdateLayout();
        var (room, found) = (Room(window), new List<string>());
        var at = new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight);
        if (at.Left < room.Left - 1 || at.Top < room.Top - 1 || at.Right > room.Right + 1 || at.Bottom > room.Bottom + 1) found.Add($"the window {at} in {room}");
        // Not the page itself: one that is too high for the window says that it has the height it wanted.
        var frame = (FrameworkElement)VisualTreeHelper.GetParent((Visual)window.Content);
        var whole = new Rect(-1, -1, frame.ActualWidth + 2, frame.ActualHeight + 2);
        Look(frame);
        return found;

        void Look(DependencyObject from)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
            {
                if (VisualTreeHelper.GetChild(from, i) is not UIElement { IsVisible: true } child || child is ScrollViewer { ScrollableHeight: > 0 } or ScrollViewer { ScrollableWidth: > 0 }) continue;
                if (child is ButtonBase or TextBoxBase or PasswordBox or Selector && !whole.Contains(child.TransformToAncestor(frame).TransformBounds(new Rect(child.RenderSize))))
                    found.Add($"{child.GetType().Name} \"{AutomationProperties.GetName(child)}\"");
                Look(child);
            }
        }
    }

    private static Rect Of(nint monitor)
    {
        var info = new Info { Size = Marshal.SizeOf<Info>() };
        if (!GetMonitorInfoW(monitor, ref info) || GetDpiForMonitor(monitor, 0, out var dpi, out _) != 0 || dpi == 0) return SystemParameters.WorkArea;
        return InUnits(info.Work.Left, info.Work.Top, info.Work.Right, info.Work.Bottom, dpi);
    }

    internal static Rect InUnits(int left, int top, int right, int bottom, uint dpi)
    {
        var scale = dpi / 96.0;
        return new Rect(left / scale, top / scale, (right - left) / scale, (bottom - top) / scale);
    }

    internal static double ScaleOf(nint monitor) => GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1;

    private const uint Primary = 1, Nearest = 2;
    [StructLayout(LayoutKind.Sequential)] private struct At { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Edges { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Info { public int Size; public Edges All, Work; public uint Flags; }

    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint window, uint otherwise);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(At at, uint otherwise);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetCursorPos(out At at);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetMonitorInfoW(nint monitor, ref Info info);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int kind, out uint x, out uint y);
}

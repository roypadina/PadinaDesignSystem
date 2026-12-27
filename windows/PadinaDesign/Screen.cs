using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace PadinaDesign;

/// <summary>The room for windows, in the units of <see cref="Window.Left"/>. <c>SystemParameters.WorkArea</c> goes wrong after a scale change: it divides by the scale the app started with.</summary>
public static class PDScreen
{
    /// <summary>The work area, without the taskbar, of the screen the window stands on; of the main one without a window, or before it has a handle.</summary>
    public static Rect Room(Window? window = null) =>
        window is not null && new WindowInteropHelper(window).Handle is var handle and not 0
            ? Of(MonitorFromWindow(handle, Nearest)) : Of(MonitorFromPoint(default, Primary));

    /// <summary>Where Windows centres a new window: the screen with the pointer.</summary>
    internal static Rect RoomAtPointer() => GetCursorPos(out var at) ? Of(MonitorFromPoint(at, Nearest)) : Room();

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

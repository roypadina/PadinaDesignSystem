using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PadinaKit;

/// <summary>Desktop facts used to avoid interrupting work, presentation or a call.</summary>
public sealed record DesktopQuietState(double IdleSeconds, bool Locked, bool FullScreenOrPresenting,
    bool MicInUse, bool MouseDown)
{
    /// <summary>The user is at the PC and settled.</summary>
    public bool Settled => IdleSeconds is > 2 and < 10 && !Locked && !FullScreenOrPresenting && !MicInUse && !MouseDown;
}

/// <summary>Reads the desktop's current activity and availability.</summary>
public static class DesktopQuiet
{
    /// <summary>Reads time since input, desktop state, microphone use and mouse button state.</summary>
    public static DesktopQuietState Read()
    {
        int state = SHQueryUserNotificationState(out var value) >= 0 ? value : 0;
        return new DesktopQuietState(SecondsSinceInput(), state == 1 || !InputDesktopAvailable(),
            state is 2 or 3 or 4 or 7, MicrophoneInUse(), MouseDown());
    }

    internal static double SecondsSinceInput()
    {
        var input = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
        return GetLastInputInfo(ref input) ? unchecked((uint)Environment.TickCount - input.Time) / 1000.0 : double.PositiveInfinity;
    }

    internal static bool MicrophoneInUse()
    {
        const string path = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";
        try
        {
            using var mic = Registry.CurrentUser.OpenSubKey(path);
            if (mic is null) return false;
            using var desktop = mic.OpenSubKey("NonPackaged");
            return AnyActive(mic) || (desktop is not null && AnyActive(desktop));
        }
        catch (Exception e) when (KitFiles.IsFileError(e)) { return false; }
    }

    private static bool AnyActive(RegistryKey group)
    {
        foreach (var name in group.GetSubKeyNames())
        {
            using var entry = group.OpenSubKey(name);
            if (entry?.GetValue("LastUsedTimeStart") is long start && start > 0 &&
                entry.GetValue("LastUsedTimeStop") is 0L) return true;
        }
        return false;
    }

    private static bool MouseDown() => GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 ||
        GetAsyncKeyState(4) < 0 || GetAsyncKeyState(5) < 0 || GetAsyncKeyState(6) < 0;

    private static bool InputDesktopAvailable()
    {
        const uint readObjects = 1;
        var desktop = OpenInputDesktop(0, false, readObjects);
        if (desktop == 0) return false;
        CloseDesktop(desktop);
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput { public uint Size, Time; }

    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetLastInputInfo(ref LastInput input);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")] private static extern nint OpenInputDesktop(uint flags, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint access);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseDesktop(nint desktop);
}

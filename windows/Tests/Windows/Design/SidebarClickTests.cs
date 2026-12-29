using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using PadinaDesign;

namespace PadinaKit.Tests;

/// <summary>
/// A click on a page in the Settings sidebar must not leave the mouse with the window: a screen reader could not close it then.
/// It moves the real pointer, so it runs only where nobody works: in CI, or with KIT_CLICKS=1.
/// </summary>
public sealed class SidebarClickTests
{
    // Two pages whose groups are listed in the sidebar (three or more), two without.
    private static readonly (string Title, int Groups)[] Pages = [("General", 4), ("Alerts", 3), ("Profiles", 0), ("Log", 1)];

    public static TheoryData<string, string> Ways()
    {
        var ways = new TheoryData<string, string>();
        foreach (var from in Pages)
            foreach (var to in Pages)
                if (from != to) ways.Add(from.Title, to.Title);
        return ways;
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public void AClickOnAPageLeavesTheMouseFree(string from, string to)
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("CI") == "true" || Environment.GetEnvironmentVariable("KIT_CLICKS") == "1", "moves the real pointer");
        Sta.Run(() =>
        {
            PDLook.Start(Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }, "Harbor", dark: false);
            var settings = new PDSettings([.. Pages.Select(page => new PDPage(page.Title, PDGlyph.Add,
                () => new PDPane([.. Enumerable.Range(1, page.Groups).Select(i => (UIElement)new PDGroup($"{page.Title} {i}", new PDBlock(new Border { Height = 40 })))])))], from);
            var window = new PDWindow("Settings", settings, 780, 560) { Topmost = true };
            window.Show();
            window.Activate();
            Pump(150);
            try
            {
                var row = Under<ListBoxItem>(settings).First(item => AutomationProperties.GetName(item) == to);
                var point = row.PointToScreen(new Point(row.ActualWidth / 2, row.ActualHeight / 2));
                SetCursorPos((int)point.X, (int)point.Y);
                Pump(50);
                Button(0x2);
                Button(0x4);
                Pump(300);
                Assert.Equal(to, settings.Open);
                Assert.Null(Mouse.Captured);
                Assert.Equal(0, GetCapture());

                // As a screen reader does it: from another thread.
                var handle = new WindowInteropHelper(window).Handle;
                var close = Task.Run(() => ((WindowPattern)AutomationElement.FromHandle(handle).GetCurrentPattern(WindowPattern.Pattern)).Close(), TestContext.Current.CancellationToken);
                for (var i = 0; i < 60 && window.IsVisible; i++) Pump(50);
                Assert.False(window.IsVisible);
                Assert.Null(close.Exception);
            }
            finally { if (window.IsVisible) window.Close(); }
        });
    }

    private static IEnumerable<T> Under<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) yield return found;
            foreach (var deeper in Under<T>(child)) yield return deeper;
        }
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private static void Button(uint what)
    {
        var input = new Input { Mouse = new MouseInput { Flags = what } };
        Assert.Equal(1u, SendInput(1, ref input, Marshal.SizeOf<Input>()));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public MouseInput Mouse; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput { public int X, Y; public uint Data, Flags, Time; public nint Extra; }

    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, ref Input input, int size);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern nint GetCapture();
}

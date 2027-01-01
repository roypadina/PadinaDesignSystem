using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using PadinaDesign;

namespace PadinaKit.Tests;

public sealed class PopupMoveTests
{
    [Fact]
    public void ButtonDragDoesNotClickAndLeavesTheKeysWithTheForegroundWindow() => Run(() =>
    {
        var input = new TextBox { Text = "Keyboard focus" };
        var front = new Window { Width = 320, Height = 200, Left = 20, Top = 20, Content = input };
        front.Show();
        front.Activate();
        input.Focus();
        var clicks = 0;
        var spot = new PDPopupSpot();
        var popup = PDPopup.Show(Notice("Send the note") with { Buttons = [new("Send", () => clicks++, Keeps: true)] }, spot: spot);
        try
        {
            var window = Find("Send the note");
            var button = Under<PDButton>(window).Single(b => AutomationProperties.GetName(b) == "Send");
            var before = Bounds(window);
            Drag(button, -160, -105);
            Assert.True(spot.IsMoved);
            Assert.NotEqual(before, Bounds(window));
            Assert.Equal(0, clicks);
            Assert.Equal(Handle(front), GetForegroundWindow());
            Assert.Same(input, Keyboard.FocusedElement);

            var p = Middle(button);
            PointAt(p);
            Held(() => PointAt(new(p.X - Math.Round(3 * VisualTreeHelper.GetDpi(button).DpiScaleX), p.Y)));
            Assert.Equal(1, clicks);
            Assert.Null(Mouse.Captured);

            var handle = Handle(window);
            var invoke = Task.Run(() =>
            {
                var element = AutomationElement.FromHandle(handle).FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.NameProperty, "Send"));
                Assert.NotNull(element);
                ((InvokePattern)element.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
            }, TestContext.Current.CancellationToken);
            for (var i = 0; i < 100 && (!invoke.IsCompleted || clicks < 2); i++) Pump(25);
            Assert.True(invoke.IsCompleted);
            invoke.GetAwaiter().GetResult();
            Assert.Equal(2, clicks);
            Assert.Equal(Handle(front), GetForegroundWindow());
            Assert.Same(input, Keyboard.FocusedElement);
        }
        finally { popup.Close(); front.Close(); }
    });

    [Fact]
    public void DraggingABodyLeavesItsClickForTheNextPress() => Run(() =>
    {
        var opens = 0;
        var spot = new PDPopupSpot();
        var popup = PDPopup.Show(Notice("Read the note") with { Clicked = () => opens++ }, spot: spot);
        try
        {
            var title = Title(Find("Read the note"), "Read the note");
            Drag(title, -150, -110);
            Assert.True(spot.IsMoved);
            Assert.Equal(0, opens);
            PointAt(Middle(title));
            Held(() => { });
            Assert.Equal(1, opens);
        }
        finally { popup.Close(); }
    });

    [Theory]
    [InlineData("link")]
    [InlineData("toggle")]
    [InlineData("menu")]
    [InlineData("release")]
    public void DragConsumesReleaseForEachControl(string kind) => Run(() =>
    {
        var actions = 0;
        var link = new Hyperlink(new Run("Read the message"));
        link.Click += (_, _) => actions++;
        var toggle = new ToggleButton { Content = "Choose this" };
        toggle.Click += (_, _) => actions++;
        var menu = PDMenu.Button(() => { actions++; return [new("Action", () => { })]; });
        var release = new Border { Background = Brushes.Transparent, Height = 30 };
        release.MouseLeftButtonUp += (_, _) => actions++;
        var control = kind switch
        {
            "link" => new TextBlock(link) { HorizontalAlignment = HorizontalAlignment.Left },
            "toggle" => (FrameworkElement)toggle,
            "menu" => menu,
            _ => release,
        };
        var spot = new PDPopupSpot();
        var popup = PDPopup.Show(Notice("Choose a reply") with
        {
            Body = control,
            Buttons = [new("Keep", Keeps: true)],
        }, spot: spot);
        try
        {
            _ = Find("Choose a reply");
            Drag(control, -145, -105);
            Assert.True(spot.IsMoved);
            Assert.Equal(0, actions);
            Assert.False(toggle.IsChecked);
            if (kind == "menu") return;
            PointAt(Middle(control));
            Held(() => { });
            Assert.Equal(1, actions);
        }
        finally { popup.Close(); }
    });

    [Fact]
    public void ALinkCannotClickOnTheReleaseAfterCaptureIsLost() => Run(() =>
    {
        var clicks = 0;
        var link = new Hyperlink(new Run("Open the note"));
        link.Click += (_, _) => clicks++;
        var text = new TextBlock(link) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var window = new Window { Width = 300, Height = 180, Left = 200, Top = 180, WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize, Content = text };
        var spot = new PDPopupSpot();
        spot.Attach(window);
        window.Show();
        window.Activate();
        Pump(100);
        try
        {
            var p = Middle(text);
            PointAt(p);
            Held(() =>
            {
                PointAt(new(p.X + 45, p.Y + 30));
                Assert.True(spot.IsDragging);
                Assert.Same(window, Mouse.Captured);
                Mouse.Capture(null);
                Assert.False(spot.IsDragging);
                Assert.True(spot.IsMoved);
            });
            Assert.Equal(0, clicks);
            PointAt(Middle(text));
            Held(() => { });
            Assert.Equal(1, clicks);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void OwnWindowCanProtectSelectionAndMenusAndLeaveClearPixelsOutsideTheCard() => Run(() =>
    {
        var selection = new Border { Background = Brushes.Transparent, Height = 42 };
        var pressed = 0;
        var repeat = new RepeatButton { Content = "Repeat", Delay = 5000 };
        var press = new Button { Content = "On press", ClickMode = ClickMode.Press };
        repeat.Click += (_, _) => pressed++;
        press.Click += (_, _) => pressed++;
        var face = new Border { Background = Brushes.Transparent, Height = 32 };
        var card = new StackPanel { Children = { selection, repeat, press, face }, Margin = new Thickness(20, 15, 20, 0) };
        var window = new Window { Left = 200, Top = 180, Width = 300, Height = 300, WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize, Topmost = true, Background = Brushes.White, Content = card };
        var spot = new PDPopupSpot();
        var menuOpen = false;
        spot.Attach(window, inset: new(20, 15, 20, 150), menuOpen: () => menuOpen, blocksDrag: part => part == selection);
        window.Show();
        Pump(90);
        try
        {
            var start = Bounds(window);
            Drag(selection, 60, 50);
            Assert.Equal(start, Bounds(window));
            Drag(repeat, 60, 50);
            Drag(press, 60, 50);
            Assert.Equal(2, pressed);
            Assert.Equal(start, Bounds(window));

            PointAt(new(start.Left + 5, start.Top + 30));
            Held(() => PointAt(new(start.Left + 65, start.Top + 70)));
            Assert.Equal(start, Bounds(window));

            menuOpen = true;
            Drag(face, 55, 30);
            Assert.Equal(start, Bounds(window));
            menuOpen = false;
            Drag(face, 55, 30);
            Assert.True(spot.IsMoved);
            Assert.NotEqual(start, Bounds(window));
            Assert.NotNull(spot.Room);

            var normal = new PDPixels(start.Left, start.Top, start.Right - start.Left, start.Bottom - start.Top);
            var placed = spot.Place(normal, VisualTreeHelper.GetDpi(window).DpiScaleX);
            Assert.Equal(Bounds(window).Left, placed.X);
            Assert.Equal(Bounds(window).Top, placed.Y);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void OneJumpStartsTheDragAndTheWorkAreaClampsItWithAnotherWindowInFront() => Run(() =>
    {
        var front = new Window { Width = 450, Height = 260, Left = 0, Top = 0, Topmost = true };
        front.Show();
        front.Activate();
        var spot = new PDPopupSpot();
        var clicks = 0;
        var popup = PDPopup.Show(Notice("Jump from here") with { Clicked = () => clicks++ }, spot: spot);
        try
        {
            var window = Find("Jump from here");
            var home = Bounds(window);
            var room = PDScreen.Room();
            var scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
            PointAt(Middle(Title(window, "Jump from here")));
            Held(() =>
            {
                front.Topmost = false;
                front.Topmost = true;
                PointAt(new(Math.Round(room.Left * scale), Math.Round(room.Top * scale)));
                Assert.True(spot.IsDragging);
                Assert.NotEqual(home, Bounds(window));
            });
            Assert.False(spot.IsDragging);
            Assert.True(spot.IsMoved);
            var at = Bounds(window);
            Assert.InRange(at.Left, Math.Floor(room.Left * scale), Math.Ceiling(room.Left * scale));
            Assert.InRange(at.Top, Math.Floor(room.Top * scale), Math.Ceiling(room.Top * scale));
            Assert.True(at.Right <= Math.Ceiling(room.Right * scale) && at.Bottom <= Math.Ceiling(room.Bottom * scale));
            Assert.Equal(Handle(front), GetForegroundWindow());
            Assert.Equal(0, clicks);
        }
        finally { popup.Close(); front.Close(); }
    });

    [Fact]
    public void TheColumnClosesUpAndAnUpdateAndReplacementKeepTheSpot() => Run(() =>
    {
        var spot = new PDPopupSpot();
        var popup = PDPopup.Show(Notice("One delivery"), spot: spot);
        PDPopup? second = null;
        PDPopupGroup? group = null;
        try
        {
            var window = Find("One delivery");
            var title = Title(window, "One delivery");
            var home = Bounds(window);
            var p = Middle(title);
            Drag(title, -165, -135);
            Assert.True(spot.IsMoved);
            PointAt(Middle(title));
            Held(() =>
            {
                PointAt(new(p.X - 75, p.Y - 55));
                PointAt(new(p.X - 8, p.Y - 8));
            });
            Assert.False(spot.IsMoved);
            Assert.Equal(home, Bounds(window));

            Drag(title, -165, -135);
            var moved = Bounds(window);
            Assert.True(spot.IsMoved);
            second = PDPopup.Show(Notice("Second delivery"));
            Assert.Equal(home.Bottom, Bounds(Find("Second delivery")).Bottom);
            popup.Update(Notice("Checked delivery") with { Body = new Border { Height = 40 } }, now: true);
            Pump(100);
            Assert.Equal(moved.Left, Bounds(window).Left);
            Assert.Equal(moved.Top, Bounds(window).Top);
            Assert.True(Bounds(window).Bottom > moved.Bottom);

            popup.Close();
            group = PDPopupGroup.Show("Deliveries", [new(new PDSign(PDRole.News, PDGlyph.Clock), "One", "Ready.")], spot: spot);
            var replaced = Bounds(Find("Deliveries"));
            Assert.Equal((moved.Left, moved.Top), (replaced.Left, replaced.Top));
        }
        finally { popup.Close(); second?.Close(); group?.Close(); }
    });

    [Fact]
    public void ALongDragOwnsItsFrameWhileANotificationArrivesAndThePanelOpens() => Run(() =>
    {
        var spot = new PDPopupSpot();
        var changes = 0;
        var popup = PDPopup.Show(Notice("Still reading"), seconds: 4, spot: spot);
        PDPopup? arrival = null;
        var panel = new PDPanelWindow(360, 360) { ShowActivated = false, StaysOpen = () => true };
        try
        {
            var window = Find("Still reading");
            var p = Middle(Title(window, "Still reading"));
            PointAt(p);
            Held(() =>
            {
                PointAt(new(p.X - 65, p.Y - 50));
                PointAt(new(p.X - 150, p.Y - 150));
                Assert.True(spot.IsDragging);
                var held = Bounds(window);
                popup.WhenFree(() => changes++);
                popup.Update(Notice("Finished reading"), now: true);
                arrival = PDPopup.Show(Notice("Another delivery"));
                var preview = PDPopup.Preview(Notice("Try a notification"), 0);
                Pump(100);
                Assert.DoesNotContain(Application.Current.Windows.Cast<Window>(), w => w.IsVisible &&
                    Under<TextBlock>(w).Any(t => t.Text == "Try a notification"));
                preview.Close();
                panel.Left = PDScreen.Room().Right - panel.Width - 12;
                panel.Top = PDScreen.Room().Bottom - panel.Height - 12;
                panel.Show();
                Pump(12000);
                Assert.True(spot.IsDragging);
                Assert.True(window.IsVisible);
                Assert.Equal(held, Bounds(window));
                Assert.Equal(0, changes);
                Assert.Equal("Still reading", Title(window, "Still reading").Text);
            });
            Assert.False(spot.IsDragging);
            PointAt(new(10, 10));
            Pump(500);
            Assert.Equal(1, changes);
            Assert.Equal("Finished reading", Title(window, "Finished reading").Text);
        }
        finally { panel.Close(); popup.Close(); arrival?.Close(); }
    });

    private static PDPopupContent Notice(string title) =>
        new(new PDSign(PDRole.News, PDGlyph.Inbox, 44), title) { Text = "Ready for collection." };

    private static void Run(Action test)
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("CI") == "true" || Environment.GetEnvironmentVariable("KIT_CLICKS") == "1", "moves the real pointer");
        Sta.Run(() =>
        {
            PDLook.Start(Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }, "Harbor", dark: false);
            var still = PDLook.Still;
            PDLook.Still = true;
            try { test(); }
            finally { PDLook.Still = still; }
        });
    }

    private static TextBlock Title(Window window, string title) => Under<TextBlock>(window).First(text => text.Text == title);

    private static Window Find(string title)
    {
        Pump(100);
        return Application.Current.Windows.Cast<Window>().Single(w => w.IsVisible && Under<TextBlock>(w).Any(t => t.Text == title));
    }

    private static IEnumerable<T> Under<T>(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) yield return found;
            foreach (var deeper in Under<T>(child)) yield return deeper;
        }
    }

    private static void Drag(FrameworkElement control, int x, int y)
    {
        var p = Middle(control);
        PointAt(p);
        Held(() =>
        {
            PointAt(new(p.X + x / 2, p.Y + y / 2));
            PointAt(new(p.X + x, p.Y + y));
        });
    }

    private static Point Middle(FrameworkElement from) => from.PointToScreen(new(from.ActualWidth / 2, from.ActualHeight / 2));

    private static void Held(Action action)
    {
        InputMouse(GetSystemMetrics(23) == 0 ? 0x2u : 0x8u);
        try { Pump(45); action(); }
        finally { InputMouse(GetSystemMetrics(23) == 0 ? 0x4u : 0x10u); Pump(100); }
    }

    private static void PointAt(Point p)
    {
        const uint MoveVirtualDesktop = 0x8000 | 0x4000 | 1;
        int Axis(double at, int origin, int size) => Math.Clamp((int)Math.Ceiling((at - GetSystemMetrics(origin)) * 65536 / GetSystemMetrics(size)), 0, 65535);
        InputMouse(MoveVirtualDesktop, Axis(p.X, 76, 78), Axis(p.Y, 77, 79));
        Pump(65);
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var now = Dispatcher.CurrentDispatcher;
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Background, (_, _) => frame.Continue = false, now);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private static nint Handle(Window window) => new WindowInteropHelper(window).Handle;

    private static PixelRect Bounds(Window window)
    {
        Assert.True(GetWindowRect(Handle(window), out var at));
        return at;
    }

    private static void InputMouse(uint flags, int x = 0, int y = 0)
    {
        var input = new Input { Mouse = new MouseInput { Flags = flags, X = x, Y = y } };
        Assert.Equal(1u, SendInput(1, ref input, Marshal.SizeOf<Input>()));
    }

    [StructLayout(LayoutKind.Sequential)] private record struct PixelRect(int Left, int Top, int Right, int Bottom);
    [StructLayout(LayoutKind.Sequential)] private struct Input { public uint Type; public MouseInput Mouse; }
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput { public int X, Y; public uint Data, Flags, Time; public nint Extra; }

    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint handle, out PixelRect rect);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, ref Input input, int size);
}

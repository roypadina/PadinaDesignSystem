using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace PadinaDesign;

/// <summary>Why a notification went away.</summary>
public enum PDPopupCloseReason
{
    /// <summary>The user clicked an action.</summary>
    Answered,
    /// <summary>The user clicked Close.</summary>
    Dismissed,
    /// <summary>The notification ran out of time.</summary>
    TimedOut,
    /// <summary>The app closed the notification.</summary>
    AppClosed,
}

/// <summary>A button of a notification. <c>Items</c>: it opens a menu instead ("Allow for…"). <c>Keeps</c>: the notification stays ("Copy ID").</summary>
public sealed record PDPopupButton(string Text, Action? Run = null, PDButtonKind Kind = PDButtonKind.Quiet, string? Glyph = null, IReadOnlyList<PDMenuEntry?>? Items = null, bool Keeps = false);

/// <summary>What a notification says. Only the sign and the title are needed.</summary>
public sealed record PDPopupContent(PDSign Sign, string Title)
{
    /// <summary>One or two lines under the title, from outside or the app's own.</summary>
    public string Text { get; init; } = "";
    /// <summary>"Approval · claude · folder": the kind first in its mark's colour (<see cref="PD.Runs"/>).</summary>
    public UIElement? Line { get; init; }
    /// <summary>A small code or id under it.</summary>
    public string Code { get; init; } = "";
    /// <summary>What a choice means, in a pale box over the buttons.</summary>
    public string Note { get; init; } = "";
    /// <summary>Beside the app's name: "Needs you".</summary>
    public PDPill? Pill { get; init; }
    /// <summary>"+1 more waiting".</summary>
    public string More { get; init; } = "";
    /// <summary>At most one filled.</summary>
    public IReadOnlyList<PDPopupButton> Buttons { get; init; } = [];
}

/// <summary>A notification at the lower right of the primary work area. It leaves keyboard focus with the user's current window.</summary>
public sealed class PDPopup
{
    private const double Width = 400, Edge = 12, Gap = 10;
    private static readonly List<PDPopup> Popups = [];
    private static DispatcherTimer? _check;

    private readonly FrameworkElement _content;
    private readonly TextBlock _announcement;
    private readonly Action<PDPopupCloseReason>? _closed;
    private readonly DispatcherTimer? _timer;
    private Window? _window;
    private TimeSpan _remaining;
    private long _started;
    private bool _finished, _menuOpen;

    private PDPopup(PDPopupContent content, int seconds, Action<PDPopupCloseReason>? closed)
    {
        (_closed, _remaining) = (closed, TimeSpan.FromSeconds(seconds));
        (_content, _announcement) = Card(content, () => Finish(PDPopupCloseReason.Dismissed), action => Finish(PDPopupCloseReason.Answered, action), open => _menuOpen = open);
        if (seconds == 0) return;
        _timer = new DispatcherTimer(DispatcherPriority.Background);
        _timer.Tick += (_, _) =>
        {
            Pause();
            if (_window?.IsMouseOver == true || _menuOpen) return;
            if (_remaining <= TimeSpan.Zero) Finish(PDPopupCloseReason.TimedOut);
            else Resume();
        };
    }

    /// <summary>Shows or queues a notification. Call on the app's UI thread. Zero seconds keeps it open until closed or answered.</summary>
    public static PDPopup Show(PDPopupContent content, int seconds = 0, Action<PDPopupCloseReason>? closed = null)
    {
        Application.Current.Dispatcher.VerifyAccess();
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        var popup = new PDPopup(content, seconds, closed);
        Popups.Add(popup);
        if (_check is null)
        {
            _check = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
            _check.Tick += (_, _) => Reflow();
        }
        _check.Start();
        Reflow();
        return popup;
    }

    /// <summary>Closes a visible or queued notification on the app's UI thread.</summary>
    public void Close()
    {
        _content.Dispatcher.VerifyAccess();
        Finish(PDPopupCloseReason.AppClosed);
    }

    /// <summary>The card without its window, for pictures.</summary>
    public static FrameworkElement MakeContent(PDPopupContent content) => Card(content, () => { }, _ => { }, _ => { }).Content;

    private static (FrameworkElement Content, TextBlock Announcement) Card(PDPopupContent c, Action close, Action<Action> answer, Action<bool> menuOpen)
    {
        var heading = PD.Said(c.Title, PDFont.Headline with { Size = 17 }, lines: 2).Heading(2).Named(c.Text.Length == 0 ? c.Title : $"{c.Title}. {c.Text}");
        AutomationProperties.SetLiveSetting(heading, AutomationLiveSetting.Polite);
        var words = PD.V(2, heading, c.Text.Length > 0 ? PD.Said(c.Text, PDFont.Body, lines: 3) : null, c.Line, c.Code.Length > 0 ? PD.Text(c.Code, PDFont.Code, PDColor.SecondaryInk).Tip(c.Code) : null);
        if (c.Note.Length > 0) words.Children.Add(PD.Box(PD.Text(c.Note, PDFont.Meta, wrap: true), PDColor.Soft, PDRadius.Quote, 11, 7).Margin(0, 6));

        var row = new PDFlow(7, [.. c.Buttons.Select(b =>
        {
            PDButton? button = null;
            button = new PDButton(b.Text, () =>
            {
                if (b.Items is { } items)
                {
                    menuOpen(true);
                    PDMenu.Below(button!, items.Select(i => i is { Run: { } run } ? i with { Run = () => answer(run) } : i), closed: () => menuOpen(false));
                }
                else if (b.Keeps) b.Run?.Invoke();
                else answer(b.Run ?? (() => { }));
            }, b.Text, b.Kind, small: true, glyph: b.Items is null ? b.Glyph : PDGlyph.Down) { Focusable = false };
            return (UIElement)button;
        })]);

        var closeButton = PDButton.OnlyIcon(PDGlyph.Close, "Close", close, PDButtonKind.OnHero, 12);
        closeButton.Focusable = false;
        (closeButton.Width, closeButton.Height) = (28, 26);
        var source = PD.Fill(PD.H(8, PDLook.AppIcon is { } icon ? new Image { Source = icon, Width = 16, Height = 16 } : null, PD.Text(PDLook.AppName, PDFont.Meta, PDColor.SecondaryInk), c.Pill),
            right: PD.H(6, c.More.Length > 0 ? PD.Text(c.More, PDFont.Meta, PDColor.SecondaryInk) : null, closeButton));
        var body = PD.Fill(words, left: new Border { Child = c.Sign, Margin = new Thickness(0, 3, 13, 0) });
        var card = PD.Box(PD.V(0, source, body.Margin(0, 4), c.Buttons.Count > 0 ? row.Margin(0, 12) : null), PDColor.Hero, 0);
        card.Padding = new Thickness(15, 9, 11, 14);
        card.UseLayoutRounding = true;
        return (card, heading);
    }

    private static void Reflow()
    {
        if (Popups.Count == 0 || Application.Current is not { } app || app.Dispatcher.HasShutdownStarted) return;
        var room = SystemParameters.WorkArea;
        var width = Math.Max(0, Math.Min(Width, room.Width - 2 * Edge));
        var available = room.Height - 2 * Edge;
        var heights = new List<double>();
        double used = 0;
        bool? accepts = null;
        foreach (var popup in Popups)
        {
            if (width == 0 || popup._window?.IsVisible != true && !(accepts ??= AcceptsNotifications())) break;
            popup._content.Measure(new Size(width, double.PositiveInfinity));
            var height = Math.Ceiling(popup._content.DesiredSize.Height);
            var next = used + (heights.Count == 0 ? 0 : Gap) + height;
            if (next > available) break;
            used = next;
            heights.Add(height);
        }

        // Keep arrival order when space runs out, and give a hidden popup its remaining time when it returns.
        for (var i = heights.Count; i < Popups.Count; i++)
        {
            Popups[i]._window?.Hide();
            Popups[i].Pause();
        }
        var top = room.Bottom - Edge - used;
        for (var i = 0; i < heights.Count; i++)
        {
            Popups[i].Place(room.Right - Edge - width, top, width, heights[i]);
            top += heights[i] + Gap;
        }
    }

    private void Place(double left, double top, double width, double height)
    {
        var window = _window ??= MakeWindow();
        (window.Left, window.Top, window.Width, window.Height) = (left, top, width, height);
        if (window.IsVisible) return;
        window.Show();
        Resume();
        window.Dispatcher.InvokeAsync(() =>
        {
            if (window.IsVisible)
                UIElementAutomationPeer.CreatePeerForElement(_announcement)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }, DispatcherPriority.Loaded);
    }

    private Window MakeWindow()
    {
        var window = new Window
        {
            Title = PDLook.AppName, Content = _content, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false, Topmost = true,
            Focusable = false, UseLayoutRounding = true,
        }.Color(Window.BackgroundProperty, PDColor.Hero);
        window.FontFamily = PDFont.TextFamily;
        window.FontSize = 14;
        void Paint() => Native.Rounded(window);
        window.SourceInitialized += (_, _) =>
        {
            const int ExtendedStyle = -20, NoActivate = 0x08000000, ToolWindow = 0x80;
            var handle = new WindowInteropHelper(window).Handle;
            _ = SetWindowLongW(handle, ExtendedStyle, GetWindowLongW(handle, ExtendedStyle) | NoActivate | ToolWindow);
            HwndSource.FromHwnd(handle)?.AddHook(MouseActivate);
            Paint();
            PDLook.Changed += Paint;
        };
        window.MouseEnter += (_, _) => Pause();
        window.MouseLeave += (_, _) => Resume();
        window.Closed += (_, _) =>
        {
            PDLook.Changed -= Paint;
            _window = null;
            Finish(PDPopupCloseReason.AppClosed);
        };
        return window;
    }

    private void Resume()
    {
        if (_finished || _timer is not { IsEnabled: false } || _window is not { IsVisible: true, IsMouseOver: false }) return;
        _timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(_remaining.TotalMilliseconds, 0, int.MaxValue));
        _started = Stopwatch.GetTimestamp();
        _timer.Start();
    }

    private void Pause()
    {
        if (_timer is not { IsEnabled: true }) return;
        _timer.Stop();
        _remaining -= Stopwatch.GetElapsedTime(_started);
    }

    private void Finish(PDPopupCloseReason reason, Action? answer = null)
    {
        if (_finished) return;
        _finished = true;
        Pause();
        try { answer?.Invoke(); }
        finally
        {
            Popups.Remove(this);
            _window?.Close();
            if (Popups.Count == 0) _check?.Stop();
            else _content.Dispatcher.InvokeAsync(Reflow, DispatcherPriority.Background);
            _closed?.Invoke(reason);
        }
    }

    private static bool AcceptsNotifications()
    {
        const int Busy = 2, FullScreen = 3, Presentation = 4, App = 7;
        return SHQueryUserNotificationState(out var state) < 0 || state is not (Busy or FullScreen or Presentation or App);
    }

    private static nint MouseActivate(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        const int MouseActivateMessage = 0x21, DontActivate = 3;
        if (message != MouseActivateMessage) return 0;
        handled = true;
        return DontActivate;  // The click still goes to the button.
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLongW(nint hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLongW(nint hwnd, int index, int value);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);
}

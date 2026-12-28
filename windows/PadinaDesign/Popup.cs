using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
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

public enum PDPopupPhase { Waiting, Running, Failed }

/// <summary>A line about work that belongs to a notification. While it waits its own buttons ("Start now", "Cancel") stand beside it, over the others; running or failed it takes the buttons' place.</summary>
public sealed record PDPopupProgress(PDPopupPhase Phase, string Text, string? Glyph = null, params IReadOnlyList<PDPopupButton> Buttons);

/// <summary>What a notification says. Only the sign and the title are needed.</summary>
public sealed record PDPopupContent(PDSign Sign, string Title)
{
    public PDPopupLook Look { get; init; } = PDPopupLook.Card;
    public PDPopupPlace Place { get; init; }
    /// <summary>The state colour, for example Turn for a warning or Fix for a critical alert.</summary>
    public PDRole? Role { get; init; }
    /// <summary>An app's own content under the title in Card.</summary>
    /// <remarks>In Island it stands in place of the sign, the title and the text, with the pill at the right above it; a screen reader still hears title and text.
    /// In Own it is the whole notification, as wide as it asks for: the app draws the surface, the ✕ and the buttons, and calls <see cref="PDPopup.Close"/> itself.</remarks>
    public UIElement? Body { get; init; }
    /// <summary>Own only: true when the pointer comes or it is pinned, false 0.3 s after the pointer left.</summary>
    public Action<bool>? Opened { get; init; }
    /// <summary>Runs when the user clicks the notification itself, if it has no action buttons.</summary>
    public Action? Clicked { get; init; }
    /// <summary>One or two lines under the title, from outside or the app's own.</summary>
    public string Text { get; init; } = "";
    /// <summary>"Request · from the dock": the kind first in its mark's colour (<see cref="PD.Runs"/>).</summary>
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
    /// <summary>What goes on about it: "Starts at 14:30", "Sending your answer". Change it with <see cref="PDPopup.Update"/>.</summary>
    public PDPopupProgress? Progress { get; init; }
}

/// <summary>Where a notification stands on the main screen: over the tray, at the middle of the top, or there and hanging from the screen's edge. The next one comes above, or below at the top.</summary>
public enum PDPopupPlace { Corner, Top, TopEdge }

/// <summary>A notification at the lower right of the main screen, or where <see cref="PDPopupContent.Place"/> says. It leaves keyboard focus with the user's current window.</summary>
public sealed partial class PDPopup
{
    private const double CardWidth = 400, Edge = 12, Gap = 10;
    internal const double NoticeWidth = 420;
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(2), Motion = TimeSpan.FromMilliseconds(250);
    private static readonly List<PDPopup> Popups = [];
    private static DispatcherTimer? _check;
    private static PDPopup? _preview;
    private static bool _held;
    private static DispatcherOperation? _layout;

    private FrameworkElement _content = null!;
    private TextBlock _announcement = null!;
    private PDPopupContent? _said;
    private readonly Action<PDPopupCloseReason>? _closed;
    private readonly DispatcherTimer? _timer;
    private Action<bool, bool>? _expand;
    private readonly bool _card;
    private readonly PDPopupPlace _place;
    private readonly DispatcherTimer _leaving = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly List<Action> _waiting = [];
    private DispatcherTimer? _patience;
    private nint _behind;
    private readonly PDPopupGroup.GroupView? _group;
    private Action? _releasePreview;
    private Window? _window;
    private TimeSpan _remaining;
    private long _started;
    private bool _shown, _hovered, _menuOpen, _pinned;

    internal bool Finished { get; private set; }
    internal bool PointerOver => _hovered;
    private bool Holding => _shown && (_hovered || _menuOpen);
    private bool CanRun => _shown && !Finished && !_held && !_pinned;

    internal static (Rect WorkArea, Action<PDPopup, FrameworkElement, Rect> Place)? Offscreen { get; set; }
    /// <summary>Where the open panel stands; null without one.</summary>
    internal static Rect? Covered { get; set; }
    internal TimeSpan? TimerInterval => _timer is { IsEnabled: true } timer ? timer.Interval : null;

    private PDPopup(PDPopupContent? content, int seconds, Action<PDPopupCloseReason>? closed, PDPopupGroup.GroupView? group = null, PDPopupPlace place = default)
    {
        _place = content?.Place ?? place;
        _leaving.Tick += (_, _) => { _leaving.Stop(); Hover(false); };
        (_closed, _remaining) = (closed, TimeSpan.FromSeconds(seconds));
        _group = group;
        _card = content?.Look == PDPopupLook.Card;
        if (content is not null) Say(content);
        else (_content, _announcement) = (group!, group!.Heading);
        if (seconds == 0) return;
        _timer = new DispatcherTimer(DispatcherPriority.Background);
        _timer.Tick += (_, _) =>
        {
            Pause();
            if (!CanRun) return;
            if (_remaining <= TimeSpan.Zero) Finish(PDPopupCloseReason.TimedOut);
            else Resume();
        };
    }

    /// <summary>Shows or queues a notification. Call on the app's UI thread. Zero seconds keeps it open until closed or answered.</summary>
    public static PDPopup Show(PDPopupContent content, int seconds = 0, Action<PDPopupCloseReason>? closed = null)
    {
        Application.Current.Dispatcher.VerifyAccess();
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        _preview?.Finish(PDPopupCloseReason.AppClosed, animate: false);
        var popup = new PDPopup(content, seconds, closed);
        Enqueue(popup);
        return popup;
    }

    private void Say(PDPopupContent content)
    {
        _said = content;
        (_content, _announcement, _expand) = MakeView(content, false, Dismiss,
            action => Finish(PDPopupCloseReason.Answered, action), MenuOpen, Pin);
        if (content.Buttons.Count > 0 || content.Progress is not null || content.Look == PDPopupLook.Own) return;
        var pressed = false;
        _content.Cursor = Cursors.Hand;
        _content.MouseLeftButtonDown += (_, _) => pressed = true;
        _content.MouseLeave += (_, _) => pressed = false;
        _content.MouseLeftButtonUp += (_, e) =>
        {
            if (!pressed) return;
            pressed = false;
            e.Handled = true;
            Finish(content.Clicked is null ? PDPopupCloseReason.Dismissed : PDPopupCloseReason.Answered, content.Clicked);
        };
    }

    /// <summary>
    /// Says something else in the same place, in the same look. While the pointer is on it the change waits, so that no button moves away from under it;
    /// <paramref name="now"/> for what one of its own buttons did.
    /// </summary>
    /// <param name="seconds">It stays at least this long from now, when it has a time at all.</param>
    public void Update(PDPopupContent content, int seconds = 0, bool now = false)
    {
        if (now) Change();
        else WhenFree(Change);

        void Change()
        {
            if (Finished || _said is null) return;
            ReleaseElements(_said);
            Say(content with { Look = _said.Look });
            if (_window is { } window) window.Content = _content;
            _expand?.Invoke(_hovered || _pinned || _menuOpen, _pinned);
            Extend(seconds);
            ScheduleReflow();
            if (_shown) UIElementAutomationPeer.CreatePeerForElement(_announcement)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    /// <summary>Runs a change now, or once the pointer has left the notification: after ten seconds in any case.</summary>
    public void WhenFree(Action change)
    {
        Application.Current.Dispatcher.VerifyAccess();
        if (Finished || !Holding) { change(); return; }
        _waiting.Add(change);
        if (_patience is null)
        {
            _patience = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(10) };
            _patience.Tick += (_, _) => RunWaiting();
        }
        _patience.Start();
    }

    private void RunWaiting()
    {
        _patience?.Stop();
        Action[] changes = [.. _waiting];
        _waiting.Clear();
        foreach (var change in changes) change();
    }

    /// <summary>Shows a sample by itself until it closes, another preview replaces it, or a real notification arrives.</summary>
    public static PDPopup Preview(PDPopupContent content, int seconds)
    {
        Application.Current.Dispatcher.VerifyAccess();
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        _preview?.Finish(PDPopupCloseReason.AppClosed, animate: false);
        var popup = new PDPopup(content, seconds, null) { _releasePreview = () => ReleaseElements(content) };
        _preview = popup;
        StartLayout();
        return popup;
    }

    internal static PDPopup ShowGroup(PDPopupGroup.GroupView group, int seconds, Action<PDPopupCloseReason>? closed, PDPopupPlace place)
    {
        Application.Current.Dispatcher.VerifyAccess();
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        _preview?.Finish(PDPopupCloseReason.AppClosed, animate: false);
        var popup = new PDPopup(null, seconds, closed, group, place);
        Enqueue(popup);
        return popup;
    }

    private static void Enqueue(PDPopup popup)
    {
        Popups.Add(popup);
        StartLayout();
    }

    private static void StartLayout()
    {
        if (_check is null)
        {
            _check = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
            _check.Tick += (_, _) => Reflow();
        }
        _check.Start();
        Reflow();
    }

    /// <summary>Closes a visible or queued notification on the app's UI thread.</summary>
    public void Close()
    {
        _content.Dispatcher.VerifyAccess();
        Finish(PDPopupCloseReason.AppClosed);
    }

    /// <summary>The notification without its window, for pictures.</summary>
    public static FrameworkElement MakeContent(PDPopupContent content) => MakeContent(content, expanded: false);

    /// <summary>Draws a Capsule open when <paramref name="expanded"/> is true.</summary>
    public static FrameworkElement MakeContent(PDPopupContent content, bool expanded) =>
        MakeView(content, expanded, () => { }, _ => { }, _ => { }, () => { }).Content;

    internal void Dismiss() => Finish(PDPopupCloseReason.Dismissed);

    internal static void ScheduleReflow()
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (_layout is { Status: DispatcherOperationStatus.Pending } || dispatcher is null || dispatcher.HasShutdownStarted) return;
        _layout = dispatcher.InvokeAsync(Reflow, DispatcherPriority.Background);
    }

    private static void Reflow()
    {
        if (Application.Current is not { } app || app.Dispatcher.HasShutdownStarted) return;
        bool? accepts = null;
        var showPreview = _preview is not null;  // a click asked for it: also while Windows holds notifications back
        IReadOnlyList<PDPopup> all = showPreview ? [_preview!] : Popups;
        if (all.Count == 0) return;
        var stack = all.Where(popup => popup._place == PDPopupPlace.Corner).ToArray();
        var room = Offscreen?.WorkArea ?? PDScreen.Room();
        var bottom = room.Bottom - Edge;
        var sizes = new List<Size>();
        double used = 0;
        var over = false;
        if (Covered is { } panel && panel.IntersectsWith(room))
        {
            // Above the open panel. No room there for even one: in front of it.
            Fill(panel.Top - Gap);
            over = sizes.Count == 0;
        }
        if (sizes.Count == 0) Fill(room.Bottom - Edge);

        void Fill(double to)
        {
            bottom = to;
            foreach (var popup in stack)
            {
                var gap = sizes.Count == 0 ? 0 : Gap;
                if (Fit(popup, to - room.Top - Edge - used - gap) is not { } size) break;
                used += gap + size.Height;
                sizes.Add(size);
            }
        }

        Size? Fit(PDPopup popup, double space)
        {
            var width = Math.Max(0, Math.Min(popup._card ? CardWidth : NoticeWidth, room.Width - 2 * Edge));
            if (width == 0 || space <= 0 || !popup._shown && !showPreview && !(accepts ??= Offscreen is not null || AcceptsNotifications())) return null;
            popup._group?.Fit(width, space);
            var own = popup._said?.Look == PDPopupLook.Own;
            popup._content.Measure(new Size(own ? room.Width - 2 * Edge : width, double.PositiveInfinity));
            var height = Math.Ceiling(popup._content.DesiredSize.Height);
            return height > space ? null : new Size(own ? Math.Ceiling(popup._content.DesiredSize.Width) : width, height);
        }

        // From the top of the screen downwards.
        var high = new List<(PDPopup Popup, Rect At)>();
        var y = room.Top + Edge;
        foreach (var popup in all.Where(popup => popup._place != PDPopupPlace.Corner))
        {
            if (high.Count == 0 && popup._place == PDPopupPlace.TopEdge) y = room.Top;
            if (Fit(popup, room.Bottom - Edge - y) is not { } size) break;
            high.Add((popup, new Rect(new Point(room.Left + Math.Round((room.Width - size.Width) / 2), y), size)));
            y += size.Height + Gap;
        }

        // Keep arrival order when space runs out, and give a hidden popup its remaining time when it returns.
        if (showPreview && sizes.Count + high.Count > 0)
            foreach (var popup in Popups) popup.Hide();
        for (var i = sizes.Count; i < stack.Length; i++) stack[i].Hide();
        foreach (var popup in all.Where(popup => popup._place != PDPopupPlace.Corner).Skip(high.Count)) popup.Hide();
        foreach (var (popup, at) in high)
        {
            popup.Place(at.Left, at.Top, at.Width, at.Height);
            if (Covered is { } open && open.IntersectsWith(at) && popup._window is { IsVisible: true } window) Native.Over(window);
        }

        var top = bottom - used;
        for (var i = 0; i < sizes.Count; i++)
        {
            var size = sizes[i];
            stack[i].Place(room.Right - Edge - size.Width, top, size.Width, size.Height);
            if (over && stack[i]._window is { IsVisible: true } window) Native.Over(window);
            top += size.Height + Gap;
        }
        UpdateTimers();
    }

    private void Place(double left, double top, double width, double height)
    {
        if (Offscreen is { } offscreen)
        {
            _shown = true;
            offscreen.Place(this, _content, new Rect(left, top, width, height));
            return;
        }
        var window = _window ??= MakeWindow();
        (window.Left, window.Top, window.Width, window.Height) = (left, top, width, height);
        if (window.IsVisible) return;
        _shown = true;
        // From the side it stands at: the right edge, or down from the top.
        var (side, from, to) = _place switch
        {
            PDPopupPlace.Corner => (Window.LeftProperty, left + width + Edge, left),
            PDPopupPlace.TopEdge => (Window.TopProperty, top - height, top),
            _ => (Window.TopProperty, top - 14, top),
        };
        var slide = PDLook.Motion;
        if (slide) window.SetValue(side, from);
        window.Show();
        if (slide)
        {
            var enter = new DoubleAnimation(from, to, Motion) { DecelerationRatio = 1 };
            enter.Completed += (_, _) =>
            {
                if (!_shown) return;
                window.BeginAnimation(side, null);
            };
            window.BeginAnimation(side, enter);
            window.SetValue(side, to);
            if (_place != PDPopupPlace.Corner) _content.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Motion) { FillBehavior = FillBehavior.Stop });
        }
        window.Dispatcher.InvokeAsync(() =>
        {
            if (_shown)
                UIElementAutomationPeer.CreatePeerForElement(_announcement)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }, DispatcherPriority.Loaded);
    }

    private void Hide()
    {
        if (!_shown) return;
        (_shown, _hovered, _menuOpen) = (false, false, false);
        _window?.Hide();
        _window?.BeginAnimation(Window.LeftProperty, null);
        _window?.BeginAnimation(Window.TopProperty, null);
        _leaving.Stop();
        _expand?.Invoke(_pinned, _pinned);
        Pause();
    }

    private Window MakeWindow()
    {
        var window = new Window
        {
            Title = PDLook.AppName, Content = _content, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false, Topmost = true,
            Focusable = false, UseLayoutRounding = true, AllowsTransparency = !_card, Background = null,
        }.Named(PDLook.AppName);
        if (_card) window.Color(Window.BackgroundProperty, PDColor.Hero);
        window.FontFamily = PDFont.TextFamily;
        window.FontSize = PDFont.Body.Size;
        void Paint() => Native.Rounded(window);
        window.SourceInitialized += (_, _) =>
        {
            const int ExtendedStyle = -20, NoActivate = 0x08000000, ToolWindow = 0x80;
            var handle = new WindowInteropHelper(window).Handle;
            _ = SetWindowLongW(handle, ExtendedStyle, GetWindowLongW(handle, ExtendedStyle) | NoActivate | ToolWindow);
            HwndSource.FromHwnd(handle)?.AddHook(MouseActivate);
            if (_card)
            {
                Paint();
                PDLook.Changed += Paint;
            }
        };
        window.MouseEnter += (_, _) => { _leaving.Stop(); Hover(true); };
        window.MouseLeave += (_, _) => _leaving.Start();  // not at once: a pass over the edge would make it flicker
        window.PreviewGotKeyboardFocus += (_, e) => e.Handled = true;
        window.Closed += (_, _) =>
        {
            PDLook.Changed -= Paint;
            _window = null;
            ReleasePreview();
            Finish(PDPopupCloseReason.AppClosed);
        };
        return window;
    }

    internal void Hover(bool inside)
    {
        if (!_shown || Finished || _hovered == inside) return;
        _hovered = inside;
        UpdateTimers();
        UpdateCapsule();
        if (!Holding) RunWaiting();
    }

    private void MenuOpen(bool open)
    {
        _menuOpen = open;
        if (_window is { } window)
        {
            // A menu closes on a click elsewhere, and hears Escape, only while a window of ours is in front. Then the user's own gets its place back.
            var handle = new WindowInteropHelper(window).Handle;
            if (open) (_behind, _) = (GetForegroundWindow(), SetForegroundWindow(handle));
            else if (_behind != 0 && GetForegroundWindow() == handle) SetForegroundWindow(_behind);
        }
        UpdateTimers();
        UpdateCapsule();
        if (!Holding) RunWaiting();
    }

    /// <summary>Stays open, also after the pointer has left and beyond its time: its pin, or the app for something urgent.</summary>
    public bool Pinned
    {
        get => _pinned;
        set { if (_pinned != value) Pin(); }
    }

    private void Pin()
    {
        if (Finished) return;
        _pinned = !_pinned;
        if (!_pinned) AllowReadingTime();
        UpdateTimers();
        UpdateCapsule();
    }

    private void UpdateCapsule()
    {
        if (_expand is null || Finished) return;
        _expand(_hovered || _pinned || _menuOpen, _pinned);
        ScheduleReflow();
    }

    private static void UpdateTimers()
    {
        var held = Popups.Any(p => p.Holding) || _preview?.Holding == true;
        var released = _held && !held;
        _held = held;
        foreach (var popup in Popups) Update(popup);
        if (_preview is { } preview) Update(preview);

        void Update(PDPopup popup)
        {
            if (released) popup.AllowReadingTime();
            if (popup.CanRun) popup.Resume();
            else popup.Pause();
        }
    }

    /// <summary>At least this many seconds from now.</summary>
    internal void Extend(int seconds)
    {
        if (_timer is null || Finished) return;
        Pause();
        if (_remaining < TimeSpan.FromSeconds(seconds)) _remaining = TimeSpan.FromSeconds(seconds);
        if (CanRun) Resume();
    }

    private void AllowReadingTime()
    {
        if (_remaining < Grace) _remaining = Grace;
    }

    private void Resume()
    {
        if (_timer is not { IsEnabled: false }) return;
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

    private void Finish(PDPopupCloseReason reason, Action? answer = null, bool animate = true)
    {
        if (Finished) return;
        Finished = true;
        _leaving.Stop();
        Pause();
        if (_preview == this) _preview = null;
        else Popups.Remove(this);
        _shown = false;
        try { answer?.Invoke(); }
        finally
        {
            CloseWindow(animate && _releasePreview is null);  // the next preview may use the same sign
            UpdateTimers();
            if (Popups.Count == 0 && _preview is null) _check?.Stop();
            else ScheduleReflow();
            _closed?.Invoke(reason);
            RunWaiting();
        }
    }

    private void CloseWindow(bool animate)
    {
        if (_window is not { } window)
        {
            ReleasePreview();
            return;
        }
        if (!animate || !window.IsVisible || !PDLook.Motion || window.Dispatcher.HasShutdownStarted)
        {
            window.Close();
            return;
        }
        _content.IsHitTestVisible = false;
        var handle = new WindowInteropHelper(window).Handle;
        const int ExtendedStyle = -20, Layered = 0x80000, PassThrough = 0x20;
        _ = SetWindowLongW(handle, ExtendedStyle, GetWindowLongW(handle, ExtendedStyle) | Layered | PassThrough);
        var fade = new DoubleAnimation(1, 0, Motion);
        fade.Completed += (_, _) => { if (_window == window) window.Close(); };
        if (!_card) window.BeginAnimation(UIElement.OpacityProperty, fade);
        else
        {
            // The original Card has a native frame. Fade its HWND along with the card.
            fade.CurrentTimeInvalidated += (sender, _) =>
            {
                if (_window != window || sender is not AnimationClock { CurrentProgress: double progress }) return;
                const uint UseAlpha = 2;
                SetLayeredWindowAttributes(handle, 0, (byte)Math.Round(255 * (1 - progress)), UseAlpha);
            };
            window.ApplyAnimationClock(UIElement.OpacityProperty, fade.CreateClock());
        }
    }

    private void ReleasePreview()
    {
        _releasePreview?.Invoke();
        _releasePreview = null;
    }

    private static bool AcceptsNotifications()
    {
        const int Away = 1, Busy = 2, FullScreen = 3, Presentation = 4, App = 7;  // Away: locked, or the screen saver
        return SHQueryUserNotificationState(out var state) < 0 || state is not (Away or Busy or FullScreen or Presentation or App);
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

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(nint hwnd, uint key, byte alpha, uint flags);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint hwnd);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);
}

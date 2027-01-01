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
public sealed record PDPopupButton(string Text, Action? Run = null, PDButtonKind Kind = PDButtonKind.Quiet, string? Glyph = null, IReadOnlyList<PDMenuEntry?>? Items = null, bool Keeps = false)
{
    public string? Tip { get; init; }
}

public enum PDPopupPhase { Waiting, Running, Failed }

/// <summary>A line about work that belongs to a notification. While it waits its own buttons ("Start now", "Cancel") stand beside it, over the others; running or failed it takes the buttons' place.</summary>
public sealed record PDPopupProgress(PDPopupPhase Phase, string Text, string? Glyph = null, params IReadOnlyList<PDPopupButton> Buttons);

/// <summary>What a notification says. Only the sign and the title are needed.</summary>
public sealed record PDPopupContent(PDSign Sign, string Title)
{
    public PDPopupLook Look { get; init; } = PDPopupLook.Card;
    public PDPopupPlace Place { get; init; }
    /// <summary>Uses spare room after the other notifications and waits if its place would overlap one, or while a preview is open.</summary>
    public bool Yields { get; init; }
    /// <summary>On the UI thread, whether a waiting notification can appear now.</summary>
    public Func<bool>? MayShow { get; init; }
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
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(2), Motion = TimeSpan.FromMilliseconds(250), WaitLimit = TimeSpan.FromSeconds(10);
    private static readonly List<PDPopup> Popups = [];
    private static readonly List<Window> Fading = [];
    private static DispatcherTimer? _check;
    private static PDPopup? _preview, _nextPreview;
    private static bool _replacePreview;
    private static bool _held;
    private static bool DragInProgress => _preview?.IsDragging == true || Popups.Any(popup => popup.IsDragging);
    private static DispatcherOperation? _layout;

    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly bool _isPreview;
    private FrameworkElement _content = null!;
    private TextBlock _announcement = null!;
    private PDPopupContent? _said;
    private readonly Action<PDPopupCloseReason>? _closed;
    private readonly DispatcherTimer? _timer;
    private Action<bool, bool>? _expand;
    private readonly bool _card;
    private readonly PDPopupPlace _place;
    private readonly PDPopupSpot _spot;
    private readonly DispatcherTimer _leaving = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly List<Action> _waiting = [];
    private DispatcherTimer? _patience;
    private ContextMenu? _menu;
    private readonly PDPopupGroup.GroupView? _group;
    private Action? _cancelPress;
    private Window? _window;
    private Size? _columnSize;
    private PDPixels _offscreenFrame;
    private TimeSpan _remaining, _waitLeft;
    private long _started, _waitStarted;
    private bool _shown, _hovered, _pinned, _pixelPositioned;

    internal bool Finished { get; private set; }
    private bool IsDragging => _window is { } window && _spot.AttachedTo(window) && _spot.IsDragging;
    internal bool PointerOver => _hovered || IsDragging;
    private bool Yields => _said?.Yields == true;
    private bool Holding => _shown && (_hovered || MenuIsOpen || IsDragging);
    private bool CanRun => _shown && !Finished && !_held && !_pinned;

    internal static (Rect WorkArea, Action<PDPopup, FrameworkElement, Rect> Place)? Offscreen { get; set; }
    /// <summary>Where the open panel stands; null without one.</summary>
    internal static Rect? Covered { get; set; }
    internal static PDPixels? CoveredPixels { get; set; }
    internal TimeSpan? TimerInterval => _timer is { IsEnabled: true } timer ? timer.Interval : null;

    private PDPopup(PDPopupContent? content, int seconds, Action<PDPopupCloseReason>? closed, PDPopupGroup.GroupView? group = null, PDPopupPlace place = default, PDPopupSpot? spot = null, bool preview = false, bool deferContent = false)
    {
        _place = content?.Place ?? place;
        _spot = spot ?? new PDPopupSpot();
        _leaving.Tick += (_, _) => { _leaving.Stop(); Hover(false); };
        (_closed, _remaining) = (closed, TimeSpan.FromSeconds(seconds));
        _group = group;
        _card = content?.Look == PDPopupLook.Card;
        (_said, _isPreview) = (content, preview);
        if (content is null) (_content, _announcement) = (group!, group!.Heading);
        else if (!deferContent) Say(content);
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
    public static PDPopup Show(PDPopupContent content, int seconds = 0, Action<PDPopupCloseReason>? closed = null, PDPopupSpot? spot = null)
    {
        Application.Current.Dispatcher.VerifyAccess();
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        // A notice that gives way waits for a preview too: an app can show its own notifications as one over full screen.
        if (!content.Yields) RequestPreview(null);
        // A preview still owns its sign and body until it closes.
        var popup = new PDPopup(content, seconds, closed, spot: spot, deferContent: _preview is not null);
        Enqueue(popup);
        return popup;
    }

    private void Say(PDPopupContent content)
    {
        _said = content;
        _cancelPress = null;
        (_content, _announcement, _expand) = MakeView(content, false, Dismiss,
            action => Finish(PDPopupCloseReason.Answered, action), (from, items) => OpenMenu(from, items), Pin);
        if (content.Buttons.Count > 0 || content.Progress is not null || content.Look == PDPopupLook.Own) return;
        var pressed = false;
        _cancelPress = () => pressed = false;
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
        if (now && !IsDragging && !MenuIsOpen) Change();
        else WhenFree(Change);

        void Change()
        {
            if (Finished || _said is null) return;
            var next = content with { Look = _said.Look };
            if (_content is null) _said = next;
            else
            {
                ReleaseElements(_said);
                Say(next);
                if (_window is { } window) window.Content = _content;
                UpdateCapsule();
            }
            Extend(seconds);
            ScheduleReflow();
            if (_shown) UIElementAutomationPeer.CreatePeerForElement(_announcement)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    /// <summary>Runs a change now or once the pointer has left the notification. The ten-second wait pauses during a drag or a menu.</summary>
    public void WhenFree(Action change)
    {
        _dispatcher.VerifyAccess();
        if (Finished || !Holding) { change(); return; }
        if (_waiting.Count == 0) _waitLeft = WaitLimit;
        _waiting.Add(change);
        if (_patience is null)
        {
            _patience = new DispatcherTimer(DispatcherPriority.Background);
            _patience.Tick += (_, _) => RunWaiting();
        }
        if (!IsDragging && !MenuIsOpen) ResumeWaiting();
    }

    private void ResumeWaiting()
    {
        if (_waiting.Count == 0 || _patience is not { IsEnabled: false } timer) return;
        timer.Interval = _waitLeft < TimeSpan.Zero ? TimeSpan.Zero : _waitLeft;
        _waitStarted = Stopwatch.GetTimestamp();
        timer.Start();
    }

    private void SuspendWaiting()
    {
        if (_patience is not { IsEnabled: true } timer) return;
        timer.Stop();
        _waitLeft -= Stopwatch.GetElapsedTime(_waitStarted);
    }

    private void RunWaiting()
    {
        _patience?.Stop();
        if ((IsDragging || MenuIsOpen) && !Finished) return;
        Action[] changes = [.. _waiting];
        _waiting.Clear();
        foreach (var change in changes) change();
    }

    /// <summary>Shows a sample by itself until it closes, another preview replaces it, or a real notification arrives.</summary>
    public static PDPopup Preview(PDPopupContent content, int seconds, PDPopupSpot? spot = null)
    {
        Application.Current.Dispatcher.VerifyAccess();
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        var popup = new PDPopup(content, seconds, null, spot: spot, preview: true, deferContent: true);
        RequestPreview(popup);
        StartLayout();
        return popup;
    }

    private static void RequestPreview(PDPopup? popup)
    {
        if (_nextPreview is { } pending) pending.Finish(PDPopupCloseReason.AppClosed, animate: false);
        (_nextPreview, _replacePreview) = (popup, true);
        if (!DragInProgress) SwapPreview();
    }

    private static void SwapPreview()
    {
        if (!_replacePreview) return;
        var next = _nextPreview;
        (_nextPreview, _replacePreview) = (null, false);
        _preview?.Finish(PDPopupCloseReason.AppClosed, animate: false);
        _preview = next;
    }

    internal static PDPopup ShowGroup(PDPopupGroup.GroupView group, int seconds, Action<PDPopupCloseReason>? closed, PDPopupPlace place, PDPopupSpot? spot)
    {
        Application.Current.Dispatcher.VerifyAccess();
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        RequestPreview(null);
        var popup = new PDPopup(null, seconds, closed, group, place, spot);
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
        _dispatcher.VerifyAccess();
        Finish(PDPopupCloseReason.AppClosed);
    }

    /// <summary>The notification without its window, for pictures.</summary>
    public static FrameworkElement MakeContent(PDPopupContent content) => MakeContent(content, expanded: false);

    /// <summary>Draws a Capsule open when <paramref name="expanded"/> is true.</summary>
    public static FrameworkElement MakeContent(PDPopupContent content, bool expanded) =>
        MakeView(content, expanded, () => { }, _ => { }, (from, items) => PDMenu.Below(from, items), () => { }).Content;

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
        if (!DragInProgress) SwapPreview();
        bool? accepts = null;
        var showPreview = _preview is not null;  // a click asked for it: also while Windows holds notifications back
        PDPopup[] all = showPreview ? [_preview!] : [.. Popups];
        if (all.Length == 0) return;
        var room = Offscreen?.WorkArea ?? PDScreen.Room();
        var scale = Offscreen is null ? PDPopupSpot.PrimaryScale : 1;
        var placement = new List<(PDPopup Popup, PDPixels Frame, Action Place)>();
        var column = all.Where(popup => popup.MayAppear()).OrderBy(popup => popup.Yields).Where(popup => !Move(popup)).ToArray();
        var stack = column.Where(popup => popup._place == PDPopupPlace.Corner).ToArray();
        var upper = column.Where(popup => popup._place != PDPopupPlace.Corner).ToArray();
        var ordinary = Array.FindIndex(stack, popup => popup.Yields);
        if (ordinary < 0) ordinary = stack.Length;
        var bottom = room.Bottom - Edge;
        var sizes = new List<Size>();
        double used = 0;
        var over = false;
        if (Covered is { } panel && panel.IntersectsWith(room))
        {
            // Above the open panel. No room there for even one: in front of it.
            Fill(panel.Top - Gap, ordinary, room.Top + Edge);
            over = sizes.Count == 0;
        }
        if (sizes.Count == 0) Fill(room.Bottom - Edge, ordinary, room.Top + Edge);

        void Fill(double to, int limit, double from)
        {
            bottom = to;
            for (var i = sizes.Count; i < limit; i++)
            {
                var gap = sizes.Count == 0 ? 0 : Gap;
                if (Fit(stack[i], room.Width - 2 * Edge, to - from - used - gap) is not { } size) break;
                used += gap + size.Height;
                sizes.Add(size);
            }
        }

        bool Move(PDPopup popup)
        {
            if (popup.IsDragging)
            {
                if (popup.VisibleFrame is { } dragging) placement.Add((popup, dragging, popup.OverPanel));
                return popup._columnSize is null;
            }
            if (popup._spot.Screen is not { } screen ||
                Fit(popup, screen.Work.Width / screen.Scale, screen.Work.Height / screen.Scale) is not { } size ||
                popup._spot.Frame(screen, size.Width, size.Height) is not { } frame) return false;
            placement.Add((popup, frame, () => popup.PlaceMoved(frame, size, room)));
            return true;
        }

        Size? Fit(PDPopup popup, double wide, double space)
        {
            if (popup.IsDragging) return popup._columnSize is { } held && held.Height <= space ? held : null;
            var width = Math.Max(0, Math.Min(popup._card ? CardWidth : NoticeWidth, wide));
            if (width == 0 || space <= 0 || !popup._shown && !showPreview && !(accepts ??= Offscreen is not null || AcceptsNotifications())) return null;
            if (popup._content is null && popup._said is { } content)
            {
                popup.Say(content);
                if (popup._pinned) popup.UpdateCapsule();
            }
            if (!popup.MenuIsOpen) popup._group?.Fit(width, space);
            var own = popup._said?.Look == PDPopupLook.Own;
            var view = popup._content!;
            view.Measure(new Size(own ? wide : width, double.PositiveInfinity));
            var height = Math.Ceiling(view.DesiredSize.Height);
            return height > space ? null : new Size(own ? Math.Ceiling(view.DesiredSize.Width) : width, height);
        }

        // Give the ordinary notices their room on both edges before trying the yielding ones.
        var high = new List<(PDPopup Popup, Rect At)>();
        var y = room.Top + Edge;
        var topOrdinary = Array.FindIndex(upper, popup => popup.Yields);
        if (topOrdinary < 0) topOrdinary = upper.Length;
        FillTop(topOrdinary, room.Bottom - Edge);
        if (sizes.Count == ordinary && ordinary < stack.Length)
        {
            var from = Math.Max(room.Top + Edge, y);
            if (ordinary == 0 && Covered is { } open && open.IntersectsWith(room)) Fill(open.Top - Gap, stack.Length, from);
            if (ordinary != 0 || sizes.Count == 0) Fill(ordinary == 0 ? room.Bottom - Edge : bottom, stack.Length, from);
        }
        if (high.Count == topOrdinary && topOrdinary < upper.Length)
            FillTop(upper.Length, sizes.Count == 0 ? room.Bottom - Edge : bottom - used - Gap);

        void FillTop(int limit, double to)
        {
            for (var i = high.Count; i < limit; i++)
            {
                var popup = upper[i];
                if (high.Count == 0 && popup._place == PDPopupPlace.TopEdge) y = room.Top;
                if (Fit(popup, room.Width - 2 * Edge, to - y) is not { } size) break;
                high.Add((popup, new Rect(new Point(room.Left + Math.Round((room.Width - size.Width) / 2), y), size)));
                y += size.Height + Gap;
            }
        }

        foreach (var (popup, at) in high)
            Queue(popup, at, Covered is { } open && open.IntersectsWith(at));

        var top = bottom - used;
        for (var i = 0; i < sizes.Count; i++)
        {
            var size = sizes[i];
            Queue(stack[i], new Rect(room.Right - Edge - size.Width, top, size.Width, size.Height), over);
            top += size.Height + Gap;
        }

        void Queue(PDPopup popup, Rect at, bool overPanel)
        {
            if (popup.IsDragging) return;  // Its slot stays reserved until the drop.
            var frame = PopupGeometry.Pixels(at.X, at.Y, at.Width, at.Height, scale);
            placement.Add((popup, frame, () =>
            {
                popup.Place(at, room);
                if (overPanel && popup._window is { IsVisible: true } window) Native.Over(window);
            }));
        }

        // Compare physical pixels so saved places on any screen take part in the same layout.
        var ready = new List<(PDPopup Popup, PDPixels Frame, Action Place)>();
        foreach (var proposed in placement.OrderBy(item => item.Popup.Yields))
        {
            if (proposed.Popup.Yields && ready.Any(item => Intersects(item.Frame, proposed.Frame))) continue;
            ready.Add(proposed);
        }

        if (showPreview && ready.Count > 0)
            foreach (var popup in Popups.ToArray()) popup.Hide();
        foreach (var popup in all)
            if (!ready.Any(item => item.Popup == popup)) popup.Hide();
        foreach (var (popup, frame, place) in ready)
        {
            if (popup.Finished || !popup.MayAppear()) continue;
            if (popup.Yields && (ready.Any(item => item.Popup != popup &&
                item.Popup.VisibleFrame is { } visible && Intersects(visible, frame)) || OverFading(frame)))
            {
                popup.Hide();
                continue;
            }
            place();
        }
        UpdateTimers();
    }

    private bool MayAppear() => !Finished && (_shown || _said?.MayShow?.Invoke() != false);

    private PDPixels? VisibleFrame => !_shown ? null : Offscreen is not null ? _offscreenFrame :
        _window is { IsVisible: true } window ? PDPopupSpot.Bounds(window) : null;

    private static bool OverFading(PDPixels frame) =>
        Fading.Any(window => PDPopupSpot.Bounds(window) is { } visible && Intersects(visible, frame));

    private static bool Intersects(PDPixels a, PDPixels b) =>
        a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

    private PDPixels Home(Rect room, Size size, double scale)
    {
        var (left, top) = _place == PDPopupPlace.Corner
            ? (room.Right - Edge - size.Width, room.Bottom - Edge - size.Height)
            : (room.Left + Math.Round((room.Width - size.Width) / 2), _place == PDPopupPlace.TopEdge ? room.Top : room.Top + Edge);
        return PopupGeometry.Pixels(left, top, size.Width, size.Height, scale);
    }

    private void PlaceMoved(PDPixels frame, Size size, Rect room)
    {
        _columnSize = null;
        if (Offscreen is { } offscreen)
        {
            _shown = true;
            _offscreenFrame = frame;
            offscreen.Place(this, _content, new Rect(frame.X, frame.Y, frame.Width, frame.Height));
            return;
        }
        var window = WindowForPlacement();
        _spot.SetHome(Home(room, size, PDPopupSpot.PrimaryScale));
        PlacePixels(window, frame);
        OverPanel();
    }

    private void OverPanel()
    {
        if (CoveredPixels is { } panel && _window is { IsVisible: true } window && PDPopupSpot.Bounds(window) is { } frame &&
            Intersects(frame, panel))
            Native.Over(window);
    }

    private void PlacePixels(Window window, PDPixels frame)
    {
        _pixelPositioned = true;
        var handle = new WindowInteropHelper(window).EnsureHandle();
        PDPopupSpot.MoveWindow(handle, frame);
        if (window.IsVisible) return;
        ShowWindow(window);
        PDPopupSpot.MoveWindow(handle, frame);
        Announce(window);
    }

    private void Place(Rect at, Rect room)
    {
        if (IsDragging) return;
        _columnSize = at.Size;
        if (Offscreen is { } offscreen)
        {
            _shown = true;
            _offscreenFrame = PopupGeometry.Pixels(at.X, at.Y, at.Width, at.Height, 1);
            offscreen.Place(this, _content, at);
            return;
        }
        var window = WindowForPlacement();
        var scale = PDPopupSpot.PrimaryScale;
        _spot.SetHome(Home(room, at.Size, scale));
        if (_pixelPositioned)
        {
            PlacePixels(window, PopupGeometry.Pixels(at.X, at.Y, at.Width, at.Height, scale));
            return;
        }
        (window.Left, window.Top, window.Width, window.Height) = (at.X, at.Y, at.Width, at.Height);
        if (window.IsVisible) return;
        // From the side it stands at: the right edge, or down from the top.
        var (side, from, to) = _place switch
        {
            PDPopupPlace.Corner => (Window.LeftProperty, at.Right + Edge, at.Left),
            PDPopupPlace.TopEdge => (Window.TopProperty, at.Top - at.Height, at.Top),
            _ => (Window.TopProperty, at.Top - 14, at.Top),
        };
        var slide = PDLook.Motion && !_spot.IsMoved && !Yields;
        if (slide) window.SetValue(side, from);
        ShowWindow(window);
        if (slide)
        {
            var enter = new DoubleAnimation(from, to, Motion) { DecelerationRatio = 1 };
            enter.Completed += (_, _) =>
            {
                if (!_shown) return;
                window.BeginAnimation(side, null);
                ScheduleReflow();
            };
            window.BeginAnimation(side, enter);
            window.SetValue(side, to);
            if (_place != PDPopupPlace.Corner) _content.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Motion) { FillBehavior = FillBehavior.Stop });
        }
        Announce(window);
    }

    private void ShowWindow(Window window)
    {
        _shown = true;
        window.Show();
    }

    private void Announce(Window window) => window.Dispatcher.InvokeAsync(() =>
    {
        if (_shown) UIElementAutomationPeer.CreatePeerForElement(_announcement)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }, DispatcherPriority.Loaded);

    private void Hide()
    {
        if (!_shown) return;
        (_shown, _hovered) = (false, false);
        if (_menu is { } menu) menu.IsOpen = false;
        if (_window is { } window)
        {
            window.Hide();
            _spot.Detach(window);
            StopSlide(window);
        }
        _leaving.Stop();
        _expand?.Invoke(_pinned, _pinned);
        Pause();
    }

    private Window WindowForPlacement()
    {
        var window = _window ??= MakeWindow();
        if (!_spot.AttachedTo(window))
        {
            _spot.Attach(window, Dragging, menuOpen: () => MenuIsOpen);
            _spot.Home = _place == PDPopupPlace.Corner ? PopupHome.Corner : PopupHome.Top;
        }
        return window;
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
        window.DpiChanged += (_, _) => { if (_pixelPositioned || IsDragging) ScheduleReflow(); };
        window.LocationChanged += (_, _) =>
        {
            if (IsDragging) OverPanel();
            ParkOverlaps();
        };
        window.SizeChanged += (_, _) => ParkOverlaps();
        window.MouseEnter += (_, _) => { _leaving.Stop(); Hover(true); };
        window.MouseLeave += (_, _) => _leaving.Start();  // not at once: a pass over the edge would make it flicker
        window.PreviewGotKeyboardFocus += (_, e) => { if (!MenuIsOpen) e.Handled = true; };
        window.Closed += (_, _) =>
        {
            PDLook.Changed -= Paint;
            if (Fading.Remove(window)) ScheduleReflow();
            _window = null;
            ReleasePreview();
            Finish(PDPopupCloseReason.AppClosed);
        };
        return window;
    }

    private void ParkOverlaps()
    {
        if (!Popups.Any(popup => popup.Yields && popup._shown) || VisibleFrame is not { } frame) return;
        if (Yields && OverFading(frame)) { Hide(); return; }
        foreach (var other in Popups.ToArray())
        {
            if (other == this || (!Yields && !other.Yields) || other.VisibleFrame is not { } visible ||
                !Intersects(frame, visible)) continue;
            if (Yields) { Hide(); return; }
            other.Hide();
        }
    }

    private void Dragging(bool dragging)
    {
        if (Finished || _window is not { } window) return;
        if (dragging)
        {
            _pixelPositioned = true;
            _cancelPress?.Invoke();
            StopSlide(window);
            SuspendWaiting();
        }
        UpdateTimers();
        UpdateCapsule();
        ScheduleReflow();
        if (!dragging)
        {
            if (!Holding) RunWaiting();
            else if (!MenuIsOpen) ResumeWaiting();
        }
    }

    private void StopSlide(Window window)
    {
        window.BeginAnimation(Window.LeftProperty, null);
        window.BeginAnimation(Window.TopProperty, null);
        _content.BeginAnimation(UIElement.OpacityProperty, null);
    }

    internal void Hover(bool inside)
    {
        if (!_shown || Finished || _hovered == inside) return;
        _hovered = inside;
        UpdateTimers();
        UpdateCapsule();
        if (!Holding) RunWaiting();
    }

    /// <summary>Whether a menu is open on this notification.</summary>
    public bool MenuIsOpen => _menu is not null;

    /// <summary>Opens a menu below a control inside this notification. The chosen action runs after it closes.</summary>
    public void OpenMenu(FrameworkElement from, IReadOnlyList<PDMenuEntry?> items, Action? closed = null)
    {
        _dispatcher.VerifyAccess();
        if (Finished || !_shown || IsDragging || MenuIsOpen || !from.IsVisible ||
            _window is not { IsVisible: true } window || Window.GetWindow(from) != window) return;

        ContextMenu menu = null!;
        Action? chosen = null;
        PDMenuEntry? AfterClose(PDMenuEntry? entry)
        {
            if (entry?.Items is { } children) return entry with { Items = [.. children.Select(AfterClose)] };
            if (entry?.Run is not { } run) return entry;
            return entry with { Run = () =>
            {
                if (_menu != menu) run();
                else
                {
                    chosen = run;
                    menu.IsOpen = false;
                }
            } };
        }

        _cancelPress?.Invoke();
        _menu = menu = PDMenu.Make(items.Select(AfterClose));
        SuspendWaiting();
        UpdateTimers();
        UpdateCapsule();

        // A menu needs a foreground window for Escape and clicks elsewhere.
        var handle = new WindowInteropHelper(window).Handle;
        var behind = GetForegroundWindow();
        SetForegroundWindow(handle);
        PDMenu.ShowBelow(from, menu, right: false, closed: () =>
        {
            _menu = null;
            if (behind != 0 && GetForegroundWindow() == handle) SetForegroundWindow(behind);
            UpdateTimers();
            UpdateCapsule();
            ScheduleReflow();
            if (!Holding) RunWaiting();
            else ResumeWaiting();
            closed?.Invoke();
            chosen?.Invoke();
        });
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
        _expand(_hovered || _pinned || MenuIsOpen || IsDragging, _pinned);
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
        else if (_nextPreview == this) (_nextPreview, _replacePreview) = (null, false);
        else Popups.Remove(this);
        _shown = false;
        if (_window is { } window) _spot.Detach(window);
        try
        {
            if (_menu is { } menu) menu.IsOpen = false;
            answer?.Invoke();
        }
        finally
        {
            CloseWindow(animate && !_isPreview && !Yields);  // the next preview may use the same sign
            UpdateTimers();
            if (Popups.Count == 0 && _preview is null && !_replacePreview) _check?.Stop();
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
        Fading.Add(window);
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
        if (!_isPreview || _content is null || _said is null) return;
        ReleaseElements(_said);
        _said = null;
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

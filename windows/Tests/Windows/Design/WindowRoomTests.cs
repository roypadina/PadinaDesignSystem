using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using PadinaDesign;

namespace PadinaKit.Tests;

public sealed class WindowRoomTests
{
    /// <summary>Work areas without the taskbar: 1920x1080 at 100, 125, 150 and 200 %, and a small laptop at 100 and 125 %.</summary>
    public static TheoryData<double, double> Rooms => new()
    {
        { 1920, 1032 }, { 1536, 816 }, { 1280, 672 }, { 960, 492 }, { 1366, 720 }, { 1092.8, 566.4 },
    };

    [Theory]
    [MemberData(nameof(Rooms))]
    public void ARememberedPlaceIsCutToTheScreen(double width, double height) => In(width, height, room =>
    {
        // Agents Monitor and Hopper on a PC that went from 125 to 150 %.
        foreach (var place in new[] { new Rect(345, 58, 860, 700), new Rect(378.4, 78.4, 780, 660), new Rect(-300, -40, 5000, 5000), new Rect(5000, 5000, 600, 500) })
        {
            var window = new PDWindow("Settings", new Border(), 860, 700) { WindowStartupLocation = WindowStartupLocation.Manual };
            (window.Left, window.Top, window.Width, window.Height) = (place.Left, place.Top, place.Width, place.Height);
            _ = new WindowInteropHelper(window).EnsureHandle();
            AssertInside(window, room);
            if (room.Contains(place))
            {
                Assert.Equal(place.Size, new Size(window.Width, window.Height));
                Assert.Equal((place.Left, place.Top), (window.Left, window.Top), Near);
            }
            window.Close();
        }
    });

    [Theory]
    [MemberData(nameof(Rooms))]
    public void TheLeastSizeGivesWayToo(double width, double height) => In(width, height, room =>
    {
        var window = new PDWindow("Main", new Border(), 1100, 680) { MinWidth = 1000, MinHeight = 600 };
        _ = new WindowInteropHelper(window).EnsureHandle();
        AssertInside(window, room);
        window.Close();
    });

    [Fact]
    public void AnOpenWindowFollowsWhenItIsBroughtBack() => In(1536, 816, _ =>
    {
        var window = new PDWindow("Settings", new Border(), 860, 700) { ShowActivated = false };
        window.Show();
        Assert.Equal(700, window.Height);
        window.Hide();
        var small = new Rect(0, 0, 1280, 672);
        PDScreen.MadeUp = small;
        window.Bring();
        AssertInside(window, small);
        Assert.Empty(PDScreen.Unreachable(window));
        window.Close();
    });

    [Fact]
    public void WhatIsCutOffIsFound() => In(960, 492, _ =>
    {
        PDWindow Shown(FrameworkElement page)
        {
            var window = new PDWindow("Sheet", page, 500, 680, resizes: false) { ShowActivated = false };
            window.Show();
            return window;
        }
        FrameworkElement Page() => PD.V(0, new Border { Height = 600 }, new PDButton("Save", () => { }, "Save it"));
        var cut = Shown(Page());
        Assert.Contains("Save", Assert.Single(PDScreen.Unreachable(cut)));
        cut.Close();
        var scrolls = Shown(new ScrollViewer { Content = Page(), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Assert.Empty(PDScreen.Unreachable(scrolls));
        scrolls.Close();
    });

    // Windows puts a window on whole pixels.
    private static bool Near((double X, double Y) a, (double X, double Y) b) => Math.Abs(a.X - b.X) < 1 && Math.Abs(a.Y - b.Y) < 1;

    private static void AssertInside(Window window, Rect room)
    {
        Assert.True(window.Width <= room.Width && window.Height <= room.Height, $"{window.Width} x {window.Height} in {room}");
        Assert.True(window.Left >= room.Left && window.Top >= room.Top, $"{window.Left}, {window.Top} in {room}");
        Assert.True(window.Left + window.Width < room.Right + 1 && window.Top + window.Height < room.Bottom + 1, $"{window.Left}, {window.Top}, {window.Width} x {window.Height} in {room}");
    }

    private static void In(double width, double height, Action<Rect> test) => Sta.Run(() =>
    {
        PDLook.Start(Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }, "Harbor", dark: false);
        var room = new Rect(0, 0, width, height);
        PDScreen.MadeUp = room;
        try { test(room); }
        finally { PDScreen.MadeUp = null; }
    });
}

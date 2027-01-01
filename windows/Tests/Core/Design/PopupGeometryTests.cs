using PadinaDesign;

namespace PadinaKit.Tests;

public sealed class PopupGeometryTests
{
    private static readonly PopupScreen Main = new("main", new(0, 0, 1000, 800), new(0, 0, 1000, 760), 1);
    private static readonly PopupScreen Right = new("right", new(1000, 0, 1500, 1200), new(1060, 0, 1440, 1200), 1.5);
    private static readonly PopupScreen Above = new("above", new(-100, -800, 900, 800), new(-100, -760, 900, 760), 1);

    [Theory]
    [InlineData(40, 0, 960, 800, 40, 0, 600, 600)]
    [InlineData(0, 40, 1000, 760, 0, 40, 600, 600)]
    [InlineData(0, 0, 960, 800, 0, 0, 560, 600)]
    [InlineData(0, 0, 1000, 760, 0, 0, 600, 560)]
    public void KeepsTheWholeWindowInsideEachTaskbar(int x, int y, int w, int h, int left, int top, int right, int bottom)
    {
        var work = new PDPixels(x, y, w, h);
        Assert.Equal(new(left, top, 400, 200), PopupGeometry.Clamp(new(-300, -200, 400, 200), work));
        Assert.Equal(new(right, bottom, 400, 200), PopupGeometry.Clamp(new(1200, 900, 400, 200), work));
    }

    [Fact]
    public void FollowsThePointerAcrossTheSeamAndUsesTheNearestScreenInGaps()
    {
        PopupScreen[] screens = [Main, Right, Above];
        Assert.Equal(Main, PopupGeometry.Nearest(screens, new(999, 400)));
        Assert.Equal(Right, PopupGeometry.Nearest(screens, new(1000, 400)));
        Assert.Equal(Above, PopupGeometry.Nearest(screens, new(-90, -500)));
        Assert.Equal(Right, PopupGeometry.Nearest(screens, new(2100, -100)));
        Assert.Null(PopupGeometry.Nearest([], default));
        Assert.Null(PopupGeometry.Find([Main, Above], Right.Device));
    }

    [Fact]
    public void CarriesTheGrabPointInUnitsAcrossScales()
    {
        var grab = PopupGeometry.Grab(new(600, 400, 300, 200), new(650, 425), Main.Scale);
        Assert.Equal(new(50, 25), grab);
        Assert.Equal(new(1325, 412, 450, 300), PopupGeometry.Drag(new(1400, 450), grab, 300, 200, Right));
        Assert.Equal(new(-30, -625, 300, 200), PopupGeometry.Drag(new(20, -600), grab, 300, 200, Above));
    }

    [Fact]
    public void RestoresOnTheSameScreenAfterAChangeOfScaleAndWorkArea()
    {
        var anchor = PopupGeometry.Save(new(1200, 900, 450, 240), Right, default);
        var changed = Right with { Scale = 2, Work = new(1000, 0, 800, 1000) };
        Assert.Equal(new(1200, 680, 600, 320), PopupGeometry.Restore(anchor, changed, 300, 160, default));
        Assert.Equal(new(1200, 900, 450, 240), PopupGeometry.Restore(anchor, Right, 300, 160, default));
    }

    [Fact]
    public void AWindowLargerThanTheWorkAreaKeepsItsTopLeftVisible()
    {
        var large = new PDPixels(400, 200, 1200, 900);
        Assert.False(PopupGeometry.Fits(large, Main.Work));
        Assert.Equal(new(0, 0, 1200, 900), PopupGeometry.Clamp(large, Main.Work));
    }

    [Fact]
    public void GrowthAtTheBottomDoesNotChangeTheSavedAnchor()
    {
        var closed = new PDPixels(290, 645, 300, 105);
        var anchor = PopupGeometry.Save(closed, Main, default);
        Assert.Equal(new(290, 560, 300, 200), PopupGeometry.Restore(anchor, Main, 300, 200, default));
        Assert.Equal(closed, PopupGeometry.Restore(anchor, Main, 300, 105, default));
    }

    [Theory]
    [InlineData(1, 600, 585, 400, 148, true)]
    [InlineData(1, 600, 584, 400, 148, false)]
    [InlineData(2, 250, 12, 500, 300, true)]
    [InlineData(2, 275, 12, 500, 300, false)]
    public void SnapsAtTheRelevantEdge(int edge, int x, int y, int w, int h, bool snaps)
    {
        var home = edge == (int)PopupHome.Corner ? new PDPixels(600, 612, 400, 145) : new PDPixels(300, 12, 400, 145);
        Assert.Equal(snaps, PopupGeometry.NearHome(new(x, y, w, h), Main, home, Main, default, (PopupHome)edge));
        Assert.False(PopupGeometry.NearHome(home, Right, home, Main, default, (PopupHome)edge));
    }

    [Theory]
    [InlineData(1, 3, false)]
    [InlineData(1, 4, false)]
    [InlineData(1, 5, true)]
    [InlineData(1.5, 5, false)]
    [InlineData(1.5, 6, false)]
    [InlineData(1.5, 7, true)]
    public void StartsBeyondFourUnits(double scale, int delta, bool starts) =>
        Assert.Equal(starts, PopupGeometry.PassedThreshold(new(200, 400), new(200 + delta, 400), scale));

    [Fact]
    public void TheInsetSkipsClearSpaceAndTracksTheDrawnCardAcrossWindows()
    {
        var frame = new PDPixels(1100, 100, 600, 600);
        var inset = new PopupInset(12, 8, 5, 150);
        Assert.False(PopupGeometry.OnCard(frame, new(1117, 250), inset, Right.Scale));
        Assert.True(PopupGeometry.OnCard(frame, new(1118, 250), inset, Right.Scale));
        Assert.False(PopupGeometry.OnCard(frame, new(1150, 490), inset, Right.Scale));
        var anchor = PopupGeometry.Save(frame, Right, inset);
        Assert.Equal(new PopupPoint(1118, 112), anchor.At);
        Assert.Equal(new(1118, 112, 450, 225), PopupGeometry.Restore(anchor, Right, 300, 150, default));
    }
}

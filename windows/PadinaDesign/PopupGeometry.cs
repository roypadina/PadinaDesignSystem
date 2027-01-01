namespace PadinaDesign;

/// <summary>A window frame in physical pixels on the virtual desktop.</summary>
public readonly record struct PDPixels(int X, int Y, int Width, int Height)
{
    internal int Right => X + Width;
    internal int Bottom => Y + Height;
}

internal readonly record struct PopupPoint(double X, double Y);
internal readonly record struct PopupInset(double Left, double Top, double Right, double Bottom);
internal readonly record struct PopupScreen(string Device, PDPixels Bounds, PDPixels Work, double Scale);
internal readonly record struct PopupAnchor(string Device, PopupPoint At);
internal enum PopupHome { Card, Corner, Top }

internal static class PopupGeometry
{
    internal static int Pixel(double units, double scale) => (int)Math.Round(units * scale);
    internal static PDPixels Pixels(double x, double y, double width, double height, double scale) =>
        new(Pixel(x, scale), Pixel(y, scale), Pixel(width, scale), Pixel(height, scale));

    internal static PopupScreen? Nearest(IEnumerable<PopupScreen> screens, PopupPoint pointer) =>
        screens.OrderBy(s => Contains(s.Bounds, pointer) ? 0 : 1).ThenBy(s => Distance(s.Bounds, pointer))
            .Select(s => (PopupScreen?)s).FirstOrDefault();
    internal static PopupScreen? Find(IEnumerable<PopupScreen> screens, string device) =>
        screens.Where(s => s.Device == device).Select(s => (PopupScreen?)s).FirstOrDefault();

    internal static bool PassedThreshold(PopupPoint start, PopupPoint pointer, double scale) =>
        DistanceSquared(start, pointer) > Square(4 * scale);

    internal static PopupPoint Grab(PDPixels frame, PopupPoint pointer, double scale) =>
        new((pointer.X - frame.X) / scale, (pointer.Y - frame.Y) / scale);

    internal static bool OnCard(PDPixels frame, PopupPoint pointer, PopupInset inset, double scale)
    {
        var grab = Grab(frame, pointer, scale);
        return grab.X >= inset.Left && grab.Y >= inset.Top &&
            grab.X < frame.Width / scale - inset.Right && grab.Y < frame.Height / scale - inset.Bottom;
    }

    internal static bool Fits(PDPixels frame, PDPixels work) => frame.Width <= work.Width && frame.Height <= work.Height;

    internal static PDPixels Clamp(PDPixels frame, PDPixels work) => frame with
    {
        X = Math.Clamp(frame.X, work.X, Math.Max(work.X, work.Right - frame.Width)),
        Y = Math.Clamp(frame.Y, work.Y, Math.Max(work.Y, work.Bottom - frame.Height)),
    };

    internal static PDPixels Drag(PopupPoint pointer, PopupPoint grab, double width, double height, PopupScreen screen) =>
        Clamp(new((int)Math.Round(pointer.X - grab.X * screen.Scale), (int)Math.Round(pointer.Y - grab.Y * screen.Scale),
            Pixel(width, screen.Scale), Pixel(height, screen.Scale)), screen.Work);

    internal static PopupAnchor Save(PDPixels frame, PopupScreen screen, PopupInset inset) =>
        new(screen.Device, Card(frame, inset, screen.Scale));

    internal static PDPixels Restore(PopupAnchor anchor, PopupScreen screen, double width, double height, PopupInset inset) =>
        Clamp(new((int)Math.Round(anchor.At.X - inset.Left * screen.Scale), (int)Math.Round(anchor.At.Y - inset.Top * screen.Scale),
            Pixel(width, screen.Scale), Pixel(height, screen.Scale)), screen.Work);

    internal static bool NearHome(PDPixels frame, PopupScreen screen, PDPixels home, PopupScreen homeScreen, PopupInset inset, PopupHome edge)
    {
        if (screen.Device != homeScreen.Device) return false;
        PopupPoint At(PDPixels bounds, double scale) => edge switch
        {
            PopupHome.Corner => new(bounds.Right - inset.Right * scale, bounds.Bottom - inset.Bottom * scale),
            PopupHome.Top => new(bounds.X + (bounds.Width + (inset.Left - inset.Right) * scale) / 2, bounds.Y + inset.Top * scale),
            _ => Card(bounds, inset, scale),
        };
        return DistanceSquared(At(frame, screen.Scale), At(home, homeScreen.Scale)) <= Square(24 * screen.Scale);
    }

    private static PopupPoint Card(PDPixels frame, PopupInset inset, double scale) =>
        new(frame.X + inset.Left * scale, frame.Y + inset.Top * scale);
    private static bool Contains(PDPixels bounds, PopupPoint p) => p.X >= bounds.X && p.X < bounds.Right && p.Y >= bounds.Y && p.Y < bounds.Bottom;
    private static double Distance(PDPixels bounds, PopupPoint p) =>
        Square(Math.Max(0, Math.Max(bounds.X - p.X, p.X - bounds.Right))) +
        Square(Math.Max(0, Math.Max(bounds.Y - p.Y, p.Y - bounds.Bottom)));
    private static double DistanceSquared(PopupPoint a, PopupPoint b) => Square(a.X - b.X) + Square(a.Y - b.Y);
    private static double Square(double value) => value * value;
}

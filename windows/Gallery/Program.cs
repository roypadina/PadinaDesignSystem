using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PadinaDesign;
using static PadinaDesign.PD;

namespace Gallery;

/// <summary>Draws every part to PNG files, light and dark, with invented data: <c>Gallery &lt;folder&gt; [name …]</c>. No window opens.
/// <c>Gallery show &lt;name&gt; [dark]</c> opens one in a window, to try it with the mouse and the keys;
/// with <c>tray</c> as the panel over the tray, with two notifications after it.</summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["show", var one, ..])
        {
            var app = new Application();
            PDLook.Start(app, "Harbor", icon: Anchor(), dark: args.Contains("dark"));
            var sample = Samples.All.First(s => s.Name == one);
            if (args.Contains("tray"))
            {
                PDPanelWindow Open()
                {
                    var panel = new PDPanelWindow(sample.Width, sample.Height) { Content = sample.Make(), StaysOpen = () => !args.Contains("closes") };
                    panel.ShowAtTray();
                    return panel;
                }
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                var open = Open();
                if (args.Contains("again"))
                {
                    // A new panel every five seconds, with what Windows and the library say of the room: for a change of the scale.
                    var often = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                    often.Tick += (_, _) =>
                    {
                        open.Close();
                        open = Open();
                        File.AppendAllText("room.txt", $"{DateTime.Now:HH:mm:ss} room {PDScreen.Room()} · Windows said at the start {SystemParameters.WorkArea} · panel {open.Left},{open.Top} {open.ActualWidth}×{open.ActualHeight}\n");
                    };
                    often.Start();
                }
                _ = app.Dispatcher.InvokeAsync(async () =>
                {
                    await Task.Delay(1500);
                    var island = new Border { Width = 320, Height = 44, CornerRadius = new CornerRadius(0, 0, 22, 22), Child = Text("Point at me", PDFont.BodyStrong) }.Color(Border.BackgroundProperty, PDColor.Hero);
                    if (args.Contains("top"))
                    {
                        PDPopup.Show(new(new PDSign(PDRole.News, PDGlyph.Bell), "Point at me") { Look = PDPopupLook.Own, Place = PDPopupPlace.TopEdge, Body = island, Opened = open => island.Height = open ? 130 : 44 });
                        PDPopup.Show(new(new PDSign(PDRole.Turn, PDGlyph.Warning, 44), "Check the mooring") { Look = PDPopupLook.Capsule, Place = PDPopupPlace.Top, Text = "The line is loose.", Buttons = [new("Open", () => { }), new("Later", () => { })] });
                    }
                    foreach (var look in new[] { PDPopupLook.Island, PDPopupLook.Card })
                        PDPopup.Show(new(new PDSign(PDRole.Turn, PDGlyph.Warning, 44), "Check the mooring")
                        {
                            Look = look, Text = "The line is loose.",
                            Buttons = [new("Open", () => { }), new("Later", Items: [new("In an hour", () => { }), new("Tomorrow", () => { })])],
                        });
                });
                return app.Run();
            }
            return app.Run(new PDWindow("Harbor", sample.Make(), sample.Width, sample.Height > 0 ? sample.Height : 820));
        }
        var folder = args.Length > 0 && args[0] != "parts" ? args[0] : "pictures";
        Directory.CreateDirectory(folder);
        
        PDLook.Start(new Application(), "Harbor", icon: Anchor(), dark: false);
        if (args is ["parts", var place]) { Examples.Write(place); return 0; }
        var failed = PDContrast.Problems(PDAccent.Sky).Count + Checks.Failed();
        foreach (var dark in new[] { false, true })
        {
            PDLook.Use(dark);
            foreach (var (name, make, width, height, title) in Samples.All)
            {
                if (args.Length > 1 && !args.Skip(1).Contains(name)) continue;
                try
                {
                    PDPicture.Save(make(), Path.Combine(folder, $"{name}-{(dark ? "dark" : "light")}.png"), width, height, title: title, rounded: height > 0);
                }
                catch (Exception e)
                {
                    failed++;
                    Console.WriteLine($"{name}: {e}");
                }
            }
        }
        return failed;
    }

    /// <summary>The invented app's icon.</summary>
    private static ImageSource Anchor()
    {
        var back = new GeometryDrawing(new LinearGradientBrush(Color.FromRgb(0x4F, 0x8F, 0xD6), Color.FromRgb(0x1F, 0x4E, 0x8C), 90), null, new RectangleGeometry(new Rect(0, 0, 64, 64), 15, 15));
        var pen = new Pen(Brushes.White, 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var anchor = new GeometryDrawing(null, pen, Geometry.Parse("M32,24 V50 M22,30 H42 M14,38 C15,47 23,50 32,50 C41,50 49,47 50,38 M32,12 A6,6 0 1 1 31.9,12"));
        var image = new DrawingImage(new DrawingGroup { Children = { back, anchor } });
        image.Freeze();
        return image;
    }
}

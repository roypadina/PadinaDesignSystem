using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PadinaDesign;
using static PadinaDesign.PD;

namespace Gallery;

/// <summary>Draws every part to PNG files, light and dark, with invented data: <c>Gallery &lt;folder&gt; [name …]</c>. No window opens.</summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var folder = args.Length > 0 ? args[0] : "pictures";
        Directory.CreateDirectory(folder);
        
        PDLook.Start(new Application(), "Harbor", icon: Anchor(), dark: false);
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

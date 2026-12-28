using System.Windows;
using System.Windows.Controls;
using PadinaDesign;

namespace PadinaKit;

/// <summary>The anonymous usage data settings and the last report viewer.</summary>
public static class UsageSettings
{
    internal const double ReportWidth = 520;

    /// <summary>Builds the Usage Data group when the app has a built-in endpoint.</summary>
    public static PDGroup? Group(UsageData usage, Window? owner = null)
    {
        if (!usage.HasEndpoint) return null;
        return new PDGroup("Usage Data",
            "Once a day: app version, Windows version, how the app was installed, its update settings, which features are on and counts such as launches and Settings opened, with a random ID that isn't tied to you or your PC. Turning this off deletes the ID.",
            null, new PDToggle("Share anonymous usage data", usage.Enabled, value => usage.Enabled = value),
            new PDLine("Last report", "", new PDButton("Show the last report", () => Show(usage.LastReport, owner),
                "See exactly what was sent", small: true)));
    }

    private static void Show(string? report, Window? owner)
    {
        PDWindow? window = null;
        window = new PDWindow("Last Usage Report", Body(report, () => window!.Close()), ReportWidth)
        {
            Owner = owner, ShowInTaskbar = owner is null,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner
        };
        window.Bring();
    }

    internal static FrameworkElement Body(string? report, Action close)
    {
        var done = new PDButton("Done", close, "Close (Esc)", PDButtonKind.Filled) { IsDefault = true, IsCancel = true };
        UIElement body = report is null ? new PDNothing("No usage report has been sent yet.", PDGlyph.Info) : new TextBox
        {
            Text = report, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 350,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = PDFont.MonoFamily
        }.Named("Last usage report JSON");
        return new PDSetupSheet("Last Usage Report", "", body, [done]);
    }
}

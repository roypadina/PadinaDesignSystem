using System.Windows;
using System.Windows.Controls;
using PadinaDesign;

namespace PadinaKit;

/// <summary>The anonymous usage data settings and the last report viewer.</summary>
public static class UsageSettings
{
    internal const double ReportWidth = 520;

    /// <summary>Builds the Usage Data group when the app has a built-in endpoint.</summary>
    /// <param name="never">See <see cref="UsageData.Explanation"/>.</param>
    public static PDGroup? Group(UsageData usage, string never, Window? owner = null)
    {
        if (!usage.HasEndpoint) return null;
        return new PDGroup("Usage Data",
            usage.Explanation(never), null, new PDToggle("Share anonymous usage data", usage.Enabled, value => usage.Enabled = value),
            new PDLine("Last report", "", new PDButton("Show", () => Show(usage.LastReport, owner),
                "See exactly what was sent", small: true).Named("Show the last report")));
    }

    /// <summary>The same switch with one short line, for the Welcome window, when the app has a built-in endpoint.</summary>
    /// <param name="where">Where the switch is later, as the user sees it: "Settings › General".</param>
    public static PDGroup? WelcomeGroup(UsageData usage, string where)
    {
        if (!usage.HasEndpoint) return null;
        return new PDGroup("", new PDToggle("Share anonymous usage data", usage.Enabled, value => usage.Enabled = value, usage.WelcomeLine(where)));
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

using System.Windows;
using System.Windows.Automation;
using PadinaDesign;
using static PadinaDesign.PD;

namespace PadinaKit;

/// <summary>Software Update settings in the app's existing Settings window.</summary>
public static class UpdateSettings
{
    /// <summary>Shows the automatic check and install switches, with the last result and Check Now.</summary>
    public static PDGroup Group(Updater updater)
    {
        var check = new PDToggle("Check for updates automatically", updater.CheckAutomatically, on => updater.CheckAutomatically = on);
        var install = new PDToggle("Install updates automatically", updater.InstallAutomatically, on => updater.InstallAutomatically = on,
            "When the PC is idle and the app can stop");
        var run = new PDButton("Check Now", () => _ = updater.CheckNow(), "Check for updates now", small: true);
        var result = Text(updater.LastCheckResult, PDFont.Caption, PDColor.SecondaryInk, wrap: true);
        AutomationProperties.SetLiveSetting(result, AutomationLiveSetting.Polite);
        var row = new PDBlock(Fill(result.Margin(0, 0, 12), right: run));
        var group = new PDGroup("Software Update", check, install, row);
        check.IsEnabled = install.IsEnabled = updater.Enabled;

        void Refresh(UpdateState state)
        {
            run.IsEnabled = updater.Enabled && state.Status is not (UpdateStatus.Checking or UpdateStatus.Downloading or UpdateStatus.Installing);
            result.Text = state.Status == UpdateStatus.Checking ? "Checking for updates…" : updater.LastCheckResult;
        }

        group.Loaded += (_, _) =>
        {
            check.On = updater.CheckAutomatically;
            install.On = updater.InstallAutomatically;
            updater.Changed += Refresh;
            Refresh(updater.State);
        };
        group.Unloaded += (_, _) => updater.Changed -= Refresh;
        Refresh(updater.State);
        return group;
    }
}

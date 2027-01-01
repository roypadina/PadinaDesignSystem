using System.Windows;
using System.Windows.Automation;
using PadinaDesign;
using static PadinaDesign.PD;

namespace PadinaKit;

/// <summary>The Updates group in the app's existing Settings window.</summary>
public static class UpdateSettings
{
    private static readonly (UpdatePopUp Value, string Words)[] Choices =
        [(UpdatePopUp.WhenOut, "When it is out"), (UpdatePopUp.Weekly, "Once a week"), (UpdatePopUp.Never, "Never")];

    /// <summary>Shows the offer, update preferences, release notes and the latest check result.</summary>
    public static PDGroup Group(Updater updater)
    {
        var offer = Text("", PDFont.BodyStrong, wrap: true);
        var open = new PDButton("What's New and Install…", () => _ = updater.ShowUpdate(), "Read the changes and install the update", small: true);
        var ready = new PDBlock(Fill(offer.Margin(0, 0, 12), right: open));
        var check = new PDToggle("Check for new versions every day", updater.CheckAutomatically, on => updater.CheckAutomatically = on);
        var refreshing = false;
        var popUp = new PDPicker<UpdatePopUp>("Pop-up about a new version", Choices, updater.PopUp, value =>
        {
            if (!refreshing) updater.PopUp = value;
        });
        var install = new PDToggle("Install updates automatically", updater.InstallAutomatically, on => updater.InstallAutomatically = on,
            "When the PC is idle and the app can stop");
        var all = new PDButton("All Versions…", () => ReleaseNotesView.OpenAll(updater.App), "Open the notes for every release", small: true);
        var run = new PDButton("Check for Updates…", () => _ = updater.CheckNow(), "Look for a newer version", small: true);
        var result = Text(updater.LastCheckResult, PDFont.Caption, PDColor.SecondaryInk, wrap: true);
        AutomationProperties.SetLiveSetting(result, AutomationLiveSetting.Polite);
        var row = new PDBlock(Fill(result.Margin(0, 0, 12), right: run));
        var group = new PDGroup("Updates", Caption(), null, ready, check, popUp, install, new PDLine("Release notes", control: all), row);
        check.IsEnabled = install.IsEnabled = updater.Enabled;

        string Caption() => updater.CheckAutomatically ? "A new version always shows in the tray menu and here."
            : "The app looks for a new version only when you ask it to.";

        void RefreshSettings()
        {
            refreshing = true;
            check.On = updater.CheckAutomatically;
            install.On = updater.InstallAutomatically;
            popUp.Box.SelectedIndex = Array.FindIndex(Choices, choice => choice.Value == updater.PopUp);
            popUp.IsEnabled = updater.Enabled && updater.CheckAutomatically;
            group.Caption = Caption();
            refreshing = false;
        }

        void Refresh(UpdateState _)
        {
            var state = updater.State;
            var version = updater.OfferedVersion;
            ready.Visibility = version is null ? Visibility.Collapsed : Visibility.Visible;
            offer.Text = version is null ? "" : $"Version {version} is ready";
            run.IsEnabled = updater.Enabled && state.Status is not (UpdateStatus.Checking or UpdateStatus.Downloading or UpdateStatus.Installing);
            open.IsEnabled = state.Version is not null || run.IsEnabled;
            result.Text = state.Status == UpdateStatus.Checking ? "Checking for updates…" : updater.LastCheckResult;
        }

        group.Loaded += (_, _) =>
        {
            updater.Changed += Refresh;
            updater.SettingsUpdated += RefreshSettings;
            RefreshSettings();
            Refresh(updater.State);
        };
        group.Unloaded += (_, _) =>
        {
            updater.Changed -= Refresh;
            updater.SettingsUpdated -= RefreshSettings;
        };
        RefreshSettings();
        Refresh(updater.State);
        return group;
    }
}

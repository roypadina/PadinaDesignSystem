using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using PadinaDesign;
using static PadinaDesign.PD;

namespace PadinaKit;

/// <summary>One report window per app, with the draft kept between opens.</summary>
public sealed class ReportWindow
{
    internal const double Width = 540;
    private readonly KitApp app;
    private readonly FeedbackClient client;
    private readonly Func<IReadOnlyList<string>> diagnostics;
    private readonly Action? bugSent;
    private readonly Stopwatch age = new();
    private PDWindow? window;
    private FeedbackKind kind;
    private string title = "", details = "";
    private bool includeDetails = true, sending;
    private FeedbackResult? result;

    /// <summary>Creates the presenter. Extra details are the app's non-identifying diagnostic lines.</summary>
    public ReportWindow(KitApp app, int build, Func<IReadOnlyList<string>>? extraDetails = null, Action? bugSent = null)
    {
        this.app = app;
        this.bugSent = bugSent;
        client = new FeedbackClient(app);
        diagnostics = () => [FeedbackClient.SystemDetails(app, build), .. extraDetails?.Invoke() ?? []];
    }

    /// <summary>Opens or brings forward the requested issue form.</summary>
    public void Show(FeedbackKind requested)
    {
        if (result?.Number is not null)
        {
            window?.Close();
            result = null;
        }
        if (!sending) kind = requested;
        if (!age.IsRunning) age.Start();
        if (window is null)
        {
            window = new PDWindow($"{app.Name} Feedback", new Border(), Width);
            window.Closed += (_, _) => window = null;
        }
        Refresh(focus: true);
        window.Bring();
    }

    private void Refresh(bool focus = false)
    {
        if (window is null) return;
        var view = result is { Number: not null } sent ? Sent(sent) : Form(focus);
        // Retain the design window's size-to-content scroll host.
        if (window.Content is ScrollViewer { Content: Border host }) host.Child = view;
    }

    internal FrameworkElement Form(bool focus = false)
    {
        var attached = diagnostics();
        var intro = Text("", PDFont.Body, PDColor.SecondaryInk, wrap: true);
        var titleBox = new TextBox { Text = title, MaxLength = FeedbackClient.TitleLimit }.Named("Title");
        var detailsBox = new TextBox
        {
            Text = details, MaxLength = FeedbackClient.DetailsLimit, Height = 150, AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalContentAlignment = VerticalAlignment.Top
        }.Named("Details");
        var count = Text("", PDFont.Caption, PDColor.SecondaryInk);
        var kindBox = new ComboBox { ItemsSource = new[] { "Bug Report", "Feature Request" }, SelectedIndex = (int)kind }.Named("Kind");
        var check = new CheckBox { Content = "Include app and system details", IsChecked = includeDetails };
        var attachment = Text(string.Join(" · ", attached), PDFont.Caption, PDColor.SecondaryInk, wrap: true);
        var relay = app.FeedbackEndpoint is not null;
        var privacy = Text(relay
            ? "This becomes a public issue on GitHub. No GitHub account needed. Leave out names and anything private."
            : "This opens GitHub's issue form in your browser, filled in. Leave out names and anything private.",
            PDFont.Meta, PDColor.SecondaryInk, wrap: true);
        var fallback = new PDButton("Open on GitHub", () => OpenFallback(attached), "Open the prefilled report in your browser")
            { HorizontalAlignment = HorizontalAlignment.Left };
        var status = result?.Failure is { } failure ? new PDBanner(FeedbackClient.Message(failure)) : null;
        var progress = sending ? Text("Sending…", PDFont.Meta, PDColor.SecondaryInk) : null;
        if (status is not null) Announce(status, AutomationLiveSetting.Assertive);
        if (progress is not null) Announce(progress, AutomationLiveSetting.Polite);
        var send = new PDButton(!relay ? "Continue on GitHub" : status is not null ? "Try Again" : "Send",
            () => Submit(attached), "Send the report", PDButtonKind.Filled) { IsDefault = true };
        var cancel = new PDButton("Cancel", () => window?.Close(), "Close and keep the draft (Esc)").Cancel();

        void UpdateKind()
        {
            bool bug = kind == FeedbackKind.Bug;
            intro.Text = bug ? "Something not working as it should? Describe it and I'll look into it."
                : "Missing something? Describe what you're trying to do. Good ideas usually ship fast.";
            PDHint.SetText(titleBox, bug ? "Short summary, like “Alert didn't show”" : "Short summary of the idea");
            PDHint.SetText(detailsBox, bug ? "What happened, and what did you expect instead? Steps to make it happen again help a lot."
                : "What are you trying to do, and what would you like the app to do?");
        }

        void UpdateFields()
        {
            titleBox.FlowDirection = Direction(title);
            detailsBox.FlowDirection = Direction(details);
            count.Text = $"{details.Length} of {FeedbackClient.DetailsLimit} characters";
            count.Visibility = details.Length > FeedbackClient.DetailsLimit - 500 ? Visibility.Visible : Visibility.Collapsed;
            send.IsEnabled = fallback.IsEnabled = !sending && !string.IsNullOrWhiteSpace(title) && !string.IsNullOrWhiteSpace(details);
        }

        kindBox.SelectionChanged += (_, _) => { kind = (FeedbackKind)kindBox.SelectedIndex; UpdateKind(); };
        titleBox.TextChanged += (_, _) => { title = titleBox.Text; UpdateFields(); };
        detailsBox.TextChanged += (_, _) => { details = detailsBox.Text; UpdateFields(); };
        check.Checked += (_, _) => includeDetails = true;
        check.Unchecked += (_, _) => includeDetails = false;
        foreach (var field in new Control[] { kindBox, titleBox, detailsBox, check }) field.IsEnabled = !sending;
        UpdateKind();
        UpdateFields();
        var body = V(10, kindBox, intro, titleBox, detailsBox, count, check, attachment, privacy, status);
        if (focus && !sending) titleBox.Loaded += (_, _) => titleBox.Focus();
        return new PDSetupSheet($"{app.Name} Feedback", "", body, [cancel, send],
            sending ? progress : relay ? fallback : null);
    }

    private async void Submit(IReadOnlyList<string> attached)
    {
        if (sending || string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(details)) return;
        if (app.FeedbackEndpoint is null) { OpenFallback(attached); return; }

        sending = true;
        result = null;
        Refresh();
        var reportKind = kind;
        // The relay's three-second form age starts when the form first opens.
        var wait = TimeSpan.FromSeconds(3) - age.Elapsed;
        if (wait > TimeSpan.Zero) await Task.Delay(wait);
        result = await client.SendAsync(reportKind, title, details, includeDetails ? attached : null,
            Math.Max(3, (int)age.Elapsed.TotalSeconds));
        sending = false;
        if (result.Number is not null)
        {
            ClearDraft();
            if (reportKind == FeedbackKind.Bug) bugSent?.Invoke();
        }
        Refresh();
    }

    private void OpenFallback(IReadOnlyList<string> attached)
    {
        var url = client.GitHubUrl(kind, title.Trim(), details, includeDetails ? attached : null);
        if (!ContactLinks.Open(url)) return;
        ClearDraft();
        result = null;
        window?.Close();
    }

    private void ClearDraft()
    {
        title = details = "";
        includeDetails = true;
        age.Reset();
    }

    internal FrameworkElement Sent(FeedbackResult sent)
    {
        var done = new PDButton("Done", () => window?.Close(), "Close the report window (Enter)", PDButtonKind.Filled)
            { IsDefault = true, IsCancel = true };
        var view = new PDSetupSheet($"Thanks! Issue #{sent.Number} is open.",
            "I can't reply to you directly. Follow the issue on GitHub for updates.", null,
            [new PDButton("View Issue", () => ContactLinks.Open(sent.Link), "Open the issue in your browser"), done]);
        view.Loaded += (_, _) => { if (window?.IsVisible == true) done.Focus(); };
        return view;
    }

    private static void Announce(FrameworkElement element, AutomationLiveSetting setting)
    {
        AutomationProperties.SetLiveSetting(element, setting);
        element.Loaded += (_, _) =>
            UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}

internal static class ContactLinks
{
    internal static bool Open(Uri link)
    {
        if (!link.IsAbsoluteUri || link.Scheme != "https") return false;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(link.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }
}

/// <summary>Standard report commands for the tray menu.</summary>
public static class ContactMenu
{
    /// <summary>Report a Bug and Request a Feature, in that order.</summary>
    public static IReadOnlyList<PDMenuEntry> Entries(ReportWindow report) =>
        [new("Report a Bug…", () => report.Show(FeedbackKind.Bug)), new("Request a Feature…", () => report.Show(FeedbackKind.Feature))];
}

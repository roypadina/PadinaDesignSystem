using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;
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
    private readonly string? supporterNote;
    private readonly Stopwatch age = new();
    private DispatcherTimer? unsaved;  // runs while the kept draft is older than the text
    private PDWindow? window;
    private FeedbackKind kind;
    private string title = "", details = "";
    private bool includeDetails = true, sending;
    private FeedbackResult? result;

    /// <summary>Creates the presenter. Extra details are the app's non-identifying diagnostic lines.</summary>
    public ReportWindow(KitApp app, int build, Func<IReadOnlyList<string>>? extraDetails = null, Action? bugSent = null,
        string? supporterNote = null)
    {
        this.app = app;
        this.bugSent = bugSent;
        this.supporterNote = supporterNote;
        client = new FeedbackClient(app);
        diagnostics = () => [FeedbackClient.SystemDetails(app, build), .. extraDetails?.Invoke() ?? []];
    }

    /// <summary>For the updater's <c>busyWith</c>: words while a report is being written or sent, otherwise null. The draft ends with the app, unless it is kept: <see cref="KeepDraft"/>.</summary>
    public string? BusyWith => sending || (window is not null && !string.IsNullOrWhiteSpace(title + details)) ? "your report is not sent yet" : null;

    /// <summary>The text that is not sent yet, also while the window is closed or a send still runs; null when there is none.
    /// An app that has its own place for drafts puts it back here: the window stays closed, and null changes nothing.
    /// IncludeDetails is the user's choice about the app and system details. Keep it with the text, or more is sent than they chose.</summary>
    public (FeedbackKind Kind, string Title, string Details, bool IncludeDetails)? Draft
    {
        get => string.IsNullOrWhiteSpace(title + details) ? null : (kind, title, details, includeDetails);
        set
        {
            if (value is not { } draft) return;
            (kind, title, details, includeDetails) = draft;
            Refresh();
        }
    }

    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(0.5), Later = TimeSpan.FromSeconds(10);
    private string DraftFile => Path.Combine(app.DataFolder, "report-draft.json");

    /// <summary>Call it once at the start: a report that is not sent is back after a quit, an update or a crash. It is one file in the
    /// app's data folder, half a second behind the typing, and goes when the report is sent or its text is cleared.
    /// A report that is on its way while the app ends comes back too, sent or not: losing it would be worse.</summary>
    public void KeepDraft()
    {
        try
        {
            if (KitFiles.ReadIfThere(DraftFile) is { } data && JsonSerializer.Deserialize<KeptDraft>(data, Whole) is { } kept)
                Draft = (kept.Kind, kept.Title, kept.Details, kept.IncludeDetails);
        }
        catch (JsonException) { }
        unsaved = new() { Interval = Soon };
        unsaved.Tick += (_, _) => SaveDraft();
        unsaved.Dispatcher.ShutdownStarted += (_, _) => { if (unsaved.IsEnabled) SaveDraft(); };
    }

    private void SaveDraft()
    {
        if (unsaved is null) return;
        unsaved.Stop();
        try
        {
            if (Draft is var (kind, title, details, includeDetails))
                KitFiles.Write(DraftFile, JsonSerializer.SerializeToUtf8Bytes(new KeptDraft(kind, title, details, includeDetails)));
            else KitFiles.Retrying(() => File.Delete(DraftFile));
            unsaved.Interval = Soon;
        }
        catch (DirectoryNotFoundException) { }  // nothing was ever saved
        catch (Exception e) when (KitFiles.IsFileError(e))
        {
            unsaved.Interval = Later;
            unsaved.Start();
        }
    }

    private sealed record KeptDraft([property: JsonConverter(typeof(JsonStringEnumConverter<FeedbackKind>))] FeedbackKind Kind,
        string Title, string Details, bool IncludeDetails);

    private static readonly JsonSerializerOptions Whole = new() { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    internal HttpClient Http { init => client = new FeedbackClient(app) { Http = value }; }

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
        var view = result is { Number: not null } sent ? Sent(sent) : Form(result?.Failure, focus);
        // Retain the design window's size-to-content scroll host.
        if (window.Content is ScrollViewer { Content: Border host }) host.Child = view;
    }

    internal FrameworkElement Form(FeedbackFailure? failure = null, bool focus = false)
    {
        var attached = diagnostics();
        var intro = Text("", PDFont.Body, PDColor.SecondaryInk, wrap: true);
        var titleBox = new TextBox { Text = title, MaxLength = FeedbackClient.TitleLimit }.Named("Title");
        var detailsBox = new TextBox
        {
            Text = details, MaxLength = FeedbackClient.DetailsLimit, Height = 150, AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalContentAlignment = VerticalAlignment.Stretch
        }.Named("Details");
        var detailsHint = new DetailsHint
        {
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(9, 5, 9, 0),
            FontFamily = PDFont.Body.Family, FontSize = PDFont.Body.Size,
            TextWrapping = TextWrapping.Wrap, IsHitTestVisible = false
        }.Color(TextBlock.ForegroundProperty, PDColor.SecondaryInk);
        var detailsField = new Grid { Children = { detailsBox, detailsHint } };
        var count = Text("", PDFont.Caption, PDColor.SecondaryInk);
        var note = string.IsNullOrWhiteSpace(supporterNote) ? null
            : Said(supporterNote, PDFont.Meta, PDColor.SecondaryInk, wrap: true);
        var check = new CheckBox { Content = "Include app and system details", IsChecked = includeDetails };
        var attachment = Text(string.Join(" · ", attached), PDFont.Caption, PDColor.SecondaryInk, wrap: true);
        var relay = app.FeedbackEndpoint is not null;
        var privacy = Text(relay
            ? "This becomes a public issue on GitHub. No GitHub account needed. Leave out names and anything private."
            : "This opens GitHub's issue form in your browser, filled in. Leave out names and anything private.",
            PDFont.Meta, PDColor.SecondaryInk, wrap: true);
        var globe = Icon(PDGlyph.Globe, 14, PDColor.SecondaryInk).Margin(0, 2, 8);
        globe.VerticalAlignment = VerticalAlignment.Top;
        var fallback = new PDButton("Open on GitHub Instead", () => OpenFallback(attached),
            "Open the prefilled report in your browser", PDButtonKind.Plain)
            { Padding = new Thickness(0, 3, 6, 3) }.Color(Control.ForegroundProperty, PDColor.Accent);
        var status = failure is { } reason ? new PDBanner(FeedbackClient.Message(reason)) : null;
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
            var titleHint = bug ? "Short summary of the problem" : "Short summary of the idea";
            PDHint.SetText(titleBox, titleHint);
            AutomationProperties.SetHelpText(titleBox, titleHint);
            detailsHint.Text = bug ? "What happened, and what did you expect instead? Steps to make it happen again help a lot."
                : "What are you trying to do, and what would you like the app to do?";
            AutomationProperties.SetHelpText(detailsBox, detailsHint.Text);
            if (note is not null) note.Visibility = bug ? Visibility.Collapsed : Visibility.Visible;
        }

        void UpdateFields()
        {
            titleBox.FlowDirection = Direction(title);
            detailsBox.FlowDirection = Direction(details);
            detailsHint.Visibility = details.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            count.Text = $"{details.Length} of {FeedbackClient.DetailsLimit} characters";
            count.Visibility = details.Length > FeedbackClient.DetailsLimit - 500 ? Visibility.Visible : Visibility.Collapsed;
            send.IsEnabled = fallback.IsEnabled = !sending && !string.IsNullOrWhiteSpace(title) && !string.IsNullOrWhiteSpace(details);
        }

        var kindBox = new PDSegments<FeedbackKind>("Kind",
            [(FeedbackKind.Bug, "Bug Report"), (FeedbackKind.Feature, "Feature Request")],
            kind, value => { kind = value; UpdateKind(); unsaved?.Start(); });
        titleBox.TextChanged += (_, _) => { title = titleBox.Text; UpdateFields(); unsaved?.Start(); };
        detailsBox.TextChanged += (_, _) => { details = detailsBox.Text; UpdateFields(); unsaved?.Start(); };
        check.Checked += (_, _) => { includeDetails = true; SaveDraft(); };
        check.Unchecked += (_, _) => { includeDetails = false; SaveDraft(); };  // at once: a crash must not undo this choice
        foreach (var field in new FrameworkElement[] { kindBox, titleBox, detailsBox, check }) field.IsEnabled = !sending;
        UpdateKind();
        UpdateFields();
        var body = V(10, kindBox, intro, titleBox, detailsField, count, note, V(2, check, attachment.Margin(25)),
            Fill(privacy, left: globe), status);
        var footer = Fill(new Border(), left: sending ? progress : relay ? fallback : null, right: H(8, cancel, send));
        if (focus && !sending) titleBox.Loaded += (_, _) => titleBox.Focus();
        return new Border { Padding = new Thickness(24, 18, 24, 18), Child = V(14, body, footer) }
            .Color(Border.BackgroundProperty, PDColor.Window);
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
        SaveDraft();
    }

    internal FrameworkElement Sent(FeedbackResult sent)
    {
        var done = new PDButton("Done", () => window?.Close(), "Close the report window (Enter)", PDButtonKind.Filled)
            { IsDefault = true, IsCancel = true };
        var check = new PDSign(PDRole.Ready, new PDIcon(PDGlyph.Check), 40) { HorizontalAlignment = HorizontalAlignment.Center };
        var heading = Text($"Thanks! Issue #{sent.Number} is open.", PDFont.Headline, wrap: true).Heading(1);
        heading.TextAlignment = TextAlignment.Center;
        Announce(heading, AutomationLiveSetting.Polite);
        var follow = Text("I can't reply to you directly. Follow the issue on GitHub for updates.",
            PDFont.Body, PDColor.SecondaryInk, wrap: true);
        follow.TextAlignment = TextAlignment.Center;
        var buttons = H(8, new PDButton("View Issue", () => ContactLinks.Open(sent.Link), "Open the issue in your browser"), done);
        buttons.HorizontalAlignment = HorizontalAlignment.Center;
        var view = new Border { Padding = new Thickness(28), Child = V(10, check, heading, follow, buttons.Margin(0, 4)) }
            .Color(Border.BackgroundProperty, PDColor.Window);
        view.Loaded += (_, _) => { if (window?.IsVisible == true) done.Focus(); };
        return view;
    }

    private static void Announce(FrameworkElement element, AutomationLiveSetting setting)
    {
        AutomationProperties.SetLiveSetting(element, setting);
        element.Loaded += (_, _) => element.Dispatcher.InvokeAsync(() =>
        {
            if (element.IsLoaded && element.IsVisible)
                UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }, DispatcherPriority.Input);
    }

    private sealed class DetailsHint : TextBlock
    {
        protected override AutomationPeer? OnCreateAutomationPeer() => null;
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

namespace PadinaKit;

/// <summary>What the updater is doing for the app.</summary>
public enum UpdateStatus
{
    Off, Idle, Checking, UpToDate, Available, Downloading, Ready, WaitingFor, Installing, Failed
}

/// <summary>When the update notice appears while automatic checks are on.</summary>
public enum UpdatePopUp { WhenOut, Weekly, Never }

/// <summary>A release's version, optional date and plain-text notes.</summary>
public sealed record UpdateNotes(string Version, string? Date, string Text)
{
    internal string Heading => Date is { Length: > 0 } ? $"{Version} — {Date}" : Version;
}

/// <summary>The current update, its plain-text notes, and the words or progress for this step.</summary>
public sealed record UpdateState(UpdateStatus Status, string? Version = null, string Notes = "",
    string? Message = null, int Progress = 0, string? BusyWith = null, bool Background = false)
{
    /// <summary>The releases between this app and the offer, newest first.</summary>
    public IReadOnlyList<UpdateNotes> Releases { get; init; } = [];
}

/// <summary>The work to finish before ending, and the app thread on which to ask about it.</summary>
/// <param name="BusyWith">Null when the app can stop, otherwise the words to show to the user, the same words as long as it is the same work.</param>
/// <param name="FinishWork">Save and finish the app's work before the updater starts the setup. The app goes on when the update
/// then has to wait, so this can be called again. The token ends an attempt that took too long.</param>
/// <param name="End">End the app after the setup starts.</param>
/// <param name="OnAppThread">Run or post an action on the app thread.</param>
/// <param name="SinceLastInput">How long the PC has been without keyboard or pointer input.</param>
public sealed record UpdaterHost(Func<string?> BusyWith, Func<CancellationToken, Task> FinishWork, Action End,
    Action<Action> OnAppThread, Func<TimeSpan> SinceLastInput);

/// <summary>The previous version after an update, or the version the setup rolled back.</summary>
public sealed record UpdateOutcome(string Version, bool Failed)
{
    /// <summary>Reads an update outcome from the setup's command-line arguments.</summary>
    public static UpdateOutcome? From(IEnumerable<string> args)
    {
        var words = args.ToArray();
        for (var i = 0; i + 1 < words.Length; i++)
        {
            var flag = words[i];
            if (flag is "--updated-from" or "--update-failed" && UpdateFeed.Number(words[i + 1]) is not null)
                return new(words[i + 1], flag == "--update-failed");
        }
        return null;
    }
}

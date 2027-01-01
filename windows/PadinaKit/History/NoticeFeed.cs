using System.Diagnostics;
using System.Windows.Threading;

namespace PadinaKit;

/// <summary>A history on the app's dispatcher, shared by its page and app commands.</summary>
public sealed class NoticeFeed(NoticeHistory history)
{
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private readonly NoticeReadState reads = new();
    private int listeners;
    private bool running, reload, check;

    public NoticeHistory.Loaded Loaded { get; private set; } = new([], false, null);
    public bool Loading { get; private set; } = true;
    public bool Clearing { get; private set; }
    public string? ClearProblem { get; private set; }
    public event Action? Changed;

    private Guid? open;
    public Guid? OpenId
    {
        get => open;
        set
        {
            dispatcher.VerifyAccess();
            open = value;
            OpenRequested = true;
            if (value is not null && (Loading || !Loaded.Entries.Any(entry => entry.Id == value))) Reload();
            Changed?.Invoke();
        }
    }

    internal bool OpenRequested { get; private set; }

    internal void SetOpen(Guid? value)
    {
        open = value;
        OpenRequested = false;
    }

    public void Reload()
    {
        dispatcher.VerifyAccess();
        reload = true;
        QueueRead();
    }

    internal void CheckDisk()
    {
        dispatcher.VerifyAccess();
        check = true;
        QueueRead();
    }

    private void QueueRead()
    {
        if (running) return;
        running = true;
        dispatcher.InvokeAsync(Read);
    }

    private async void Read()
    {
        try
        {
            while (reload || check)
            {
                var mustLoad = reload;
                reload = check = false;
                if (!mustLoad && !await Task.Run(history.ChangedOnDisk)) continue;
                NoticeHistory.Loaded result;
                try { result = await Task.Run(history.Load); }
                catch (Exception) { result = new([], false, "The notification history could not be read."); }
                if (reload) continue;
                var display = reads.Display(result, Stopwatch.GetElapsedTime(0));
                if (!Loading && ReferenceEquals(display, Loaded)) continue;
                Loaded = display;
                Loading = false;
                Changed?.Invoke();
            }
        }
        finally { running = false; }
    }

    public async Task Clear()
    {
        dispatcher.VerifyAccess();
        if (Clearing) return;
        ClearProblem = null;
        Clearing = true;
        try
        {
            var clearing = history.ClearAsync();
            Changed?.Invoke();
            await clearing;
            Reload();
        }
        catch (Exception error)
        {
            ClearProblem = $"Could not clear the notification history. {error.Message}";
        }
        finally
        {
            Clearing = false;
            Changed?.Invoke();
        }
    }

    internal void DismissClearProblem()
    {
        ClearProblem = null;
        Changed?.Invoke();
    }

    internal void Attach()
    {
        if (listeners++ == 0) history.Changed += Recorded;
    }

    internal void Detach()
    {
        if (--listeners == 0) history.Changed -= Recorded;
    }

    private void Recorded() => dispatcher.InvokeAsync(() =>
    {
        if (listeners > 0) Reload();
    }, DispatcherPriority.Background);
}

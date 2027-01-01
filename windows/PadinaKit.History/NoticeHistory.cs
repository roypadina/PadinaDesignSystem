using System.Buffers.Binary;
using System.Text;
using static PadinaKit.NoticeWhat;

namespace PadinaKit;

public sealed partial class NoticeHistory
{
    private const int MaximumEntries = 50_000;
    private const int MaximumSteps = 50;
    private const string SaveProblem = "The notification history could not be saved.";
    private const string ReadProblem = "The notification history could not be read.";
    private const string NewerProblem = "This history was written by a newer version of the app.";

    private readonly string? path;
    private readonly TimeProvider clock;
    private readonly object queue = new();
    private readonly object view = new();
    private Task tail = Task.CompletedTask;
    private Stamp? viewedStamp;
    private bool retryRead;
    private Dictionary<Guid, NoticeEntry> entries = [];
    private bool limited;

    public NoticeHistory(string? path, TimeProvider? clock = null)
    {
        this.path = path;
        this.clock = clock ?? TimeProvider.System;
    }

    public sealed record Loaded(IReadOnlyList<NoticeEntry> Entries, bool Limited, string? Problem)
    {
        internal bool NewerFile { get; init; }
    }
    public event Action? Changed;

    public bool ChangedOnDisk()
    {
        if (path is null) return false;
        Stamp? viewed;
        lock (view)
        {
            if (retryRead) return true;
            viewed = viewedStamp;
        }
        try { return GetStamp(path) != viewed; }
        catch (Exception) { return true; }
    }

    public void Present(NoticeEntry entry, string? code = null, string who = NoticeWho.App, DateTimeOffset? at = null) =>
        Present(entry, code, who, at, wait: false);

    public void PresentNow(NoticeEntry entry, string? code = null, string who = NoticeWho.App, DateTimeOffset? at = null) =>
        Present(entry, code, who, at, wait: true);

    private void Present(NoticeEntry entry, string? code, string who, DateTimeOffset? at, bool wait) =>
        RecordAt(at, wait, time =>
        {
            var exists = entries.ContainsKey(entry.Id);
            var step = new NoticeStep(time, exists ? ShownAgain : Shown, who, code);
            if (exists) return AddSteps(entry.Id, [step]);
            return Insert(entry with { Steps = [step] });
        });

    public void Begin(NoticeEntry entry) => Record(() => Insert(entry));
    public void BeginNow(NoticeEntry entry) => Record(() => Insert(entry), wait: true);
    public void Step(Guid id, NoticeStep step) => Record(() => AddSteps(id, [step]));
    public void StepNow(Guid id, NoticeStep step) => Record(() => AddSteps(id, [step]), wait: true);

    public Task<Loaded> Load() => Enqueue(Read);
    public Loaded LoadNow() => Load().GetAwaiter().GetResult();

    public void Clear() => ClearAsync().GetAwaiter().GetResult();

    /// <summary>Queues clearing now, before later recordings, and completes after the file is replaced.</summary>
    public Task ClearAsync() => EditAsync(() =>
    {
        if (path is not null)
        {
            if (BrokenPath != Path.GetFullPath(path)) File.Delete(BrokenPath);
            DeleteDrafts(_ => true);
        }
        Replace([], limited: false);
        return (true, true);
    });

    /// <summary>The predicate runs on the history worker and must not call back into this history.</summary>
    public IReadOnlyList<NoticeEntry> Remove(Func<NoticeEntry, bool> predicate) => Edit(() =>
    {
        var removed = RemoveMatching(predicate);
        return (removed, removed.Length != 0);
    });

    public void Restore(IReadOnlyList<NoticeEntry> entries)
    {
        NoticeEntry[] restored;
        try { restored = entries.ToArray(); }
        catch (Exception error) { throw new NoticeHistoryException(SaveProblem, error); }

        Edit(() =>
        {
            var updated = new Dictionary<Guid, NoticeEntry>(this.entries);
            foreach (var entry in restored) updated.TryAdd(entry.Id, Compact(entry));
            if (updated.Count == this.entries.Count) return (false, false);
            Replace(updated, limited);
            return (true, true);
        });
    }

    public int Trim(int days, DateTimeOffset? now = null) => Edit(() =>
    {
        var time = now ?? clock.GetUtcNow();
        var cutoff = Cutoff(days, time);
        if (path is not null)
        {
            if (BrokenPath != Path.GetFullPath(path) && GetStamp(BrokenPath) is { } broken && broken.Modified < cutoff.UtcTicks)
                File.Delete(BrokenPath);
            DeleteDrafts(draft => File.GetLastWriteTimeUtc(draft).Ticks < time.UtcTicks - TimeSpan.TicksPerDay);
        }
        var removed = RemoveMatching(entry => IsOlder(entry, cutoff)).Length;
        return (removed, removed != 0);
    });

    public int? Count(int olderThanDays, DateTimeOffset? now = null) => Enqueue<int?>(() =>
    {
        try
        {
            var cutoff = Cutoff(olderThanDays, now ?? clock.GetUtcNow());
            return WithIndex(() => entries.Values.Count(entry => IsOlder(entry, cutoff)));
        }
        catch (Exception) { return null; }
    }).GetAwaiter().GetResult();

    /// <summary>The predicate runs on the history worker and must not call back into this history.</summary>
    public void InterruptOpen(Func<NoticeEntry, bool> predicate, DateTimeOffset? now = null) =>
        RecordAt(now, wait: false, time =>
        {
            var targets = entries.Values.Where(entry => entry.Steps.LastOrDefault(step => AffectsOutcome(step.What))
                is { What: Shown or ShownAgain or Snoozed } && entry.Steps[^1].What != Interrupted && predicate(entry)).ToArray();
            if (targets.Length == 0) return false;
            var interruption = new NoticeStep(time, Interrupted, NoticeWho.App, "quit");
            var updates = targets.Select(entry => AddTo(entry, [interruption])).ToArray();
            if (targets.Any(entry => entry.Steps.Count >= MaximumSteps))
            {
                var updated = new Dictionary<Guid, NoticeEntry>(entries);
                foreach (var entry in updates) updated[entry.Id] = Compact(entry);
                Replace(updated, limited);
            }
            else
            {
                Append(file =>
                {
                    foreach (var entry in targets) NoticeJson.Step(file, entry.Id, interruption);
                });
                foreach (var entry in updates) entries[entry.Id] = entry;
            }
            return true;
        });

    public bool Flush(TimeSpan? atMost = null)
    {
        Task pending;
        lock (queue) pending = tail;
        if (pending.IsCompleted) return true;
        return ((IAsyncResult)pending).AsyncWaitHandle.WaitOne(atMost ?? TimeSpan.FromSeconds(3));
    }

    public static Guid Id(string from)
    {
        const ulong prime = 1_099_511_628_211;
        const ulong offset = 14_695_981_039_346_656_037;
        var first = unchecked(offset * prime);
        var second = unchecked((offset ^ 1UL) * prime);
        foreach (var value in Encoding.UTF8.GetBytes(from))
        {
            first = unchecked((first ^ value) * prime);
            second = unchecked((second ^ value) * prime);
        }
        Span<byte> bytes = stackalloc byte[16];
        BinaryPrimitives.WriteUInt64BigEndian(bytes, first);
        BinaryPrimitives.WriteUInt64BigEndian(bytes[8..], second);
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }

    private Task<T> Enqueue<T>(Func<T> work)
    {
        lock (queue)
        {
            var next = tail.ContinueWith(_ => work(), CancellationToken.None,
                TaskContinuationOptions.HideScheduler, TaskScheduler.Default);
            tail = next;
            return next;
        }
    }

    private Loaded Read()
    {
        try
        {
            return WithIndex(() =>
            {
                lock (view) (viewedStamp, retryRead) = (indexedStamp, false);
                return new Loaded(Array.AsReadOnly(Ordered(entries).ToArray()), limited, null);
            });
        }
        catch (Exception error)
        {
            var newer = error is NoticeHistoryException { Message: NewerProblem };
            if (newer)
            {
                lock (view) (viewedStamp, retryRead) = (newerStamp, false);
            }
            else
            {
                lock (view) retryRead = true;
            }
            return new([], false, error is NoticeHistoryException problem ? problem.Message : ReadProblem) { NewerFile = newer };
        }
    }

    private T Edit<T>(Func<(T Result, bool Changed)> change) => EditAsync(change).GetAwaiter().GetResult();

    private Task<T> EditAsync<T>(Func<(T Result, bool Changed)> change) => Enqueue(() =>
    {
        try
        {
            var (result, changed) = WithIndex(change);
            if (changed) Notify();
            return result;
        }
        catch (NoticeHistoryException) { throw; }
        catch (Exception error) { throw new NoticeHistoryException(SaveProblem, error); }
    });

    private void RecordAt(DateTimeOffset? at, bool wait, Func<DateTimeOffset, bool> change)
    {
        try
        {
            var time = at ?? clock.GetUtcNow();
            Record(() => change(time), wait);
        }
        catch (Exception) { }
    }

    private void Record(Func<bool> change, bool wait = false)
    {
        var pending = Enqueue(() =>
        {
            try
            {
                if (WithIndex(change)) Notify();
            }
            catch (Exception) { }
            return true;
        });
        if (wait) pending.GetAwaiter().GetResult();
    }

    private void Notify()
    {
        if (Changed is not { } handlers) return;
        _ = Task.Run(() =>
        {
            foreach (Action handler in handlers.GetInvocationList())
            {
                try { handler(); }
                catch (Exception) { }
            }
        });
    }

    private bool Insert(NoticeEntry entry)
    {
        if (entries.ContainsKey(entry.Id)) return AddSteps(entry.Id, entry.Steps);
        entry = Compact(entry);
        if (entries.Count >= MaximumEntries)
        {
            var updated = new Dictionary<Guid, NoticeEntry>(entries) { [entry.Id] = entry };
            Replace(updated, limited);
        }
        else
        {
            Append(file => NoticeJson.Entry(file, entry));
            entries.Add(entry.Id, entry);
        }
        return true;
    }

    private bool AddSteps(Guid id, IReadOnlyList<NoticeStep> steps)
    {
        if (steps.Count == 0 || !entries.TryGetValue(id, out var entry)) return false;
        var updated = AddTo(entry, steps);
        if (updated.Steps.Count > MaximumSteps)
        {
            var replacement = new Dictionary<Guid, NoticeEntry>(entries) { [id] = Compact(updated) };
            Replace(replacement, limited);
        }
        else
        {
            Append(file =>
            {
                foreach (var step in steps) NoticeJson.Step(file, id, step);
            });
            entries[id] = updated;
        }
        return true;
    }

    private NoticeEntry[] RemoveMatching(Func<NoticeEntry, bool> predicate)
    {
        var removed = Ordered(entries).Where(predicate).ToArray();
        if (removed.Length == 0) return removed;
        var updated = new Dictionary<Guid, NoticeEntry>(entries);
        foreach (var entry in removed) updated.Remove(entry.Id);
        Replace(updated, limited);
        return removed;
    }

    private static NoticeEntry AddTo(NoticeEntry entry, IReadOnlyList<NoticeStep> steps) =>
        entry with { Steps = [.. entry.Steps, .. steps] };

    private static IOrderedEnumerable<NoticeEntry> Ordered(Dictionary<Guid, NoticeEntry> source) =>
        source.Values.OrderByDescending(entry => entry.OrderDate).ThenBy(entry => entry.Id);

    private static DateTimeOffset Cutoff(int days, DateTimeOffset now) =>
        new(Math.Max(0, now.UtcTicks - Math.Clamp(days, 1, 365) * TimeSpan.TicksPerDay), TimeSpan.Zero);

    private static bool IsOlder(NoticeEntry entry, DateTimeOffset cutoff) =>
        (entry.Steps.LastOrDefault()?.At ?? entry.OrderDate) < cutoff;

    private static NoticeEntry Compact(NoticeEntry entry)
    {
        var steps = entry.Steps;
        if (steps.Count <= MaximumSteps) return entry;
        // Keep the steps that witness the ordering and outcome, even after later noise.
        HashSet<int> keep = [0, steps.Count - 1];
        int shown = Last(steps, steps.Count, step => SetsOrder(step.What));
        int last = Last(steps, steps.Count, step => AffectsOutcome(step.What));
        int handled = Last(steps, steps.Count, step => CountsAsHandled(step.What));
        if (shown >= 0) keep.Add(shown);
        if (handled >= 0) keep.Add(handled);
        if (last >= 0)
        {
            keep.Add(last);
            if (steps[last].What == Shown && Last(steps, last, step => AffectsOutcome(step.What)) is var previous && previous >= 0)
                keep.Add(previous);
        }
        for (var i = steps.Count - 1; i >= 0 && keep.Count < MaximumSteps; i--)
            if (steps[i].Who == NoticeWho.You) keep.Add(i);
        for (var i = steps.Count - 1; keep.Count < MaximumSteps; i--) keep.Add(i);
        return entry with { Steps = keep.Order().Select(index => steps[index]).ToArray() };
    }

    private static int Last(IReadOnlyList<NoticeStep> steps, int end, Func<NoticeStep, bool> matches)
    {
        for (var i = end - 1; i >= 0; i--)
            if (matches(steps[i])) return i;
        return -1;
    }
}

public sealed class NoticeHistoryException(string message, Exception? inner = null) : Exception(message, inner);

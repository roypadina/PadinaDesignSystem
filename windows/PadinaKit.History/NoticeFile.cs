using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace PadinaKit;

public sealed partial class NoticeHistory
{
    private const FileShare ReadShare = FileShare.ReadWrite | FileShare.Delete;
    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode PrivateFolder = PrivateFile | UnixFileMode.UserExecute;

    private readonly record struct Stamp(long Size, long Modified, ulong Id = 0, uint Volume = 0);
    private string Folder => Path.GetDirectoryName(Path.GetFullPath(path!))!;
    private string BrokenPath => Path.Combine(Folder, "notices.broken.jsonl");
    private Stamp? indexedStamp, newerStamp;
    private bool indexed;
    private bool headerNeedsNewline;
    private bool needsCompaction;
    private NoticeFields header = NoticeFields.Empty;
    private long refusedAt;

    internal enum WritePhase { BeforeWrite, AfterWrite, AfterCommit }
    internal Action<WritePhase>? WriteCheckpoint { get; set; }

    private T WithIndex<T>(Func<T> work)
    {
        using var held = TakeLock();
        try { Refresh(); }
        catch (NoticeHistoryException) { throw; }
        catch (Exception error) when (KitFiles.IsFileError(error)) { throw new NoticeHistoryException(ReadProblem, error); }
        return work();
    }

    private FileStream? TakeLock()
    {
        if (path is null) return null;
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(Folder);
        else Directory.CreateDirectory(Folder, PrivateFolder);

        var lockPath = path + ".lock";
        var started = Stopwatch.GetTimestamp();
        var retry = refusedAt == 0 || Stopwatch.GetElapsedTime(refusedAt, started) >= TimeSpan.FromSeconds(30);
        while (true)
        {
            try
            {
                CheckFile(lockPath);
                var held = OpenPrivate(lockPath, FileMode.OpenOrCreate, FileShare.None);
                refusedAt = 0;
                return held;
            }
            catch (IOException error)
            {
                if (!retry || Stopwatch.GetElapsedTime(started) >= TimeSpan.FromSeconds(2))
                {
                    if (retry) refusedAt = Stopwatch.GetTimestamp();
                    throw new NoticeHistoryException(SaveProblem, error);
                }
                Thread.Sleep(5);
            }
            catch (Exception error) when (KitFiles.IsFileError(error))
            {
                throw new NoticeHistoryException(SaveProblem, error);
            }
        }
    }

    private static FileStream OpenPrivate(string file, FileMode mode, FileShare share)
    {
        var options = new FileStreamOptions { Mode = mode, Access = FileAccess.ReadWrite, Share = share };
        if (!OperatingSystem.IsWindows() && mode is FileMode.CreateNew or FileMode.OpenOrCreate)
            options.UnixCreateMode = PrivateFile;
        return new FileStream(file, options);
    }

    private static FileStream OpenRead(string path)
    {
        FileStream? opened = null;
        KitFiles.Retrying(() =>
        {
            CheckFile(path);
            opened = File.Open(path, FileMode.Open, FileAccess.Read, ReadShare);
        });
        return opened!;
    }

    private static bool CheckFile(string file)
    {
        try
        {
            var attributes = File.GetAttributes(file);
            if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Device)) != 0)
                throw new NoticeHistoryException(ReadProblem);
            return true;
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    private static Stamp? GetStamp(string file)
    {
        if (!CheckFile(file)) return null;
        if (OperatingSystem.IsWindows())
        {
            using var opened = OpenRead(file);
            if (!GetFileInformationByHandle(opened.SafeFileHandle, out var info))
                throw new IOException(ReadProblem, new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError()));
            return new((long)Combine(info.SizeHigh, info.SizeLow),
                DateTime.FromFileTimeUtc((long)Combine(info.ModifiedHigh, info.ModifiedLow)).Ticks,
                Combine(info.IdHigh, info.IdLow), info.Volume);
        }
        var details = new FileInfo(file);
        return new(details.Length, details.LastWriteTimeUtc.Ticks);

        static ulong Combine(uint high, uint low) => ((ulong)high << 32) | low;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint Attributes, CreatedLow, CreatedHigh, AccessedLow, AccessedHigh, ModifiedLow, ModifiedHigh;
        public uint Volume, SizeHigh, SizeLow, Links, IdHigh, IdLow;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation info);

    private void Refresh()
    {
        if (path is null) return;
        var stamp = GetStamp(path);
        if (indexed && stamp == indexedStamp) return;
        indexed = false;
        if (stamp is null)
        {
            Reset();
            return;
        }

        using var data = new MemoryStream();
        using (var file = OpenRead(path)) file.CopyTo(data);
        var content = data.GetBuffer().AsMemory(0, (int)data.Length);
        var firstEnd = content.Span.IndexOf((byte)'\n');
        using var first = ReadHeader(content[..(firstEnd < 0 ? content.Length : firstEnd)], out var current);
        if (first is null)
        {
            if (Path.GetFullPath(path) == BrokenPath) throw new NoticeHistoryException(SaveProblem);
            KitFiles.Retrying(() => File.Move(path, BrokenPath, overwrite: true));
            Reset();
            return;
        }
        if (!current)
        {
            newerStamp = stamp;
            throw new NoticeHistoryException(NewerProblem);
        }

        var found = new Dictionary<Guid, (NoticeEntry Entry, List<NoticeStep> Steps)>();
        if (firstEnd >= 0)
        {
            var remaining = content[(firstEnd + 1)..];
            int end;
            while ((end = remaining.Span.IndexOf((byte)'\n')) >= 0)
            {
                if (end != 0) ReadRecord(remaining[..end], found);
                remaining = remaining[(end + 1)..];
            }
        }

        var fields = first.RootElement;
        header = NoticeFields.Read(fields, "notices", "limited");
        needsCompaction = found.Count > MaximumEntries || found.Values.Any(item => item.Steps.Count > MaximumSteps);
        limited = found.Count > MaximumEntries ||
            fields.TryGetProperty("limited", out var flag) && flag.ValueKind == JsonValueKind.True;
        var loaded = found.ToDictionary(item => item.Key, item => Compact(
            item.Value.Steps.Count == item.Value.Entry.Steps.Count
                ? item.Value.Entry : item.Value.Entry with { Steps = item.Value.Steps }));
        entries = loaded.Count <= MaximumEntries ? loaded : Ordered(loaded).Take(MaximumEntries).ToDictionary(entry => entry.Id);
        indexedStamp = stamp;
        indexed = true;
        headerNeedsNewline = firstEnd < 0;
    }

    private static JsonDocument? ReadHeader(ReadOnlyMemory<byte> line, out bool current)
    {
        current = false;
        try
        {
            var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("notices", out var value) &&
                value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var version) && version > 0)
            {
                current = value.TryGetDecimal(out var exact) && exact == 1;
                return document;
            }
            document.Dispose();
        }
        catch (JsonException) { }
        return null;
    }

    private static void ReadRecord(ReadOnlyMemory<byte> line, Dictionary<Guid, (NoticeEntry Entry, List<NoticeStep> Steps)> found)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var record = document.RootElement;
            if (record.TryGetProperty("entry", out var item) && item.ValueKind != JsonValueKind.Null)
            {
                var entry = NoticeJson.Entry(item) with { RecordExtra = NoticeFields.Read(record, "entry") };
                found[entry.Id] = (entry, entry.Steps.ToList());
            }
            else if (record.TryGetProperty("id", out var id) && id.ValueKind != JsonValueKind.Null &&
                record.TryGetProperty("step", out var step) && step.ValueKind != JsonValueKind.Null &&
                found.TryGetValue(id.GetGuid(), out var existing))
            {
                existing.Steps.Add(NoticeJson.Step(step) with { RecordExtra = NoticeFields.Read(record, "id", "step") });
            }
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException)
        { }
    }

    private void Reset()
    {
        entries = [];
        limited = false;
        header = NoticeFields.Empty;
        indexedStamp = null;
        indexed = true;
        headerNeedsNewline = false;
        needsCompaction = false;
    }

    private void Append(Action<Stream> records)
    {
        if (path is null) return;
        if (needsCompaction) Replace(entries, limited);
        try
        {
            if (indexedStamp is null)
            {
                using var initial = new MemoryStream();
                NoticeJson.Header(initial, header, limited);
                records(initial);
                WriteReplacement(initial);
            }
            else
            {
                FileStream? opened = null;
                KitFiles.Retrying(() =>
                {
                    CheckFile(path);
                    opened = OpenPrivate(path, FileMode.Open, ReadShare);
                });
                using var file = opened!;
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file.SafeFileHandle, PrivateFile);
                var size = file.Length;
                file.Position = size - 1;
                var tailByte = file.ReadByte();
                try
                {
                    WriteCheckpoint?.Invoke(WritePhase.BeforeWrite);
                    // Invalidate an uncommitted record, even if its JSON is complete.
                    if (tailByte != '\n') file.Write(headerNeedsNewline ? "\n"u8 : "!\n"u8);
                    records(file);
                    WriteCheckpoint?.Invoke(WritePhase.AfterWrite);
                    file.Flush(flushToDisk: true);
                }
                catch
                {
                    try
                    {
                        file.SetLength(size);
                        file.Flush(flushToDisk: true);
                    }
                    catch (Exception error) when (KitFiles.IsFileError(error)) { }
                    throw;
                }
                WriteCheckpoint?.Invoke(WritePhase.AfterCommit);
            }
            indexedStamp = GetStamp(path);
            headerNeedsNewline = false;
        }
        catch
        {
            indexed = false;
            throw;
        }
    }

    private void Replace(Dictionary<Guid, NoticeEntry> updated, bool limited)
    {
        var kept = Ordered(updated).Take(MaximumEntries).ToDictionary(entry => entry.Id);
        var didLimit = limited || updated.Count > MaximumEntries;
        if (path is not null)
        {
            try
            {
                using var data = new MemoryStream();
                NoticeJson.Header(data, header, didLimit);
                foreach (var entry in kept.Values) NoticeJson.Entry(data, entry);
                WriteReplacement(data);
                indexedStamp = GetStamp(path);
            }
            catch
            {
                indexed = false;
                throw;
            }
        }
        entries = kept;
        this.limited = didLimit;
        headerNeedsNewline = false;
        needsCompaction = false;
    }

    private void WriteReplacement(MemoryStream data)
    {
        CheckFile(path!);
        WriteCheckpoint?.Invoke(WritePhase.BeforeWrite);
        var bytes = data.GetBuffer().AsSpan(0, (int)data.Length);
        if (OperatingSystem.IsWindows())
        {
            KitFiles.Write(path!, bytes);
        }
        else
        {
            // The new inode must be private from the moment it is created.
            var draft = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                using (var file = OpenPrivate(draft, FileMode.CreateNew, FileShare.None))
                {
                    file.Write(bytes);
                    WriteCheckpoint?.Invoke(WritePhase.AfterWrite);
                    file.Flush(flushToDisk: true);
                }
                CheckFile(path!);
                File.Move(draft, path!, overwrite: true);
            }
            catch
            {
                try { File.Delete(draft); }
                catch (Exception error) when (KitFiles.IsFileError(error)) { }
                throw;
            }
        }
        WriteCheckpoint?.Invoke(WritePhase.AfterCommit);
    }

    private void DeleteDrafts(Func<string, bool> shouldDelete)
    {
        var name = Path.GetFileName(path!);
        foreach (var draft in Directory.EnumerateFiles(Folder, "*.tmp"))
        {
            var file = Path.GetFileName(draft);
            if (file.Length == name.Length + 37 && file.StartsWith(name + ".", StringComparison.Ordinal) &&
                Guid.TryParseExact(file.AsSpan(name.Length + 1, 32), "N", out _) && shouldDelete(draft))
                File.Delete(draft);
        }
    }
}

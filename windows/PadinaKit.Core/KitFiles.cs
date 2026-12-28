using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace PadinaKit;

/// <summary>Files that other programs may have open for a moment: a virus scanner, a backup, the setup.</summary>
public static partial class KitFiles
{
    public static bool IsFileError(Exception e) =>
        e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException;

    /// <summary>Null when it is not there or cannot be read. It never keeps others from writing or replacing it.</summary>
    public static byte[]? ReadIfThere(string path)
    {
        try
        {
            byte[] read = [];
            Retrying(() =>
            {
                using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var data = new MemoryStream();
                file.CopyTo(data);
                read = data.ToArray();
            });
            return read;
        }
        catch (Exception e) when (IsFileError(e)) { return null; }
    }

    /// <summary>All or nothing: a reader sees the old file or the new one.</summary>
    public static void Write(string path, ReadOnlySpan<byte> data)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var draft = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var file = new FileStream(draft, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(data);
                file.Flush(flushToDisk: true);
            }
            Retrying(() => { if (!OperatingSystem.IsWindows() || !ReplaceOpen(draft, path)) File.Move(draft, path, overwrite: true); });
        }
        catch
        {
            try { File.Delete(draft); } catch (Exception e) when (IsFileError(e)) { }
            throw;
        }
    }

    /// <summary>Again until two seconds are over, while Windows says that somebody has the file open.</summary>
    internal static void Retrying(Action work)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            try { work(); return; }
            // access denied, sharing violation, lock violation
            catch (Exception e) when (OperatingSystem.IsWindows() && e is IOException or UnauthorizedAccessException &&
                (e.HResult & 0xffff) is 5 or 32 or 33 && clock.Elapsed < TimeSpan.FromSeconds(2))
            {
                Thread.Sleep(20);
            }
        }
    }

    // A rename with POSIX semantics works while others read the old file. The plain move fails about every second time then.
    private static bool ReplaceOpen(string from, string to)
    {
        const uint deleteAccess = 0x10000, shareAll = 7, openExisting = 3;
        const int renameInfoEx = 22, replaceIfExists = 1, posixSemantics = 2;
        using var file = CreateFile(from, deleteAccess, shareAll, 0, openExisting, 0, 0);
        if (file.IsInvalid) return false;
        // FILE_RENAME_INFO: flags, a folder handle (none), the name's length in bytes, the name.
        var name = Encoding.Unicode.GetBytes(to);
        var length = 2 * IntPtr.Size;
        var info = new byte[length + sizeof(int) + name.Length + sizeof(int)];
        BitConverter.TryWriteBytes(info, replaceIfExists | posixSemantics);
        BitConverter.TryWriteBytes(info.AsSpan(length), name.Length);
        name.CopyTo(info, length + sizeof(int));
        return SetFileInformationByHandle(file, renameInfoEx, info, (uint)info.Length);
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint creation, uint flags, nint template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetFileInformationByHandle(SafeFileHandle file, int kind, byte[] info, uint size);
}

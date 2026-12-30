using System.ComponentModel;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using PadinaDesign;

namespace PadinaKit;

/// <summary>
/// The windows of Windows for opening or saving a file and for picking a folder. Left alone, they start in the app's program folder
/// when it holds files of the wanted kind, and what is saved there is lost at the next update. Here they start in Documents, and
/// afterwards in the folder used last.
/// </summary>
public static class FileWindow
{
    private const string Last = "files.lastFolder";
    private static KitStore store = new(null);

    internal static string ProgramFolder { get; set; } = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
    internal static Action<Window?, string, string> Tell { get; set; } = PDWindow.Tell;

    /// <summary>Call it once when the app starts: <paramref name="kept"/> remembers the folder used last. It also takes the app's working
    /// folder out of the program folder, because every program the app opens gets it, for its own save windows too.</summary>
    public static void Start(KitStore kept)
    {
        store = kept;
        if (InProgramFolder(Environment.CurrentDirectory))
            Environment.CurrentDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    /// <summary>True when the user chose something. An <c>InitialDirectory</c> set by the app wins over the folder used last.</summary>
    /// <param name="saves">A picked folder is one the app will save files in, so it must not be the program folder. A
    /// <see cref="SaveFileDialog"/> never lets the user save there.</param>
    public static bool Show(CommonItemDialog dialog, Window? owner, bool saves = false)
    {
        if (!Usable(dialog.InitialDirectory)) dialog.InitialDirectory = Folder;
        if (dialog is SaveFileDialog file) file.FileOk += Check;
        if (dialog is OpenFolderDialog folder && saves) folder.FolderOk += Check;
        try
        {
            if ((owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) != true) return false;
        }
        finally
        {
            if (dialog is SaveFileDialog save) save.FileOk -= Check;
            if (dialog is OpenFolderDialog pick) pick.FolderOk -= Check;
        }
        // Of a picked folder the one around it: there the user sees it again.
        if (Path.GetDirectoryName(Chosen(dialog)) is { } used && !InProgramFolder(used)) store.Set(Last, used);
        return true;

        void Check(object? sender, CancelEventArgs e)
        {
            if (!InProgramFolder(Chosen(dialog))) return;
            e.Cancel = true;  // the window stays open
            Tell(owner, "Choose another folder", $"This is the program folder of {PDLook.AppName}. Every update replaces it, and files saved here are lost.");
        }
    }

    internal static string Folder => store.Text(Last) is { } last && Usable(last) ? last :
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    internal static bool InProgramFolder(string path)
    {
        var program = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ProgramFolder)) + Path.DirectorySeparatorChar;
        return (Path.GetFullPath(path) + Path.DirectorySeparatorChar).StartsWith(program, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Usable(string? folder) => Directory.Exists(folder) && !InProgramFolder(folder);

    private static string Chosen(CommonItemDialog dialog) => dialog is FileDialog file ? file.FileName : ((OpenFolderDialog)dialog).FolderName;
}

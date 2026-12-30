using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using Microsoft.Win32;

namespace PadinaKit.Tests;

/// <summary>Opens the real windows of Windows and presses their buttons: only so it shows in which folder they start.</summary>
public sealed class FileWindowTests : IDisposable
{
    private const int Ok = 1, Cancel = 2;
    private readonly string root = Directory.CreateTempSubdirectory("padina-files-").FullName;
    private readonly string workingFolder = Environment.CurrentDirectory;
    private readonly string programFolder = FileWindow.ProgramFolder;
    private readonly KitStore store = new(null);
    private readonly List<string> told = [];

    public FileWindowTests()
    {
        // As in an installed app that its shortcut started: files of the wanted kind lie in the working folder.
        FileWindow.ProgramFolder = Make("Harbor");
        File.WriteAllText(Path.Combine(FileWindow.ProgramFolder, "Harbor.deps.json"), "{}");
        Environment.CurrentDirectory = FileWindow.ProgramFolder;
        FileWindow.Tell = (_, title, _) => told.Add(title);
    }

    public void Dispose()
    {
        FileWindow.Start(new(null));
        (Environment.CurrentDirectory, FileWindow.ProgramFolder, FileWindow.Tell) = (workingFolder, programFolder, PadinaDesign.PDWindow.Tell);
        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void TheFirstTimeInDocumentsThenInTheFolderUsedLast() => Sta.Run(() =>
    {
        FileWindow.Start(store);
        Environment.CurrentDirectory = FileWindow.ProgramFolder;
        var save = Save("export.json");
        Assert.True(Press(save, Ok));
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "export.json"), save.FileName, ignoreCase: true);

        var used = Make("used");
        save = Save(Path.Combine(used, "export.json"));
        Assert.True(Press(save, Ok));
        save = Save("again.json");
        Assert.True(Press(save, Ok));
        Assert.Equal(Path.Combine(used, "again.json"), save.FileName, ignoreCase: true);

        Directory.Delete(used);
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), FileWindow.Folder);
        Assert.Empty(told);
    });

    [Fact]
    public void SavingInTheProgramFolderIsRefusedAndTheWindowStays() => Sta.Run(() =>
    {
        FileWindow.Start(store);
        var save = Save(Path.Combine(FileWindow.ProgramFolder, "export.json"));
        Assert.False(Press(save, Ok, Cancel));
        Assert.Equal(["Choose another folder"], told);
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), FileWindow.Folder);
    });

    [Fact]
    public void AFolderToSaveInCannotBeTheProgramFolder() => Sta.Run(() =>
    {
        FileWindow.Start(store);
        var inside = Directory.CreateDirectory(Path.Combine(FileWindow.ProgramFolder, "received")).FullName;
        // The first press can also only go into the folder that is typed there; the next one then takes it.
        Assert.False(Press(new OpenFolderDialog { FolderName = inside }, saves: true, Ok, Ok, Cancel));
        Assert.Equal("Choose another folder", told.Distinct().Single());
        Assert.True(Press(new OpenFolderDialog { FolderName = inside }, Ok, Ok));  // only to open: allowed, but not remembered
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), FileWindow.Folder);
    });

    [Fact]
    public void TheAppsOwnStartFolderWinsUnlessItIsTheProgramFolder() => Sta.Run(() =>
    {
        FileWindow.Start(store);
        var own = Make("own");
        var save = Save("export.json");
        save.InitialDirectory = own;
        Assert.True(Press(save, Ok));
        Assert.Equal(Path.Combine(own, "export.json"), save.FileName, ignoreCase: true);
        save = Save("export.json");
        save.InitialDirectory = FileWindow.ProgramFolder;
        Assert.True(Press(save, Ok));
        Assert.Equal(Path.Combine(own, "export.json"), save.FileName, ignoreCase: true);
        Assert.Empty(told);
    });

    [Fact]
    public void AtTheStartTheAppLeavesItsProgramFolder()
    {
        FileWindow.Start(store);
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.CurrentDirectory, ignoreCase: true);
        Environment.CurrentDirectory = root;
        FileWindow.Start(store);
        Assert.Equal(new DirectoryInfo(root).Name, new DirectoryInfo(Environment.CurrentDirectory).Name);
    }

    [Theory]
    [InlineData(@"C:\Apps\Harbor", true)]
    [InlineData(@"c:\apps\HARBOR\", true)]
    [InlineData(@"C:\Apps\Harbor\data\export.json", true)]
    [InlineData(@"C:\Apps\Harbor\..\Other", false)]
    [InlineData(@"C:\Apps\Harbor files", false)]
    [InlineData(@"C:\Apps", false)]
    public void TheProgramFolderIsKnownByItsWholeName(string path, bool inside)
    {
        FileWindow.ProgramFolder = @"C:\Apps\Harbor";
        Assert.Equal(inside, FileWindow.InProgramFolder(path));
    }

    private string Make(string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;

    private static SaveFileDialog Save(string name) => new() { FileName = name, Filter = "JSON (*.json)|*.json", DefaultExt = ".json" };

    private static bool Press(CommonItemDialog dialog, params int[] buttons) => Press(dialog, saves: false, buttons);

    /// <summary>Shows it and presses the buttons one after the other, each time the window is there and takes input.</summary>
    private static bool Press(CommonItemDialog dialog, bool saves, params int[] buttons)
    {
        var next = 0;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        timer.Tick += (_, _) =>
        {
            if (Opened() is var window && window == 0) return;
            _ = PostMessage(window, 0x111, next < buttons.Length ? buttons[next++] : Cancel, 0);
        };
        timer.Start();
        try { return FileWindow.Show(dialog, null, saves); }
        finally { timer.Stop(); }
    }

    private static nint Opened()
    {
        nint found = 0;
        EnumThreadWindows(GetCurrentThreadId(), (window, _) =>
        {
            var name = new StringBuilder(64);
            _ = GetClassName(window, name, name.Capacity);
            if (name.ToString() != "#32770" || !IsWindowVisible(window) || !IsWindowEnabled(window)) return true;
            found = window;
            return false;
        }, 0);
        return found;
    }

    private delegate bool Each(nint window, nint data);

    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool EnumThreadWindows(uint thread, Each each, nint data);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindowEnabled(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, StringBuilder name, int length);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool PostMessage(nint window, uint message, nint first, nint second);
}

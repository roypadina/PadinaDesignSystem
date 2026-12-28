using System.IO;
using Microsoft.Win32;

namespace PadinaKit.Tests;

public sealed class BaseTests
{
    [Fact]
    public async Task ASecondStartHandsItsWordsOver()
    {
        var name = "padina-kit-test-" + Guid.NewGuid().ToString("N");
        var heard = new TaskCompletionSource<string>();
        using var first = SingleInstance.Claim(name, "", heard.SetResult);
        Assert.NotNull(first);
        Assert.Null(SingleInstance.Claim(name, "--quit", _ => { }));
        Assert.Equal("--quit", await heard.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void AStartWhileTheFirstEndsTakesItsPlace()
    {
        var name = "padina-kit-test-" + Guid.NewGuid().ToString("N");
        var first = SingleInstance.Claim(name, "", _ => { })!;
        first.StopTaking();
        new Thread(() => { Thread.Sleep(500); first.Dispose(); }).Start();
        using var second = SingleInstance.Claim(name, "", _ => { });
        Assert.NotNull(second);
    }

    [Fact]
    public void SignInStartFollowsTheUsersChoiceInWindows()
    {
        const string place = @"Software\PadinaKitTests";
        using var root = Registry.CurrentUser.CreateSubKey($@"{place}\{Guid.NewGuid():N}");
        try
        {
            var start = new SignInStart("Sample", @"C:\Some Folder\Sample.exe", "--background", root);
            Assert.Equal(SignInState.Off, start.State);
            start.TurnOn();
            Assert.Equal(SignInState.On, start.State);
            using (var approved = root.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"))
                approved.SetValue("Sample", new byte[] { 3, 0, 0, 0 });
            Assert.Equal(SignInState.SwitchedOffInWindows, start.State);
            start.TurnOff();
            Assert.Equal(SignInState.Off, start.State);
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(place, throwOnMissingSubKey: false); }
    }

    [Fact]
    public void AFileOthersReadIsReplaced()
    {
        var path = Path.Combine(Path.GetTempPath(), $"padina-kit-{Guid.NewGuid():N}.json");
        KitFiles.Write(path, "old"u8);
        try
        {
            using var reader = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            KitFiles.Write(path, "new"u8);
            Assert.Equal("new"u8.ToArray(), KitFiles.ReadIfThere(path));
        }
        finally { File.Delete(path); }
    }
}

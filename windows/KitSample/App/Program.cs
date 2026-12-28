using System.IO;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows;
using PadinaDesign;
using PadinaKit;

namespace KitSample;

/// <summary>
/// KitSample.exe [--background | --quit | --cleanup] [--updated-from X | --update-failed X]. The last two come from the setup.
/// </summary>
internal static class Program
{
    private static readonly string Data = Environment.GetEnvironmentVariable("KITSAMPLE_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KitSample");

    private static readonly KitApp App = KitApp.From(Assembly.GetExecutingAssembly(), "Kit Sample", "kit-sample",
        "https://github.com/roypadina/PadinaDesignSystem", Data);

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--cleanup"))
        {
            new SignInStart("KitSample", Environment.ProcessPath!, "--background").TurnOff();
            return 0;
        }

        Application? app = null;
        using var only = SingleInstance.Claim("KitSample", args.Contains("--quit") ? "--quit" : "", text =>
        {
            if (text == "--quit") app?.Dispatcher.BeginInvoke(new Action(app.Shutdown));
        });
        if (only is null || args.Contains("--quit")) return 0;

        ReadSettings();
#if BROKEN
        return 3;
#else
        app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        PDLook.Start(app, App.Name, new PDAccent(0x2F66A8, 0xA3CBF5), null);
        using var tray = new PDTray(System.Drawing.SystemIcons.Application, () => { }, () => [new("Quit", app.Shutdown)]) { Tip = $"{App.Name} {App.Version}" };
        // For CI, which cannot look at a screen: who runs, and what the setup said.
        app.Startup += (_, _) => File.WriteAllText(Path.Combine(Data, "running.txt"), $"{App.Version} {Environment.ProcessId} {string.Join(' ', args)}".TrimEnd());
        app.Exit += (_, _) => only.StopTaking();
        return app.Run();
#endif
    }

    /// <summary>settings.json: written by the first version that runs, and marked by each later one.</summary>
    private static void ReadSettings()
    {
        var path = Path.Combine(Data, "settings.json");
        var settings = KitFiles.ReadIfThere(path) is { } saved ? JsonNode.Parse(saved)!.AsObject() : new JsonObject { ["words"] = "hello" };
        settings["lastVersion"] = App.Version;
        KitFiles.Write(path, System.Text.Encoding.UTF8.GetBytes(settings.ToJsonString()));
    }
}

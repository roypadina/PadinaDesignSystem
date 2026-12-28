using System.Collections;
using System.Diagnostics;

namespace PadinaKit;

internal static class UpdateSetup
{
    /// <summary>The setup writes this file beside itself when it has checked everything and only waits for the app to end.</summary>
    internal const string Ready = ".ready";

    private static readonly string[] InstallerEnvironment =
    [
        "SystemRoot", "SystemDrive", "windir", "TEMP", "TMP",
        "USERPROFILE", "HOMEDRIVE", "HOMEPATH", "USERNAME", "USERDOMAIN",
        "APPDATA", "LOCALAPPDATA", "ProgramData", "ALLUSERSPROFILE",
        "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432",
        "CommonProgramFiles", "CommonProgramFiles(x86)", "CommonProgramW6432",
        "PROCESSOR_ARCHITECTURE", "PROCESSOR_ARCHITEW6432", "OS", "COMPUTERNAME"
    ];

    internal static ProcessStartInfo Command(string setup, bool background) => Command(setup, background,
        Environment.GetEnvironmentVariables(EnvironmentVariableTarget.Machine),
        Environment.GetEnvironmentVariables(EnvironmentVariableTarget.User));

    internal static ProcessStartInfo Command(string setup, bool background, IDictionary machine, IDictionary user)
    {
        var workingFolder = Path.GetDirectoryName(setup)!;
        if (InsideProgram(workingFolder))
            workingFolder = OperatingSystem.IsWindows() ? Environment.SystemDirectory : Path.GetTempPath();
        if (InsideProgram(workingFolder)) throw new InvalidOperationException();

        var command = new ProcessStartInfo(setup)
        {
            WorkingDirectory = workingFolder,
            UseShellExecute = false,
            CreateNoWindow = background
        };
        command.ArgumentList.Add(background ? "/VERYSILENT" : "/SILENT");
        foreach (var argument in new[] { "/SUPPRESSMSGBOXES", "/NORESTART", "/UPDATE=1", $"/WAITPID={Environment.ProcessId}" })
            command.ArgumentList.Add(argument);
        if (background) command.ArgumentList.Add("/BACKGROUND=1");

        // The restarted app inherits this environment. Keep the configured programs on its PATH.
        var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var machinePath = CopyEnvironment(machine, environment);
        var userPath = CopyEnvironment(user, environment);
        var path = string.Join(';', new[] { machinePath, userPath }.Where(value => !string.IsNullOrEmpty(value)));
        if (path.Length > 0) environment["PATH"] = path;
        // These say who and where the user is. Windows sets them at sign-in: the machine's list has USERNAME=SYSTEM.
        foreach (var name in InstallerEnvironment)
            if (Environment.GetEnvironmentVariable(name) is { } value && !(name is "TEMP" or "TMP" && environment.ContainsKey(name)))
                environment[name] = value;

        command.Environment.Clear();
        foreach (var (name, value) in environment) command.Environment.Add(name, value);
        return command;
    }

    /// <summary>Null when it did not start, otherwise done when the setup has ended.</summary>
    internal static Task? Start(ProcessStartInfo command)
    {
        return Process.Start(command) is { } process ? Ended(process) : null;

        static async Task Ended(Process process)
        {
            using (process) await process.WaitForExitAsync();
        }
    }

    private static string? CopyEnvironment(IDictionary source, Dictionary<string, string> environment)
    {
        string? path = null;
        foreach (DictionaryEntry entry in source)
        {
            if (entry.Key is not string name || entry.Value is not string value) continue;
            if (name.Equals("PATH", StringComparison.OrdinalIgnoreCase)) path = value.Trim(';');
            else environment[name] = value;
        }
        return path;
    }

    private static bool InsideProgram(string path)
    {
        var relative = Path.GetRelativePath(AppContext.BaseDirectory, path);
        return relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            && !Path.IsPathRooted(relative);
    }
}

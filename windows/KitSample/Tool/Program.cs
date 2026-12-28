using System.Reflection;

// kitsample-tool stay <file>: writes its version into the file four times a second until <file>.stop is there.
var version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
if (args is not ["stay", var file])
{
    Console.WriteLine(version);
    return 0;
}
for (var beat = 0; !File.Exists(file + ".stop"); beat++)
{
    File.WriteAllText(file, $"{version} {Environment.ProcessId} {beat}");
    Thread.Sleep(250);
}
File.AppendAllText(file, " ended by itself");
return 0;

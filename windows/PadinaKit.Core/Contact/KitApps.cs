namespace PadinaKit;

/// <summary>The apps that the daily report may name as installed: the relay refuses a whole report with any other name.</summary>
public static class KitApps
{
    /// <summary>
    /// Slug, and its key under Installed apps: the <c>AppId</c> of the app's setup.iss and "_is1". Never change one: Windows and
    /// the setup know the installed app by it.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> UninstallKeys = new Dictionary<string, string>
    {
        ["agentsmonitor-windows"] = "{B6F76C95-BAD0-4B1A-A026-5111E9133CAB}_is1",
        ["agentssessionhopper-windows"] = "{17EA4840-D9B3-4DDF-AD30-1B63FB01EB84}_is1",
        ["pullping-windows"] = "{EFCE959C-45E0-4FB0-A706-D5D2F45E381F}_is1",
        ["agentsmessager-windows"] = "{B45B84EC-75DB-4E57-8330-C2AD7540847F}_is1",
        ["ntfybar-windows"] = "{30F07E26-988D-42D2-9E1F-D135E224BC57}_is1",
        ["maccyplus-windows"] = "{11223B4F-1C65-48B2-B149-7ED42B3D0C70}_is1",
        ["agentreminders-windows"] = "{EC37D3AC-336F-41FA-A53C-20398FD32232}_is1",
    };
}

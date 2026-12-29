# The same look for Windows apps

A WPF library (.NET 10, no packages) with the parts of this package for Windows: the same colours, cards, header, pills, sidebar and sheets, on Windows' own controls, Segoe UI Variable, Segoe Fluent Icons and Windows' title bar. [The guide](../docs/guide.md) applies here too: which part when, what the colours mean, how words read.

![Settings](pictures/settings-light.png)
![A panel](pictures/panel-dark.png)

## Start an app

1. Pin the library as source, at a commit:

   ```
   git submodule add https://github.com/roypadina/PadinaDesignSystem external/PadinaDesignSystem
   ```

2. The project: .NET 10 and WPF.

   ```xml
   <PropertyGroup>
     <OutputType>WinExe</OutputType>
     <TargetFramework>net10.0-windows</TargetFramework>
     <UseWPF>true</UseWPF>
     <EnableWindowsTargeting>true</EnableWindowsTargeting>  <!-- builds on a Mac too -->
     <ApplicationManifest>app.manifest</ApplicationManifest>
   </PropertyGroup>
   <ItemGroup>
     <ProjectReference Include="..\..\external\PadinaDesignSystem\windows\PadinaDesign\PadinaDesign.csproj" />
   </ItemGroup>
   ```

3. The manifest: copy [the gallery's](Gallery/app.manifest). `PerMonitorV2` in it keeps everything sharp when the user changes the scale or moves a window to another screen.

4. The program:

   ```csharp
   using static PadinaDesign.PD;

   var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
   PDLook.Start(app, "Harbor", new PDAccent(0x2F66A8, 0xA3CBF5), icon);   // once; follows light, dark and contrast themes from then on
   var tray = new PDTray(trayIcon, TogglePanel, () => [new("Settings…", OpenSettings), new("Quit", app.Shutdown)]);
   app.Run();

   void OpenSettings() => new PDWindow("Harbor Settings", new PDSettings([
       new("General", PDGlyph.Gear, () => new PDPane(new PDGroup("Startup", new PDToggle("Start with Windows", on, Save))))]), 860, 640).Bring();
   ```

5. Look up each part in **[PARTS.md](PARTS.md)**: what it is for, one short example, and what the example draws.

Parts are plain WPF elements made in code. Colours are resources (`PDColor`), so what an app draws itself follows light and dark too: `Text("Hi", PDFont.Body)`, `element.Color(Border.BackgroundProperty, PDColor.Soft)`.

Updates, a setup, a guide, reports: **[KIT.md](KIT.md)**, the other half that tray apps share.

## Good to know

- **Fill again, do not rebuild.** `PDRows`, `PDList`, `PDTable`, `PDSidebar` and `PDChips` have `Set(…)`: it keeps what is chosen, open and in view. Rows need a `Key` or an id. Keep functions like `Control` and `Sign` in a field, a new one makes the row again.
- **Setting a value from code is silent.** The callback runs only for what the user did.
- **The keys.** Call `rows.Focus()` when a panel opens. Escape goes to the content first, then closes the panel.
- **Notifications** take no focus, stand above an open `PDPanelWindow`, and wait while Windows holds notifications back. Change one in place with `popup.Update`, never by closing and showing it.
- **Words from outside** go through `Said`, or `Said: true` in a list: Hebrew and Arabic then stand right.
- **Places on the screen** come from `PDScreen.Room`, not from `SystemParameters.WorkArea`: that one keeps the scale the app started with.
- **A `PDWindow` is never larger than the free part of its screen,** also when you put a remembered place back before it shows. So everything in it must scroll or fit: `PDScreen.MadeUp` gives your tests a small screen, `PDScreen.Unreachable` says what is cut off there.
- **Words in another language:** parts that say something themselves take a `Words` record.
- **Pictures for tests and pages:** `PDPicture.Save` draws without a window, also over ssh and in CI. It cannot show focus, menus or growing windows: try those with `Gallery show`.

What differs from the Mac: 14 pt words and 32 pt controls as in Windows 11, the title bar and its buttons are Windows', the panel stands at the lower right over the tray, the page is a rounded sheet beside the sidebar.

## Change it

```
dotnet run --project windows/Gallery -- pictures            # draws every sample and runs the checks; builds on macOS and Linux too
dotnet run --project windows/Gallery -- show panel-rows     # one sample in a window, to try it (add dark, or tray)
dotnet run --project windows/Gallery -- parts windows       # writes PARTS.md and its pictures
```

A new or changed part needs an example in `Gallery/Examples.cs` (a check asks for it), a sample in `Gallery/Samples.cs`, and what a picture does not show a line in `Gallery/Checks.cs`. No app's names or words in here.

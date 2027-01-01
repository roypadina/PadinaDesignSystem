# What a Windows app needs besides its look

`PadinaKit` holds the parts that every tray app would otherwise build again: updates, setup, guide, reports and usage data. An app pins it with the look, as the same submodule. [KitSample](KitSample/App/Program.cs) uses every part in one small app: start by copying from it.

| Part | For | Start here |
|---|---|---|
| Base | Who the app is, a small store, one running copy, start at sign-in | `KitApp`, `KitStore`, `SingleInstance`, `SignInStart`, `FileWindow` |
| Updates | Daily check, a pop-up for a new version, all missed release notes and installation | `Updater`, `UpdateWindow`, `UpdateMenu`, `UpdateSettings` |
| Setup | Install, update with a way back, uninstall | [Setup/padina.iss](Setup/padina.iss) |
| History | The app’s notifications, each step and any actions still available | `NoticeHistory`, `NoticeFeed`, `NoticeHistoryPage`, `NoticeDaysSetting` |
| Guide | A tour, and What's New after an update | `Guide`, `GuideApp`, `GuidePage` |
| Contact | Bug reports without an account, contact cards, anonymous usage data with a switch | `ReportWindow`, `ContactCards`, `UsageData`, `UsageSettings` |

`PadinaKit.Core` has the rules and no windows. Its tests run on a Mac too.

## Build it in

```xml
<ItemGroup>
  <ProjectReference Include="..\..\external\PadinaDesignSystem\windows\PadinaKit\PadinaKit.csproj" />
</ItemGroup>
<Import Project="..\..\external\PadinaDesignSystem\windows\PadinaKit.targets" />
```

Three build properties, fixed in the program: no setting can point a released app somewhere else. Empty means that the part is off, which is right for a build from source.

| Property | Value |
|---|---|
| `KitUpdateFeed` | Address of `appcast.xml` |
| `KitUpdateKey` | The public Ed25519 key, base64 |
| `KitFeedbackEndpoint` | Address of the report and usage relay |

`ContactCards` and `ReportWindow` accept optional `supporterNote` text. The form shows it above the details checkbox for feature requests.

A report that is not sent ends with the app, unless the app calls `Report.KeepDraft()` at its start: then the text, the kind and the choice about the details are back after a quit, an update or a crash. They are in `report-draft.json` in the data folder until the report is sent or its text is cleared. Never list that file in `SettingsFiles`. An app that has its own place for drafts uses `Report.Draft` instead.

**Windows for opening and saving files:** call `FileWindow.Start(store)` once at the start, and `FileWindow.Show(dialog, owner)` in place of `dialog.ShowDialog(owner)`. They then start in Documents and afterwards in the folder used last, never in the app's program folder: the setup replaces that folder as a whole, and a file the user saved there is lost at the next update. Saving there is refused. For a picked folder the app will save files in, pass `saves: true`.

## Updates

The app says whether it can stop:

```csharp
var updater = new Updater(kit, store, UpdateWindow.Host(app,
    busyWith: () => upload.Running ? "a file is being sent" : cards?.Report.BusyWith,
    finishWork: stop => queue.SaveAsync(stop)));
var window = new UpdateWindow(updater);
_ = updater.ApplyOutcome(UpdateOutcome.From(args));   // before Start: a version that failed does not install itself again
updater.Start();
```

- `busyWith` runs often and must be quick. The user reads its words, so say what would be lost. `Report.BusyWith` is a report that the user is still writing. "Install Now" is still there, with a warning.
- `end` is the app's own Quit, when it does more than shut down.
- `finishWork` saves and lets go. The app goes on when the update then has to wait, and the updater may ask again.
- Updates has two choices: whether to check every day and whether a new version brings a pop-up right away, once a week or never. When automatic installation is on and no pop-up choice is saved, the pop-up defaults to Never. The offer stays in the tray menu and Settings.
- The pop-up stays until the user answers. What's New opens the update window, All Notes opens the changelog, and Later brings the pop-up back tomorrow or in a week. Remind Me Later in the update window also pauses installation until another check or an explicit install.
- Automatic installation is off until the user turns it on. It waits until the PC was unused for five minutes, and tries each version once. A version that waited longer than ten minutes is looked up again first: it can have been taken back. With daily checks off, a different version found then is offered in the tray menu and Settings for the user to install.
- The app ends only when the setup has checked everything and says that it is ready. If the setup cannot start, the app stays.
- The version must be plain numbers, `1.2.0`. The build stops at `1.2.0-beta`: such an app could never update again.

**What is refused:** a feed without a valid signature, a feed of another app (each item says `kit:app="<slug>"`), a setup outside `<repo>/releases/download/`, a setup whose signature or size is wrong, and a version that is not higher.

**No release yet, or the last one taken back:** the feed's address answers 404, and the app says that there is no published version right now. A release that lacks its feed is an error, "Could not check for updates".

**The feed** is a Sparkle appcast. Next to `appcast.xml` stands `appcast.xml.signature`, the base64 Ed25519 signature of the whole file:

```xml
<rss version="2.0" xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle" xmlns:kit="https://padina.dev/kit">
  <channel>
    <item kit:app="harbor">
      <description><![CDATA[The dock list keeps its place.]]></description>
      <kit:changelog>## [1.2.0] - 2027-01-06
- The dock list keeps its place.

## [1.1.0] - 2027-01-04
- See tide &amp; wind on the same page.</kit:changelog>
      <enclosure url="https://github.com/you/harbor/releases/download/v1.2.0/Harbor-Setup.exe"
                 length="71234567" sparkle:version="1.2.0" sparkle:edSignature="…" />
    </item>
  </channel>
</rss>
```

`kit:changelog` is optional. Put the newest whole version sections of CHANGELOG.md in it as escaped XML text, up to about 30 KB. The window shows the versions between the running one and the offer, newest first, from those sections. Older kits and feeds still use the description.

## History

`PadinaKit.History` is the file and model. A command-line tool can reference that project on its own. The HistoryKit README’s contract is shared with the Mac. The [shared test vectors](Tests/Core/History/vectors.json) give examples of the file format and wording. Use `notices.jsonl` in the app’s data folder.

```csharp
var history = new NoticeHistory(Path.Combine(kit.DataFolder, "notices.jsonl"));
var feed = new NoticeFeed(history);  // on the dispatcher
var updateHistory = NoticeUpdates.Record(history, updater);  // dispose at quit
var historyApp = new NoticeHistoryApp
{
    Live = entry => NoticeUpdates.Live(entry, updater),
    Words = NoticeUpdates.Words,
    Icon = NoticeUpdates.Icon
};
var page = new NoticeHistoryPage(feed, historyApp, () => historyDays);
var window = new NoticeHistoryWindow(page);
```

Show the page in a window you already have or offer the history window from the tray menu. Set `feed.OpenId` to show one entry. In a window that has a search field already, hand it to the page (`search`, `clearSearch`) and call `SearchChanged()`. An app with its own list can use `NoticeTimeline` in its cards. `history.Present` records a notification when it actually appears, and `history.Step` adds what happens to that same id. The history listens without deciding what the app does.

- Resolve buttons from the current object, using the entry’s refs. If the object has moved on, return no buttons and say why in `NoticeLive.Why`. Use the same actions as the original notification. Give each button and menu item a stable id and an opaque stamp for the exact action, such as a hash. At the click, the kit compares the id, title and stamp with the current answer. Open the relevant window for any action that needs the original warning or permission. A button or menu action must handle its own errors after an `await`.
- Keep only titles, places, known names, fixed codes and ids. Keep prompts, commands, paths, links, tokens, sign-in codes, raw errors and message text out. A user who opted into message text can have it after sign-in codes are covered. Keep history and its settings out of logs and usage data. Leave previews, tests, tips, feedback and the guide out of history.
- Use `NoticeDaysSetting(days, countOlder, apply)` for the age limit. Both callbacks get the same cutoff time and run off the dispatcher. Use it for both `history.Count(days, now)` and `history.Trim(days, now)`. In `apply`, trim first and then save the setting, returning a problem or null. Call `page.DaysChanged()` on the dispatcher after the saved number changes. Trim at app start and once a day.

## Guide

Pass the app's embedded CHANGELOG.md text as `GuideApp.Changelog`. When two or more releases have passed since the user last saw What's New, a scrollable summary comes first. It is followed by up to five pictures for releases in the summary, plus any new pictures whose versions are absent from the changelog. A release with no picture can be included in the next summary.

## Setup

An app has a short `.iss` file: a few `#define` lines and an `#include` of the template, see [KitSample/setup.iss](KitSample/setup.iss). `Setup/build-setup.ps1` fetches the pinned Inno Setup, checks its SHA-256 and builds.

The program goes into the folder `AppFolder`, the file is called `<SetupName>-Setup.exe`. Without the two lines, both are the `AppSlug`; without `SetupName` alone, it is the `AppFolder`. A folder may have a space, the file may not: GitHub changes it in the name of a download.

`AppIcon` is the app's `.ico` file, relative to your `.iss` file. Setup and uninstall show it, on the file, in the taskbar and inside the window, so it needs a picture of 256 pixels. Both follow Windows' light or dark mode.

While the files are being unpacked, for some seconds, the program is not there. If other programs start one of its files at any moment, put that file in a subfolder and name it with `#define FirstFolder "bin"`: it is installed before the rest.

- **Uninstalling asks whether to delete everything.** Yes removes `DataDir`. An app that keeps its logs somewhere else names that folder too: `#define LogDir "{localappdata}\MyApp"`. Both must belong to the app alone and stand directly under `{localappdata}` or `{userappdata}`: they go with all that is in them. A file that another program holds open goes at the next sign-in; installing the app again before that cancels it.
- Installs for this user only, under `%LOCALAPPDATA%\Programs`. No administrator rights.
- **It never ends a program.** It asks the app to quit and waits, up to ten minutes. Then it gives up and has changed nothing.
- **Open in another Windows session of the same user,** it stops at once and says so: `--quit` does not reach that copy.
- **It moves the old version aside** and puts the new one in its place. Programs that still run from the old files go on; one that is a single file needs the step below. What is left of them goes with the next update.
- **Run by hand over a program that is open,** it starts it again with `--updated-from X --background`, where X can be the same version, and watches it as in an update.
- **It survives a power cut.** Cut off half way, it runs again at the next sign-in, and any later setup repairs what is there.
- **It watches the new version start.** If that ends with an error within 30 seconds, the old program and the files in `SettingsFiles` come back. Never list a sign-in there: an old copy of one can log the user out.

**A command that is one file (`PublishSingleFile`) and keeps running during an update** must load all its parts when it starts. .NET reads each part from the file's own path when it is first needed, and after the update that path holds another file or none: "Could not load file or assembly". Call this first, it takes a few milliseconds. The app itself ends before the update and does not need it.

```csharp
static void LoadEverything()
{
    var seen = new HashSet<string>();
    var open = new Stack<Assembly>([Assembly.GetExecutingAssembly()]);
    while (open.TryPop(out var assembly))
        foreach (var name in assembly.GetReferencedAssemblies())
        {
            if (!seen.Add(name.FullName)) continue;
            try { open.Push(Assembly.Load(name)); }
            catch (Exception e) when (e is IOException or BadImageFormatException) { }  // trimmed away: not needed
        }
}
```

A start in the very moment of the change can still fail: the file is missing for about a second, and a one-file program that is just starting opens its file by its path once more and ends with "MVID mismatch". Whoever calls such a command should try again after a second. An app that replaces such a file itself should wait until no copy of it is younger than a quarter of a second.

The app answers these:

| Start with | Do |
|---|---|
| `--quit` | Ask the running copy to end, then end |
| `--cleanup` | Before uninstalling: undo what the app set up outside its folder, within a minute. End with 0. If it fails: end with an error and write why, in a few plain lines, into `uninstall-problem.txt` in `DataDir`. The user reads it |
| `--updated-from X`, `--update-failed X` | Give them to `UpdateOutcome.From`. If the app cannot start, end with an error and show no message: the setup takes a program that waits behind one for a program that runs |
| `--background` | Start without a window |
| `--install-update` | The running copy checks and installs now. The test of a real update uses it |

**Usage data in Welcome.** Every app's Welcome window shows `UsageSettings.WelcomeGroup(usage, "Settings › …")`. A new install sets `usage.AwaitingWelcome = true` before anything can send, and `false` when that window is closed: until then nothing leaves the PC.

The first start finds `setup.json` in the data folder with the user's choice about usage data. `UsageData` reads it. The setup asks only when the folder has neither `setup.json` nor `kit.json`: after an uninstall that kept the data, the choice from before stands. Such an uninstall still removes the folder `Updates`.

Settings files must stay readable for the version before: add fields, never give an old one a new meaning.

The `AppId` of the seven apps stands in `KitApps.UninstallKeys`: take it from there. Usage data finds the other apps by it.

## CI for an app

[windows-app.yml](../.github/workflows/windows-app.yml) does it: the app's tests, its setup as an artifact, and a real update from 1.0.0 to 1.0.1 with a throwaway key. First it offers a setup with one changed byte, which must never start. The top of the file has an example to copy. The app brings a `publish.ps1` like [the sample's](KitSample/publish.ps1).

**A release, before and after it is public:** [windows-release-test.yml](../.github/workflows/windows-release-test.yml) takes the setup of a release build with its signed feed and lets an installed app update to it. github.com leads to the test PC for that time. It also offers a changed feed, another key and a changed setup: all must be refused. Without a build it asks the real github.com, as a user does. `win-release` in finalize-app-release starts both.

## Test the kit

```
dotnet run --project windows/Tests/Core        # the rules, on any system
```

The windows, the setup and a real update from one version to the next run in [CI](../.github/workflows/windows-kit.yml). Set `KIT_PICTURES` to a folder and the window tests draw the notices, Settings, update window and guide into it, light and dark.

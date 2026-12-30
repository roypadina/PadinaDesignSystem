#Requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Out)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test-tools.ps1')
$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
$logs = Join-Path $Out 'logs'
[void][IO.Directory]::CreateDirectory($logs)
$sample = Join-Path $PSScriptRoot '..\KitSample'
$setupName = 'KitSample-Setup.exe'
$programs = [Environment]::GetFolderPath('Programs')
$install = Join-Path $env:LOCALAPPDATA 'Programs\kit-sample'
$exe = Join-Path $install 'KitSample.exe'
$tool = Join-Path $install 'kitsample-tool.exe'
$data = Join-Path $env:LOCALAPPDATA 'KitSample'
$logData = Join-Path $env:LOCALAPPDATA 'KitSample Logs'
$env:KITSAMPLE_HOME = $data
$running = Join-Path $data 'running.txt'
$settings = Join-Path $data 'settings.json'
$usage = Join-Path $data 'setup.json'
$kitFile = Join-Path $data 'kit.json'
$shortcut = Join-Path $programs 'Kit Sample.lnk'
$registry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{DA557D3B-5986-4270-97B6-0F03EDDB8156}_is1'
$runOnce = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\RunOnce'
$brokenBeat = Join-Path $data 'broken-beat.txt'
$beatFile = Join-Path $Out 'tool-beat.txt'
$script:toolProcess = $null
$script:failures = 0

function Read-Marker {
    if (Test-Path -LiteralPath $running) { [IO.File]::ReadAllText($running) }
    else { '' }
}

function Wait-App([string]$Version, [string]$Arguments = '') {
    $pattern = '^' + [regex]::Escape($Version) + ' (\d+)' + [regex]::Escape(" $Arguments".TrimEnd()) + '$'
    Wait-Until "Expected running.txt to say '$Version <pid> $Arguments', got '$(Read-Marker)'." {
        $marker = Read-Marker
        if ($marker -notmatch $pattern) { return $false }
        $process = Get-Process -Id ([int]$Matches[1]) -ErrorAction SilentlyContinue
        $process -and $process.Path -ieq $exe
    }
    Assert-That (-not (Test-Guarded ([int](Read-Marker).Split(' ')[1]))) 'The app inherited RedirectionGuard from the setup.'
}

function Build-Version([string]$Version, [switch]$Broken, [switch]$FromSource) {
    $publish = Join-Path $Out "publish $Version"
    & (Join-Path $sample 'publish.ps1') -Version $Version -Out $publish -Properties @(
        "-p:SampleBroken=$($Broken.IsPresent.ToString().ToLowerInvariant())"
        # Nobody listens there, and the first report is due after a day.
        if (-not $FromSource) { '-p:KitFeedbackEndpoint=http://127.0.0.1:9' })
    $markerDir = Join-Path $publish 'version files'
    [void][IO.Directory]::CreateDirectory($markerDir)
    [IO.File]::WriteAllText((Join-Path $markerDir "only $Version.txt"), $Version)
    & (Join-Path $PSScriptRoot 'build-setup.ps1') -Script (Join-Path $sample 'setup.iss') -Source $publish -Out (Join-Path $Out $Version)
}

function Build-Fixture([string]$Name, [string[]]$Defines) {
    $scriptPath = Join-Path $Out "$Name.iss"
    $sampleScript = (Resolve-Path -LiteralPath (Join-Path $sample 'setup.iss')).Path
    Set-Content -LiteralPath $scriptPath -Encoding utf8 -Value (@($Defines | ForEach-Object { "#define $_" }) + "#include `"$sampleScript`"")
    # The sample names its icon relative to the script that is compiled.
    [void][IO.Directory]::CreateDirectory((Join-Path $Out 'App'))
    Copy-Item -LiteralPath (Join-Path $sample 'App\AppIcon.ico') -Destination (Join-Path $Out 'App')
    & (Join-Path $PSScriptRoot 'build-setup.ps1') -Script $scriptPath -Source (Join-Path $Out 'publish 1.0.2') -Out (Join-Path $Out $Name)
}

function Invoke-Update([string]$Build, [string]$LogName, [string[]]$Extra = @()) {
    $marker = Read-Marker
    Assert-That ($marker -match '^\S+ (\d+)') "Cannot get running app PID from '$marker'."
    $update = Start-Setup $Build $LogName (@('/UPDATE=1', "/WAITPID=$($Matches[1])", '/WATCHSECONDS=12') + $Extra)
    Quit-App
    Wait-Setup $update
}

function Program-Hashes([string]$Folder) {
    $files = @(Get-ChildItem -LiteralPath $Folder -Recurse -Force -File | Sort-Object FullName)
    Assert-That ($files.Count -gt 0) "No program files in $Folder."
    ($files | ForEach-Object {
        "$([IO.Path]::GetRelativePath($Folder, $_.FullName)) $((Get-FileHash -LiteralPath $_.FullName).Hash)"
    }) -join "`n"
}

function File-Hash([string]$File) { (Get-FileHash -LiteralPath $File).Hash }

function Check-Registration([string]$Version) {
    $entry = Get-ItemProperty -LiteralPath $registry
    Assert-That ($entry.DisplayName -eq 'Kit Sample' -and $entry.DisplayVersion -eq $Version) "Installed apps entry does not say Kit Sample $Version."
    Assert-That ($entry.InstallLocation.TrimEnd('\') -ieq $install) "Unexpected InstallLocation: $($entry.InstallLocation)."
    Assert-That ($entry.UninstallString -ceq ('"' + (Join-Path $install 'unins000.exe') + '" /LOG')) "Unexpected uninstall command: $($entry.UninstallString)."
    Assert-That (Test-Path -LiteralPath $shortcut -PathType Leaf) 'Start menu shortcut is missing.'
    $shell = New-Object -ComObject WScript.Shell
    $link = $shell.CreateShortcut($shortcut)
    Assert-That ($link.TargetPath -ieq $exe) "Unexpected shortcut target: $($link.TargetPath)."
}

function Registration-Values {
    $key = Get-Item -LiteralPath $registry
    ($key.GetValueNames() | Sort-Object | ForEach-Object {
        "$_ $($key.GetValueKind($_)) $($key.GetValue($_) | ConvertTo-Json -Compress)"
    }) -join "`n"
}

function Check-PublishedFiles([string]$Version) {
    $published = Program-Hashes (Join-Path $Out "publish $Version")
    $actual = ((Program-Hashes $install) -split "`n" | Where-Object { $_ -notmatch '^unins000\.(dat|exe|msg) ' }) -join "`n"
    Assert-That ($actual -ceq $published) "Installed program files differ from the $Version publish folder."
}

function Check-Tool {
    Assert-That ($null -ne $script:toolProcess -and -not $script:toolProcess.HasExited) 'The original tool no longer runs.'
    $pidToCheck = $script:toolProcess.Id
    $pattern = "^1\.0\.0 $pidToCheck (\d+)$"
    $firstBeat = [ref](-1)
    Wait-Until "No heartbeat from original tool PID $pidToCheck." {
        if ((Test-Path -LiteralPath $beatFile) -and ([IO.File]::ReadAllText($beatFile) -match $pattern)) {
            $firstBeat.Value = [int]$Matches[1]
        }
        $firstBeat.Value -ge 0
    }
    Wait-Until "Heartbeat stopped for tool PID $pidToCheck at $($firstBeat.Value)." {
        ([IO.File]::ReadAllText($beatFile) -match $pattern) -and ([int]$Matches[1] -gt $firstBeat.Value)
    }
    Assert-That (-not $script:toolProcess.HasExited) "Tool PID $pidToCheck exited."
    Write-Host "Original tool PID $pidToCheck is still counting."
}

function Stop-Tool {
    if ($null -ne $script:toolProcess -and -not $script:toolProcess.HasExited) {
        [IO.File]::WriteAllText("$beatFile.stop", 'stop')
        Assert-That ($script:toolProcess.WaitForExit(10000)) 'The test tool did not stop after its stop file appeared.'
        Assert-That ($script:toolProcess.ExitCode -eq 0) 'The test tool did not exit cleanly.'
    }
}

function Check-Machine {
    $session = [Diagnostics.Process]::GetCurrentProcess().SessionId
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    Write-Host "Windows $([Environment]::OSVersion.Version), interactive=$([Environment]::UserInteractive), session=$session"
    Write-Host "User=$($identity.Name), LocalAppData=$env:LOCALAPPDATA, Start menu=$programs"
    Assert-That ($IsWindows -and [Environment]::Is64BitOperatingSystem) 'Windows x64 compatibility is required.'
    Assert-That ([Environment]::UserInteractive -and $session -gt 0) 'A user desktop session is required.'
    Assert-That ([Environment]::OSVersion.Version.Build -ge 22000) 'Windows 11 or later is required.'
    Assert-That ($programs -and [IO.Directory]::Exists($env:LOCALAPPDATA)) 'Per-user shell folders are unavailable.'
    Assert-That (-not (Test-Path -LiteralPath $install) -and -not (Test-Path -LiteralPath $data) -and -not (Test-Path -LiteralPath $logData) -and
        -not (Test-Path -LiteralPath $registry) -and -not (Test-Path -LiteralPath $shortcut)) 'The sample fixture already exists.'
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $install))
    $probe = Join-Path (Split-Path -Parent $install) "padina-check-$([Guid]::NewGuid().ToString('N'))"
    [IO.File]::WriteAllText($probe, 'per-user programs')
    [IO.File]::Delete($probe)
    $key = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey("Software\$(Split-Path -Leaf $probe)")
    $key.Dispose()
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKey("Software\$(Split-Path -Leaf $probe)")
}

# Folders of the user's own: one named like a backup, one a renamed copy of a backup, mark included.
$ownFolders = @("$install.old-1.0.0-202612280000000001", "$install.old-manual")

function New-OwnFolders {
    foreach ($folder in $ownFolders) {
        [void][IO.Directory]::CreateDirectory($folder)
        [IO.File]::WriteAllText((Join-Path $folder 'mine.txt'), 'mine')
    }
    [IO.File]::WriteAllText((Join-Path $ownFolders[1] 'padina-setup.backup'), '202612280000000001')
}

function Remove-OwnFolders {
    foreach ($folder in $ownFolders) {
        Assert-That (Test-Path -LiteralPath (Join-Path $folder 'mine.txt')) "Setup emptied a folder of the user's own: $folder"
        [IO.Directory]::Delete($folder, $true)
    }
}

function Test-FreshInstall {
    New-OwnFolders
    Assert-That ((Wait-Setup (Start-Setup '1.0.0' '01-fresh')) -eq 0) 'Fresh setup failed.'
    Check-PublishedFiles '1.0.0'
    Check-Registration '1.0.0'
    Assert-That ((Get-Content -LiteralPath $usage -Raw | ConvertFrom-Json).usageData -eq $true) 'The default usage choice was not handed to the app.'
    Wait-App '1.0.0'
}

function Test-WorkingUpdate {
    $script:toolProcess = Start-Program $tool @('stay', $beatFile)
    Check-Tool
    [IO.File]::WriteAllText($settings, '{"words":"kept through setup","lastVersion":"1.0.0"}')
    [IO.File]::WriteAllText($usage, '{"usageData":false}')
    $usageBefore = File-Hash $usage
    $usageTime = (Get-Item -LiteralPath $usage).LastWriteTimeUtc
    Assert-That ((Invoke-Update '1.0.1' '02-update' '/BACKGROUND=1') -eq 0) 'Update to 1.0.1 failed.'
    Wait-App '1.0.1' '--updated-from 1.0.0 --background'
    Check-Tool
    Assert-That ((& $tool) -eq '1.0.1') 'A new tool still has the old version.'
    Check-PublishedFiles '1.0.1'
    Check-Registration '1.0.1'
    Assert-That ((Get-Content -LiteralPath $settings -Raw | ConvertFrom-Json).words -eq 'kept through setup') 'Settings were lost on the successful update.'
    Assert-That ((File-Hash $usage) -eq $usageBefore -and (Get-Item -LiteralPath $usage).LastWriteTimeUtc -eq $usageTime) 'Update wrote setup.json.'
    $oldTools = @(Get-ChildItem -Path "$install.old-1.0.0-*\program\kitsample-tool.exe" -File)
    Assert-That ($oldTools.Count -eq 1) 'The running tool image was not left under the old program folder.'
}

function Test-Rollback([string]$Build, [string]$Name, [switch]$LateCopy) {
    $hashes = Program-Hashes $install
    $settingsBefore = File-Hash $settings
    $shortcutBefore = File-Hash $shortcut
    $registryBefore = Registration-Values
    $status = Invoke-Update $Build $Name
    if ($LateCopy) {
        Assert-That ($status -in 4, 5) "Expected an Inno copy failure, got $status."
        Assert-That ((Get-Content -LiteralPath (Join-Path $logs "$Name.log") -Raw).Contains('Test: blocked the last file copy.')) 'The late-copy fixture did not run.'
    } else {
        Assert-That ($status -eq 21) "Expected the startup failure exit code 21, got $status."
        Assert-That ((Get-Content -LiteralPath (Join-Path $logs "$Name.log") -Raw).Contains('Program ended with exit code 3.')) 'The broken version did not run and fail.'
        # The broken version left its tool open. Its file could not be deleted, only moved.
        Wait-Until 'The tool of the broken version does not run.' { [IO.File]::ReadAllText($brokenBeat) -match '^1\.0\.2 \d+ \d+$' }
        [IO.File]::WriteAllText("$brokenBeat.stop", 'stop')
    }
    Wait-App '1.0.1' '--update-failed 1.0.2'
    Assert-That ((Program-Hashes $install) -ceq $hashes) 'Rollback did not restore every program file.'
    Assert-That ((File-Hash $settings) -eq $settingsBefore) 'Rollback did not restore the settings bytes.'
    Assert-That ((File-Hash $shortcut) -eq $shortcutBefore) 'Rollback did not restore the shortcut bytes.'
    Assert-That ((Registration-Values) -ceq $registryBefore) 'Rollback did not restore the full Installed apps entry.'
    Check-Registration '1.0.1'
    Check-Tool
}

function Test-WaitTimeout {
    Check-Tool
    $hashes = Program-Hashes $install
    $settingsBefore = File-Hash $settings
    $marker = Read-Marker
    $oldFolders = @(Get-ChildItem -Path "$install.old-*" -Directory).Name -join ','
    $argsToWait = @('/UPDATE=1', "/WAITPID=$($script:toolProcess.Id)", '/WAITSECONDS=5')
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $timeoutSetup = Start-Setup '1.0.2' '05-wait-timeout' $argsToWait
    Wait-Until 'The timeout setup never entered its wait.' {
        $log = Join-Path $logs '05-wait-timeout.log'
        (Test-Path -LiteralPath $log) -and ((Get-Content -LiteralPath $log -Raw) -match 'Waiting up to 5 seconds')
    } 10
    $secondSetup = Start-Setup '1.0.2' '05-second-setup' $argsToWait
    Assert-That ((Wait-Setup $secondSetup) -eq 1) 'A concurrent setup was not refused.'
    Assert-That ((Wait-Setup $timeoutSetup) -eq 20 -and $clock.Elapsed.TotalSeconds -ge 5) 'The wait did not time out with exit code 20.'
    Assert-That ((Program-Hashes $install) -ceq $hashes -and (File-Hash $settings) -eq $settingsBefore -and
        (Read-Marker) -eq $marker -and (@(Get-ChildItem -Path "$install.old-*" -Directory).Name -join ',') -eq $oldFolders) 'The timed out setup changed the installation.'
    Check-Registration '1.0.1'
    Check-Tool
}

function Test-LockedFile {
    $path = Join-Path $install 'version files\only 1.0.1.txt'
    $hashes = Program-Hashes $install
    $settingsBefore = File-Hash $settings
    $lock = [IO.File]::Open($path, 'Open', 'Read', 'None')
    try {
        Assert-That ((Invoke-Update '1.0.2' '06-locked' '/BACKGROUND=1') -eq 7) 'The locked file did not stop setup during preparation.'
    } finally {
        $lock.Dispose()
    }
    Assert-That ((Get-Content -LiteralPath (Join-Path $logs '06-locked.log') -Raw) -match '(?m)Moved "') 'No file was moved before the locked file failed.'
    Wait-App '1.0.1' '--update-failed 1.0.2 --background'
    Assert-That ((Program-Hashes $install) -ceq $hashes) 'The file move failure did not restore the whole program.'
    Assert-That ((File-Hash $settings) -eq $settingsBefore) 'The file move failure changed settings.'
    Check-Registration '1.0.1'
    Check-Tool
}

function Test-Interrupted {
    $settingsBefore = File-Hash $settings
    Assert-That ((Invoke-Update 'late' '06-cut-off' '/CUTOFF=1') -eq 9) 'The setup was not cut off.'
    Assert-That (@(Get-ChildItem -Path "$install.old-*\restore.pending").Count -eq 1) 'The cut off setup left no marked backup.'
    $repeat = Get-ItemPropertyValue -LiteralPath $runOnce -Name '!kit-sample-setup'
    Assert-That ($repeat -ceq "`"$(Join-Path $Out "late\$setupName")`" /SILENT /SUPPRESSMSGBOXES /NORESTART") "Unexpected command for the next sign-in: $repeat"

    # As at the next sign-in, with a setup whose last file can be copied.
    Assert-That ((Wait-Setup (Start-Setup '1.0.1' '06-repair')) -eq 0) 'The setup did not repair what was cut off.'
    Wait-App '1.0.1'
    Check-PublishedFiles '1.0.1'
    Check-Registration '1.0.1'
    Assert-That ((File-Hash $settings) -eq $settingsBefore) 'The repair changed the settings.'
    Assert-That (@(Get-ChildItem -Path "$install.old-*\restore.pending").Count -eq 0) 'The repair left a marked backup.'
    Assert-That ($null -eq (Get-Item -LiteralPath $runOnce).GetValue('!kit-sample-setup')) 'The setup would run again at the next sign-in.'
    Check-Tool
}

function Test-RunningApp {
    $before = Read-Marker
    Assert-That ((Wait-Setup (Start-Setup '1.0.1' '06-running' '/WATCHSECONDS=5')) -eq 0) 'The setup over a running program failed.'
    Wait-App '1.0.1' '--updated-from 1.0.1 --background'
    Assert-That ((Read-Marker) -ne $before) 'The program was not started again.'
    Check-PublishedFiles '1.0.1'

    # A newer setup by hand. The user opens the program too early, and that copy ends with an error.
    $hashes = Program-Hashes $install
    $settingsBefore = File-Hash $settings
    Remove-Item -LiteralPath $running
    Assert-That ((Wait-Setup (Start-Setup 'opened' '06-opened')) -eq 21) 'The setup did not notice that the program had ended.'
    $log = Get-Content -LiteralPath (Join-Path $logs '06-opened.log') -Raw
    $published = @(Get-ChildItem -LiteralPath (Join-Path $Out 'publish 1.0.2') -Recurse -Force -File | ForEach-Object {
        [IO.Path]::GetRelativePath((Join-Path $Out 'publish 1.0.2'), $_.FullName) } | Sort-Object)
    $installed = @([regex]::Matches($log, '(?m)Dest filename: (?:\\\\\?\\)?(.+?)\r?$') | ForEach-Object {
        [IO.Path]::GetRelativePath($install, $_.Groups[1].Value) } | Where-Object { $_ -notlike 'unins000.*' })
    Assert-That ($installed[0] -ceq 'version files\only 1.0.2.txt') "The first folder was not installed first, but $($installed[0])."
    Assert-That ((($installed | Sort-Object) -join "`n") -ceq ($published -join "`n")) 'With a first folder, not every file was installed exactly once.'
    Assert-That ($log -match '(?s)exit code 0\..*Another copy took over.*exit code 3\.') 'The setup did not watch the copy that the user had opened.'
    Wait-App '1.0.1' '--background'
    Assert-That ((Program-Hashes $install) -ceq $hashes -and (File-Hash $settings) -eq $settingsBefore) 'The previous version did not come back whole.'
    Check-Registration '1.0.1'
    Check-Tool
}

function Test-MissingProgram {
    Quit-App
    Wait-Until 'The program did not end.' { -not (Get-Process -Name 'KitSample' -ErrorAction SilentlyContinue) }
    Remove-Item -LiteralPath $exe
    Assert-That ((Wait-Setup (Start-Setup '1.0.1' '06-missing')) -eq 0) 'The setup did not repair an installation without its program.'
    Wait-App '1.0.1'
    Check-PublishedFiles '1.0.1'
    Check-Registration '1.0.1'
    Check-Tool
}

function Test-Downgrade {
    $hashes = Program-Hashes $install
    $marker = Read-Marker
    Assert-That ((Wait-Setup (Start-Setup '1.0.0' '07-older')) -eq 7) 'The older setup was not refused.'
    Assert-That ((Read-Marker) -eq $marker -and (Program-Hashes $install) -ceq $hashes) 'The older setup changed the installation.'
}

function Test-ForeignFolder {
    $folder = "$install-foreign"
    [void][IO.Directory]::CreateDirectory($folder)
    $foreign = Join-Path $folder 'foreign.txt'
    try {
        [IO.File]::WriteAllText($foreign, 'belongs to another program')
        Assert-That ((Wait-Setup (Start-Setup '1.0.2' '07-foreign' "/DIR=$folder")) -eq 7) 'The foreign folder was not refused.'
        Assert-That ([IO.File]::ReadAllText($foreign) -ceq 'belongs to another program') 'Setup changed a foreign file.'
        Assert-That ((Get-Content -LiteralPath (Join-Path $logs '07-foreign.log') -Raw).Contains('files from another installation')) 'The foreign-folder guard was not reached.'
    } finally {
        [IO.File]::Delete($foreign)
        [IO.Directory]::Delete($folder)
    }
}

function Start-FailingUninstall([string]$Name, [string]$Kind, [string]$Expected) {
    [IO.File]::WriteAllText((Join-Path $data 'test-cleanup.txt'), $Kind)
    $log = Join-Path $logs "$Name.log"
    $uninstall = Start-Program (Join-Path $install 'unins000.exe') @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=$log", '/CLEANUPSECONDS=3')
    Assert-That ($uninstall.WaitForExit(60000)) 'The uninstaller did not end.'
    Wait-Until "The uninstall log does not say '$Expected'." {
        (Test-Path -LiteralPath $log) -and (Get-Content -LiteralPath $log -Raw).Contains($Expected)
    }
}

function Test-CleanupFails {
    $hashes = Program-Hashes $install
    Remove-Item -LiteralPath $running
    Start-FailingUninstall '08-cleanup-fails' 'fail' 'The sample refuses: שלום.'
    Wait-App '1.0.1'
    Assert-That ((Program-Hashes $install) -ceq $hashes) 'A failed clean-up changed the program.'
    Check-Registration '1.0.1'

    Remove-Item -LiteralPath $running
    Start-FailingUninstall '08-cleanup-slow' 'slow' 'is still cleaning up'
    Wait-Until 'The clean-up did not end.' { -not (Get-Process -Name 'KitSample' -ErrorAction SilentlyContinue) }
    Assert-That (-not (Test-Path -LiteralPath $running)) 'The program was started beside its own clean-up.'
    Assert-That ((Program-Hashes $install) -ceq $hashes) 'A slow clean-up changed the program.'
    Check-Registration '1.0.1'
    Remove-Item -LiteralPath (Join-Path $data 'test-cleanup.txt')
}

# Does what Windows does at the next sign-in with a removal that the uninstall queued.
function Invoke-QueuedRemoval([string]$Name, [string]$Folder, [string]$Condition = '') {
    $command = Get-ItemPropertyValue -LiteralPath $runOnce -Name $Name
    $expectedArgs = "/d /v:off /c ${Condition}rd /s /q `"$Folder`""
    Assert-That ($command -match '^"([^"]+)" (.*)$') "Malformed RunOnce command: $command"
    $cmd = $Matches[1]
    Assert-That ([IO.Path]::GetFileName($cmd) -ieq 'cmd.exe' -and $Matches[2] -ceq $expectedArgs) "Unexpected RunOnce command: $command"
    $cleanup = [Diagnostics.Process]::Start([Diagnostics.ProcessStartInfo]::new($cmd, $expectedArgs))
    Assert-That ($cleanup.WaitForExit(10000) -and $cleanup.ExitCode -eq 0) 'The RunOnce command failed.'
    Assert-That (-not (Test-Path -LiteralPath $Folder)) "RunOnce left $Folder."
}

function Test-QueuedData {
    $key = Get-Item -LiteralPath $runOnce -ErrorAction SilentlyContinue
    @(if ($key) { $key.GetValueNames() | Where-Object { $_ -in '!kit-sample-data', '!kit-sample-logs' } })
}

function Test-UninstallKeepsData {
    $settingsBefore = File-Hash $settings
    [void][IO.Directory]::CreateDirectory($logData)
    [IO.File]::WriteAllText((Join-Path $logData 'sample.log'), 'a line')
    $updates = Join-Path $data 'Updates'
    [void][IO.Directory]::CreateDirectory($updates)
    # Not named like a download: the sample itself would clear that when it starts for its clean-up.
    [IO.File]::WriteAllText((Join-Path $updates 'left.bin'), 'a downloaded setup')
    Invoke-Uninstall '08-uninstall-keep'
    Assert-That (-not (Test-Path -LiteralPath $updates)) 'Uninstall left downloaded setups behind.'
    Check-Tool
    Assert-That ((File-Hash $settings) -eq $settingsBefore) 'Silent uninstall did not preserve settings.'
    Assert-That (Test-Path -LiteralPath (Join-Path $logData 'sample.log')) 'Silent uninstall did not preserve the logs.'
    Assert-That (@(Test-QueuedData).Count -eq 0) 'Silent uninstall queued the kept data for removal.'
    $old = @(Get-ChildItem -Path "$install.old-*" -Directory | Where-Object { $_.FullName -notin $ownFolders })
    $runningBackup = @($old | Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'program\kitsample-tool.exe') })
    Assert-That ($runningBackup.Count -eq 1) 'The old folder holding the live tool was not found.'
    $outside = Join-Path $Out 'outside the cleanup folder'
    [void][IO.Directory]::CreateDirectory($outside)
    $sentinel = Join-Path $outside 'keep.txt'
    [IO.File]::WriteAllText($sentinel, 'outside the cleanup folder')
    New-Item -ItemType Junction -Path (Join-Path $runningBackup[0].FullName 'link') -Target $outside | Out-Null
    Stop-Tool
    foreach ($folder in $old) {
        $name = '!kit-sample-' + $folder.Name
        Invoke-QueuedRemoval $name $folder.FullName
        Remove-ItemProperty -LiteralPath $runOnce -Name $name
    }
    Assert-That ([IO.File]::ReadAllText($sentinel) -ceq 'outside the cleanup folder') 'RunOnce followed a junction.'
}

# The app keeps to the choice in kit.json, so the setup must not ask for one that nobody reads.
function Test-ReinstallKeepsChoice {
    [IO.File]::Delete($usage)
    Assert-That (Test-Path -LiteralPath $kitFile) 'Uninstall did not keep kit.json.'
    Assert-That ((Wait-Setup (Start-Setup '1.0.1' '08-reinstall-keep')) -eq 0) 'Reinstall over kept data failed.'
    Wait-App '1.0.1'
    Assert-That (-not (Test-Path -LiteralPath $usage)) 'Setup recorded a second choice about usage data, which the app ignores.'
    Invoke-Uninstall '08-uninstall-keep-again'
}

function Test-UninstallDeletesData {
    [IO.File]::Delete($usage)
    [IO.File]::Delete($kitFile)
    Assert-That ((Wait-Setup (Start-Setup '1.0.3' '08-reinstall')) -eq 0) 'Reinstall failed.'
    Wait-App '1.0.3'
    Assert-That (-not (Test-Path -LiteralPath $usage)) 'A setup whose program sends nothing recorded a choice about usage data.'
    Invoke-Uninstall '08-uninstall-delete' '/DELETEDATA=1'
    Assert-That (-not (Test-Path -LiteralPath $data)) 'Uninstall with /DELETEDATA=1 left data behind.'
    Assert-That (-not (Test-Path -LiteralPath $logData)) 'Uninstall with /DELETEDATA=1 left the logs behind.'
    Assert-That (@(Test-QueuedData).Count -eq 0) 'Uninstall queued a removal although nothing was left.'
    Assert-That (@(Get-ChildItem -Path "$install.old-*" -Directory | Where-Object { $_.FullName -notin $ownFolders }).Count -eq 0) 'The last uninstall left a backup.'
    Remove-OwnFolders
}

# A file that another program holds open cannot go now. It goes at the next sign-in, unless the app is back by then.
function Test-UninstallWithOpenFiles {
    Assert-That ((Wait-Setup (Start-Setup '1.0.1' '08-install-open')) -eq 0) 'Install before the open-file test failed.'
    Wait-App '1.0.1'
    [void][IO.Directory]::CreateDirectory($logData)
    [IO.File]::WriteAllText((Join-Path $logData 'closed.log'), 'a line')
    $openFiles = @((Join-Path $data 'open.log'), (Join-Path $logData 'open.log'))
    $held = @($openFiles | ForEach-Object { [IO.File]::Open($_, 'Create', 'ReadWrite', 'Read') })
    try {
        Invoke-Uninstall '08-uninstall-open' '/DELETEDATA=1'
        $left = @(Get-ChildItem -LiteralPath $data, $logData -Recurse -Force -File | ForEach-Object FullName)
        Assert-That (($left -join '|') -ieq ($openFiles -join '|')) "Expected only the open files to be left, got: $($left -join ', ')."
        Assert-That (@(Test-QueuedData).Count -eq 2) 'The open files were not queued for the next sign-in.'
    } finally {
        $held | ForEach-Object { $_.Dispose() }
    }
    Invoke-QueuedRemoval '!kit-sample-data' $data "if not exist `"$exe`" "
    $command = Get-ItemPropertyValue -LiteralPath $runOnce -Name '!kit-sample-logs'

    # Both are still in the registry, as if the user had not signed in again. The logs are still there too.
    Assert-That ((Wait-Setup (Start-Setup '1.0.1' '08-install-again')) -eq 0) 'Install over a queued removal failed.'
    Wait-App '1.0.1'
    Assert-That (@(Test-QueuedData).Count -eq 0) 'The next sign-in would delete the data of the app that is installed again.'
    # What a setup from before this protection would have left in the registry.
    Assert-That ($command -match '^"([^"]+)" (.*)$') "Malformed RunOnce command: $command"
    Assert-That ([Diagnostics.Process]::Start([Diagnostics.ProcessStartInfo]::new($Matches[1], $Matches[2])).WaitForExit(10000)) 'The RunOnce command did not end.'
    Assert-That (Test-Path -LiteralPath $openFiles[1]) 'A queued removal deleted data although the app is installed.'
    Invoke-Uninstall '08-uninstall-last' '/DELETEDATA=1'
    Assert-That (-not (Test-Path -LiteralPath $data) -and -not (Test-Path -LiteralPath $logData)) 'The last uninstall left data behind.'
}

try {
    Check-Machine
} catch {
    Write-Host "FAIL machine prerequisites — $_"
    exit 1
}

try {
    Invoke-Step 'Build 1.0.0' { Build-Version '1.0.0' }
    Invoke-Step 'Build 1.0.1' { Build-Version '1.0.1' }
    Invoke-Step 'Build broken 1.0.2' { Build-Version '1.0.2' -Broken }
    Invoke-Step 'Build 1.0.3 as from source, without a relay' { Build-Version '1.0.3' -FromSource }
    Invoke-Step 'Build with a copy failure at the last file' { Build-Fixture 'late' 'PadinaTestLateCopy' }
    Invoke-Step 'Build where the user opens the program too early' { Build-Fixture 'opened' 'PadinaTestOpened', 'FirstFolder "version files"' }
    if ($script:failures -gt 0) { throw 'No setup to test.' }
    Invoke-Step '1. Fresh per-user install and first start' { Test-FreshInstall }
    Invoke-Step '2. Running tool survives a successful update' { Test-WorkingUpdate }
    Invoke-Step '3. Failed startup restores the previous install' { Test-Rollback '1.0.2' '03-broken' }
    Invoke-Step '4. Late copy error restores the previous install' { Test-Rollback 'late' '04-late-copy' -LateCopy }
    Invoke-Step '5. Wait timeout changes nothing and a concurrent setup is refused' { Test-WaitTimeout }
    Invoke-Step '6. Locked file causes the moves to roll back' { Test-LockedFile }
    Invoke-Step '6b. A setup that was cut off is repaired by the next one' { Test-Interrupted }
    Invoke-Step '6c. A program that ran runs again, or the old one comes back' { Test-RunningApp }
    Invoke-Step '6d. An installation without its program is repaired' { Test-MissingProgram }
    Invoke-Step '7a. Downgrade is refused' { Test-Downgrade }
    Invoke-Step '7b. Foreign folder is refused' { Test-ForeignFolder }
    Invoke-Step '7c. A clean-up that fails or takes too long keeps the program' { Test-CleanupFails }
    Invoke-Step '8a and 9. The tool survives uninstall, RunOnce cleans up, and settings stay' { Test-UninstallKeepsData }
    Invoke-Step '8b. Installing again over kept data keeps the choice about usage data' { Test-ReinstallKeepsChoice }
    Invoke-Step '8c. Explicit data deletion' { Test-UninstallDeletesData }
    Invoke-Step '8d. An open file goes at the next sign-in, not when the app is back' { Test-UninstallWithOpenFiles }
} finally {
    Invoke-Step 'Stop the test tool cleanly' { Stop-Tool }
    if (Test-Path -LiteralPath $exe) { Invoke-Step 'Ask the remaining sample app to quit' { Quit-App } }
}

Write-Host "$script:failures setup checks failed. Logs: $logs"
if ($script:failures -gt 0) { exit 1 }
exit 0

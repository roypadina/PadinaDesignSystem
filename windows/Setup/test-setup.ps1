#Requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Out)

$ErrorActionPreference = 'Stop'
$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
$logs = Join-Path $Out 'logs'
[void][IO.Directory]::CreateDirectory($logs)
$sample = Join-Path $PSScriptRoot '..\KitSample'
$programs = [Environment]::GetFolderPath('Programs')
$install = Join-Path $env:LOCALAPPDATA 'Programs\kit-sample'
$exe = Join-Path $install 'KitSample.exe'
$tool = Join-Path $install 'kitsample-tool.exe'
$data = Join-Path $env:LOCALAPPDATA 'KitSample'
$env:KITSAMPLE_HOME = $data
$running = Join-Path $data 'running.txt'
$settings = Join-Path $data 'settings.json'
$usage = Join-Path $data 'setup.json'
$shortcut = Join-Path $programs 'Kit Sample.lnk'
$registry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{DA557D3B-5986-4270-97B6-0F03EDDB8156}_is1'
$runOnce = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\RunOnce'
$beatFile = Join-Path $Out 'tool-beat.txt'
$script:toolProcess = $null
$script:failures = 0

function Assert-That([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

function Invoke-Step([string]$Name, [scriptblock]$Body) {
    Write-Host "::group::$Name"
    try {
        & $Body
        Write-Host "PASS $Name"
    } catch {
        $script:failures++
        Write-Host "FAIL $Name — $_"
        Write-Host $_.ScriptStackTrace
    } finally {
        Write-Host '::endgroup::'
    }
}

function Start-Program([string]$File, [string[]]$Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new($File)
    $start.WorkingDirectory = $Out
    foreach ($arg in $Arguments) { $start.ArgumentList.Add($arg) }
    [Diagnostics.Process]::Start($start)
}

function Wait-Until([string]$Message, [scriptblock]$Condition, [int]$Seconds = 30) {
    $deadline = [DateTime]::UtcNow.AddSeconds($Seconds)
    do {
        try {
            if (& $Condition) { return }
        } catch [IO.IOException] {}
        Start-Sleep -Milliseconds 100
    } while ([DateTime]::UtcNow -lt $deadline)
    throw $Message
}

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
}

function Quit-App {
    $process = Start-Program $exe '--quit'
    Assert-That ($process.WaitForExit(15000)) '--quit did not return.'
    Assert-That ($process.ExitCode -eq 0) "--quit returned $($process.ExitCode)."
}

function Build-Version([string]$Version, [switch]$Broken) {
    $publish = Join-Path $Out "publish $Version"
    $tools = Join-Path $Out "tool $Version"
    $versionArgs = @("-p:Version=$Version", '-p:DebugType=None', '-p:DebugSymbols=false')
    dotnet publish (Join-Path $sample 'App') -c Release -r win-x64 --self-contained -p:PublishSingleFile=false `
        "-p:SampleBroken=$($Broken.IsPresent.ToString().ToLowerInvariant())" @versionArgs -o $publish
    if ($LASTEXITCODE -ne 0) { throw "App publish failed for $Version." }
    dotnet publish (Join-Path $sample 'Tool') -c Release -r win-x64 --self-contained -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true @versionArgs -o $tools
    if ($LASTEXITCODE -ne 0) { throw "Tool publish failed for $Version." }
    Copy-Item -LiteralPath (Join-Path $tools 'kitsample-tool.exe') -Destination $publish
    $markerDir = Join-Path $publish 'version files'
    [void][IO.Directory]::CreateDirectory($markerDir)
    [IO.File]::WriteAllText((Join-Path $markerDir "only $Version.txt"), $Version)
    & (Join-Path $PSScriptRoot 'build-setup.ps1') -Script (Join-Path $sample 'setup.iss') -Source $publish -Out (Join-Path $Out $Version)
}

function Build-LateCopy {
    $scriptPath = Join-Path $Out 'late-copy.iss'
    $sampleScript = (Resolve-Path -LiteralPath (Join-Path $sample 'setup.iss')).Path
    Set-Content -LiteralPath $scriptPath -Encoding utf8 -Value @('#define PadinaTestLateCopy', "#include `"$sampleScript`"")
    & (Join-Path $PSScriptRoot 'build-setup.ps1') -Script $scriptPath -Source (Join-Path $Out 'publish 1.0.2') -Out (Join-Path $Out 'late')
}

function Start-Setup([string]$Build, [string]$LogName, [string[]]$Options = @()) {
    $setup = Join-Path $Out "$Build\kit-sample-Setup.exe"
    $log = Join-Path $logs "$LogName.log"
    Write-Host "$Build setup, log $log"
    Start-Program $setup (@('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=$log") + $Options)
}

function Wait-Setup($Process) {
    Assert-That ($Process.WaitForExit(90000)) "Setup PID $($Process.Id) timed out."
    Write-Host "Setup PID $($Process.Id) exited with $($Process.ExitCode)."
    $Process.ExitCode
}

function Invoke-Update([string]$Build, [string]$LogName, [string[]]$Extra = @()) {
    $marker = Read-Marker
    Assert-That ($marker -match '^\S+ (\d+)') "Cannot get running app PID from '$marker'."
    $update = Start-Setup $Build $LogName (@('/UPDATE=1', "/WAITPID=$($Matches[1])", '/WATCHSECONDS=3') + $Extra)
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
    Assert-That (-not (Test-Path -LiteralPath $install) -and -not (Test-Path -LiteralPath $data) -and
        -not (Test-Path -LiteralPath $registry) -and -not (Test-Path -LiteralPath $shortcut)) 'The sample fixture already exists.'
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $install))
    $probe = Join-Path (Split-Path -Parent $install) "padina-check-$([Guid]::NewGuid().ToString('N'))"
    [IO.File]::WriteAllText($probe, 'per-user programs')
    [IO.File]::Delete($probe)
    $key = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey("Software\$(Split-Path -Leaf $probe)")
    $key.Dispose()
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKey("Software\$(Split-Path -Leaf $probe)")
}

function Test-FreshInstall {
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
        Assert-That ((Invoke-Update '1.0.2' '06-locked') -eq 7) 'The locked file did not stop setup during preparation.'
    } finally {
        $lock.Dispose()
    }
    Assert-That ((Get-Content -LiteralPath (Join-Path $logs '06-locked.log') -Raw) -match '(?m)Moved "') 'No file was moved before the locked file failed.'
    Wait-App '1.0.1' '--update-failed 1.0.2'
    Assert-That ((Program-Hashes $install) -ceq $hashes) 'The file move failure did not restore the whole program.'
    Assert-That ((File-Hash $settings) -eq $settingsBefore) 'The file move failure changed settings.'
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

function Invoke-Uninstall([string]$Name, [string[]]$Extra = @()) {
    $log = Join-Path $logs "$Name.log"
    $uninstall = Start-Program (Join-Path $install 'unins000.exe') (@('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=$log") + $Extra)
    Assert-That ($uninstall.WaitForExit(90000)) "Uninstaller PID $($uninstall.Id) timed out."
    Assert-That ($uninstall.ExitCode -eq 0) "Uninstaller returned $($uninstall.ExitCode)."
    # The launched EXE exits before its temporary copy finishes filesystem cleanup.
    Wait-Until 'The uninstall log never recorded completion.' {
        (Test-Path -LiteralPath $log) -and ((Get-Content -LiteralPath $log -Raw) -match 'Padina uninstall finished')
    }
    Assert-That (-not (Test-Path -LiteralPath $registry)) 'The Installed apps entry was left behind.'
    Assert-That (-not (Test-Path -LiteralPath $shortcut)) 'The Start menu shortcut was left behind.'
    Assert-That (-not (Test-Path -LiteralPath $install)) 'The program folder was left behind.'
}

function Test-UninstallKeepsData {
    $settingsBefore = File-Hash $settings
    Invoke-Uninstall '08-uninstall-keep'
    Check-Tool
    Assert-That ((File-Hash $settings) -eq $settingsBefore) 'Silent uninstall did not preserve settings.'
    $old = @(Get-ChildItem -Path "$install.old-*" -Directory)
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
        $command = Get-ItemPropertyValue -LiteralPath $runOnce -Name $name
        $expectedArgs = '/d /v:off /c rd /s /q "' + $folder.FullName + '"'
        Assert-That ($command -match '^"([^"]+)" (.*)$') "Malformed RunOnce command: $command"
        $cmd = $Matches[1]
        Assert-That ([IO.Path]::GetFileName($cmd) -ieq 'cmd.exe' -and $Matches[2] -ceq $expectedArgs) "Unexpected RunOnce command: $command"
        $start = [Diagnostics.ProcessStartInfo]::new($cmd, $expectedArgs)
        $cleanup = [Diagnostics.Process]::Start($start)
        Assert-That ($cleanup.WaitForExit(10000) -and $cleanup.ExitCode -eq 0) 'The RunOnce command failed.'
        Remove-ItemProperty -LiteralPath $runOnce -Name $name
        Assert-That (-not (Test-Path -LiteralPath $folder.FullName)) 'RunOnce left an old folder.'
    }
    Assert-That ([IO.File]::ReadAllText($sentinel) -ceq 'outside the cleanup folder') 'RunOnce followed a junction.'
}

function Test-UninstallDeletesData {
    Assert-That ((Wait-Setup (Start-Setup '1.0.0' '08-reinstall')) -eq 0) 'Reinstall failed.'
    Wait-App '1.0.0'
    Invoke-Uninstall '08-uninstall-delete' '/DELETEDATA=1'
    Assert-That (-not (Test-Path -LiteralPath $data)) 'Uninstall with /DELETEDATA=1 left data behind.'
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
    Invoke-Step 'Build with a copy failure at the last file' { Build-LateCopy }
    if ($script:failures -gt 0) { throw 'No setup to test.' }
    Invoke-Step '1. Fresh per-user install and first start' { Test-FreshInstall }
    Invoke-Step '2. Running tool survives a successful update' { Test-WorkingUpdate }
    Invoke-Step '3. Failed startup restores the previous install' { Test-Rollback '1.0.2' '03-broken' }
    Invoke-Step '4. Late copy error restores the previous install' { Test-Rollback 'late' '04-late-copy' -LateCopy }
    Invoke-Step '5. Wait timeout changes nothing and a concurrent setup is refused' { Test-WaitTimeout }
    Invoke-Step '6. Locked file causes the moves to roll back' { Test-LockedFile }
    Invoke-Step '7a. Downgrade is refused' { Test-Downgrade }
    Invoke-Step '7b. Foreign folder is refused' { Test-ForeignFolder }
    Invoke-Step '8a and 9. The tool survives uninstall, RunOnce cleans up, and settings stay' { Test-UninstallKeepsData }
    Invoke-Step '8b. Explicit data deletion' { Test-UninstallDeletesData }
} finally {
    Invoke-Step 'Stop the test tool cleanly' { Stop-Tool }
    if (Test-Path -LiteralPath $exe) { Invoke-Step 'Ask the remaining sample app to quit' { Quit-App } }
}

Write-Host "$script:failures setup checks failed. Logs: $logs"
if ($script:failures -gt 0) { exit 1 }
exit 0

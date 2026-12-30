#Requires -Version 7.2
# Tries an app's winget entry on a throwaway Windows, before anybody sends it to winget-pkgs: winget's own check, an install and an uninstall.
# winget installs silently, so the setup's question about usage data is never seen. The app has to keep its promise by itself:
# nothing is sent before the switch was on the screen. The relay's name leads to this PC, and an attempt to send leaves a time in kit.json.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$App,
    [Parameter(Mandatory)][string]$Entry,
    [Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][string]$Relay,
    [switch]$OnlyValidate
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test-tools.ps1')
Assert-That ($IsWindows -and $env:CI) 'This changes the hosts file and installs an app: only for a throwaway Windows in CI.'
$logs = Join-Path $Out 'logs'
[void][IO.Directory]::CreateDirectory($logs)
$defines = @{}
foreach ($line in Get-Content -LiteralPath (Join-Path $App 'setup.iss')) {
    if ($line -match '^\s*#define\s+(\w+)\s+"([^"]+)"') { $defines[$Matches[1]] = $Matches[2] }
}
$install = Join-Path $env:LOCALAPPDATA "Programs\$($defines.AppFolder ?? $defines.AppSlug)"
$exe = Join-Path $install $defines.AppExe
$data = ($defines.DataDir ?? "{localappdata}\$($defines.AppName)").Replace('{localappdata}', $env:LOCALAPPDATA).Replace('{userappdata}', $env:APPDATA)
$kit = Join-Path $data 'kit.json'
$registry = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$($defines.AppId)_is1"
$version = [regex]::Match((Get-Content -Path (Join-Path $Entry '*.installer.yaml') -Raw), '(?m)^PackageVersion: (\S+)').Groups[1].Value
$id = [regex]::Match((Get-Content -Path (Join-Path $Entry '*.installer.yaml') -Raw), '(?m)^PackageIdentifier: (\S+)').Groups[1].Value
$script:failures = 0

function Get-App { Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($exe)) -ErrorAction SilentlyContinue | Where-Object { $_.Path -ieq $exe } }
function Save-Screen([string]$Name) {
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    $screen = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $picture = [Drawing.Bitmap]::new($screen.Width, $screen.Height)
    [Drawing.Graphics]::FromImage($picture).CopyFromScreen($screen.Location, [Drawing.Point]::Empty, $screen.Size)
    $picture.Save((Join-Path $logs "$Name.png"), [Drawing.Imaging.ImageFormat]::Png)
}
function Invoke-Winget([string[]]$Arguments) {
    Write-Host "winget $($Arguments -join ' ')"
    $text = Join-Path $Out 'winget.txt'
    $process = Start-Process winget -ArgumentList ($Arguments + '--disable-interactivity') -NoNewWindow -PassThru -RedirectStandardOutput $text
    [void]$process.Handle # Without this PowerShell loses the exit code.
    $ended = $process.WaitForExit(180000)
    Get-Content -LiteralPath $text | Where-Object { $_ -match '[a-z]{3}' } | Write-Host
    if (-not $ended) {
        Save-Screen 'winget-waits'
        Get-Process | Where-Object MainWindowTitle | ForEach-Object { Write-Host "Open window: $($_.ProcessName): $($_.MainWindowTitle)" }
        throw 'winget did not end in 3 minutes.'
    }
    $process.ExitCode
}
function Get-Usage { (Get-Content -LiteralPath $kit -Raw -ErrorAction SilentlyContinue | ConvertFrom-Json -AsHashtable)?['usage.state'] }
function Stop-App {
    Quit-App
    Wait-Until 'The app did not quit.' { -not (Get-App) } 60
}
# As if the first start was three days ago: the first report is due at once.
function Start-Aged {
    $saved = Get-Content -LiteralPath $kit -Raw | ConvertFrom-Json -AsHashtable
    Assert-That ($saved['usage.state'].Enabled) 'Usage data is off: this would prove nothing.'
    $saved['usage.state'].FirstSeen = [DateTimeOffset]::UtcNow.AddDays(-3).ToString('o')
    $saved['usage.state'].Remove('RetryAfter')
    [IO.File]::WriteAllText($kit, ($saved | ConvertTo-Json -Depth 20))
    Start-Program $exe '--background' | Out-Null
    Wait-Until 'The app did not start.' { Get-App }
}
function Test-Tried { [bool](Get-Usage).RetryAfter }

$steps = [ordered]@{
    "winget finds no fault in the entry of $id $version" = {
        winget --version | Write-Host
        Assert-That ((Invoke-Winget @('validate', '--manifest', $Entry)) -eq 0) 'winget validate found a fault or a warning.'
    }
}
if (-not $OnlyValidate) {
    $steps['Install it with winget'] = {
        Add-Content -LiteralPath (Join-Path $env:SystemRoot 'System32\drivers\etc\hosts') -Value "`r`n127.0.0.1 $Relay"
        Clear-DnsClientCache
        Assert-That ((Invoke-Winget @('settings', '--enable', 'LocalManifestFiles')) -eq 0) 'winget takes no local entry.'
        # winget marks a local entry's file as from the internet, and SmartScreen then stops an unsigned one.
        # A file from Microsoft's own list is marked as trusted instead: the last step tries that mark, this only skips the question.
        $env:SEE_MASK_NOZONECHECKS = '1'
        Assert-That ((Invoke-Winget @('install', '--manifest', $Entry, '--accept-package-agreements', '--accept-source-agreements', '--log', (Join-Path $logs 'install.log'))) -eq 0) 'winget install failed.'
        Assert-That ((Get-ItemProperty -LiteralPath $registry).DisplayVersion -eq $version) 'Installed apps shows another version.'
    }
    $steps['The app opens by itself, with the switch on the screen'] = {
        Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
        Wait-Until 'The app did not open.' { Get-App }
        $name = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, 'Share anonymous usage data')
        Wait-Until 'No switch for usage data on the screen.' {
            $own = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty, (Get-App | Select-Object -First 1).Id)
            foreach ($window in [Windows.Automation.AutomationElement]::RootElement.FindAll('Children', $own)) {
                $switch = $window.FindFirst('Descendants', $name)
                if ($switch -and -not $switch.Current.IsOffscreen) { Write-Host "In the window: $($window.Current.Name)"; return $true }
            }
        } 60
        Assert-That (-not (Test-Tried)) 'It tried to send already.'
    }
    $steps['After that window a report that is due is sent: this test would see it'] = {
        Stop-App
        Start-Aged
        Wait-Until 'Nothing was tried.' { Test-Tried } 90
        Stop-App
    }
    $steps['Never shown: a report that is due waits'] = {
        Remove-Item -LiteralPath $data -Recurse -Force
        Start-Program $exe '--background' | Out-Null
        Wait-Until 'The app saved no first start.' { (Get-Usage).FirstSeen }
        Stop-App
        Start-Aged
        Start-Sleep -Seconds 45
        Assert-That ([bool](Get-App)) 'The app ended.'
        Assert-That (-not (Test-Tried) -and -not (Get-Usage).SentDay) 'It tried to send before the switch was on the screen.'
    }
    $steps['Uninstall it with winget'] = {
        Assert-That ((Invoke-Winget @('uninstall', '--manifest', $Entry, '--accept-source-agreements')) -eq 0) 'winget uninstall failed.'
        Wait-Until 'The program is still there.' { -not (Test-Path -LiteralPath $exe) -and -not (Test-Path -LiteralPath $registry) } 60
        # The uninstaller tidies up after winget has ended, and a setup started in that second refuses to run.
        Wait-Until 'The uninstaller did not finish.' {
            $lock = $null
            $held = [Threading.Mutex]::TryOpenExisting("Global\PadinaSetup-$($defines.AppSlug)-transaction", [ref]$lock)
            if ($lock) { $lock.Dispose() }
            -not $held
        } 60
    }
    $steps['Marked as winget marks a file from its own list, SmartScreen lets it run'] = {
        Remove-Item Env:SEE_MASK_NOZONECHECKS
        $url = [regex]::Match((Get-Content -Path (Join-Path $Entry '*.installer.yaml') -Raw), '(?m)^\s*InstallerUrl: (\S+)').Groups[1].Value
        $setup = Join-Path $Out 'marked-setup.exe'
        Invoke-WebRequest -Uri $url -OutFile $setup
        Set-Content -LiteralPath $setup -Stream Zone.Identifier -Value '[ZoneTransfer]', 'ZoneId=2'
        # Through the shell, as winget does it: only that way SmartScreen looks at the mark.
        $process = Start-Process $setup -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=$(Join-Path $logs 'marked-setup.log')" -PassThru
        [void]$process.Handle
        if (-not $process.WaitForExit(90000)) { Save-Screen 'marked-setup-waits'; throw 'The setup did not end.' }
        Assert-That ($process.ExitCode -eq 0 -and (Test-Path -LiteralPath $exe)) "The setup installed nothing, exit code $($process.ExitCode)."
    }
}

foreach ($step in $steps.GetEnumerator()) {
    Invoke-Step $step.Key $step.Value
    if ($script:failures -gt 0) { break }
}
if (Test-Path -LiteralPath $kit) { Copy-Item -LiteralPath $kit -Destination $logs }
Write-Host "$script:failures winget checks failed."
exit ($script:failures -gt 0 ? 1 : 0)

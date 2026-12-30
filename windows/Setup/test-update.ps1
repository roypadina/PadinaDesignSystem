#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Publish,
    [Parameter(Mandatory)][string]$Script,
    [Parameter(Mandatory)][string]$Out
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test-tools.ps1')
$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
$logs = Join-Path $Out 'logs'
[void][IO.Directory]::CreateDirectory($logs)
$Publish = (Resolve-Path -LiteralPath $Publish).Path
$Script = (Resolve-Path -LiteralPath $Script).Path

$defines = @{}
foreach ($line in Get-Content -LiteralPath $Script) {
    if ($line -match '^\s*#define\s+(AppName|AppSlug|AppFolder|SetupName|AppExe|AppId|RepoUrl|DataDir|LogDir)\s+"([^"]+)"') {
        $defines[$Matches[1]] = $Matches[2]
    }
}
foreach ($name in 'AppName', 'AppSlug', 'AppExe', 'AppId', 'RepoUrl') {
    Assert-That ($defines.ContainsKey($name)) "Expected a quoted #define $name in $Script."
}
$folder = $defines.AppFolder ?? $defines.AppSlug
$setupName = "$($defines.SetupName ?? $folder)-Setup.exe"
$repoPath = ([uri]$defines.RepoUrl).AbsolutePath.TrimEnd('/')
$setupPath = "$repoPath/releases/download/v1.0.1/$([uri]::EscapeDataString($setupName))"
$install = Join-Path $env:LOCALAPPDATA "Programs\$folder"
$exe = Join-Path $install $defines.AppExe
$dataFolders = @($defines.DataDir ?? "{localappdata}\$($defines.AppName)"; $defines.LogDir) | Where-Object { $_ } |
    ForEach-Object { $_.Replace('{localappdata}', $env:LOCALAPPDATA).Replace('{userappdata}', $env:APPDATA) }
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) "$($defines.AppName).lnk"
$registry = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$($defines.AppId)_is1"
$keyFile = Join-Path $Out "key-$([Guid]::NewGuid().ToString('N'))"
$serverDir = Join-Path $Out 'server'
$server = Join-Path $serverDir 'updateserver.dll'
$dotnet = (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source
$script:failures = 0
$script:installAttempted = $false

function Get-AppProcess {
    Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($exe)) -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -ieq $exe }
}

function Test-FileVersion([string]$Version) {
    if (-not [IO.File]::Exists($exe)) { return $false }
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
    (@($info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart, $info.FilePrivatePart) -join '.') -eq "$Version.0"
}

function Use-Feed([string]$Name, [string[]]$Options, [scriptblock]$Body) {
    $requests = Join-Path $logs "$Name-requests.log"
    $setup = Join-Path $Out "1.0.1\$setupName"
    $start = [Diagnostics.ProcessStartInfo]::new($dotnet)
    $start.WorkingDirectory = $Out
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($arg in @($server, 'serve', $script:port, $keyFile, $defines.AppSlug, '1.0.1', $repoPath, $setup, $requests) + $Options) {
        $start.ArgumentList.Add($arg)
    }
    $process = [Diagnostics.Process]::Start($start)
    $errors = $process.StandardError.ReadToEndAsync()
    try {
        $ready = $process.StandardOutput.ReadLineAsync().WaitAsync([TimeSpan]::FromSeconds(60)).GetAwaiter().GetResult()
        Assert-That ($ready -eq 'Ready') "Feed server did not start. See $Name-server.log."
        & $Body $requests
    } finally {
        $process.StandardInput.Close()
        try {
            Assert-That ($process.WaitForExit(10000)) 'Feed server did not stop after stdin closed.'
            [IO.File]::WriteAllText((Join-Path $logs "$Name-server.log"), $errors.GetAwaiter().GetResult())
            Assert-That ($process.ExitCode -eq 0) "Feed server exited $($process.ExitCode). See $Name-server.log."
        } finally {
            $process.Dispose()
        }
    }
}

function Request-Update {
    $process = Start-Program $exe '--install-update'
    try {
        Assert-That ($process.WaitForExit(15000)) '--install-update did not return.'
        Assert-That ($process.ExitCode -eq 0) "--install-update returned $($process.ExitCode)."
        $process.Id
    } finally {
        $process.Dispose()
    }
}

function Test-SetupProcess([string]$Name) {
    $Name -ieq $setupName -or $Name -match '^setup-[0-9a-f]{32}\.(exe|tmp)$'
}

$steps = [ordered]@{
    '1. Build 1.0.0 and 1.0.1 with a throwaway feed' = {
        Assert-That ($IsWindows -and [Environment]::Is64BitOperatingSystem -and
            [Environment]::OSVersion.Version.Build -ge 22000) 'Windows 11 x64 compatibility is required.'
        Assert-That (-not (Test-Path -LiteralPath $install) -and -not (Test-Path -LiteralPath $registry) -and
            -not (Test-Path -LiteralPath $shortcut)) "$($defines.AppName) is already installed."
        # The last step deletes them.
        foreach ($path in $dataFolders) { Assert-That (-not (Test-Path -LiteralPath $path)) "$path has data already." }
        & $dotnet build (Join-Path $PSScriptRoot 'UpdateServer') --artifacts-path (Join-Path $Out 'build') -o $serverDir
        if ($LASTEXITCODE -ne 0) { throw 'Update server build failed.' }
        $key = & $dotnet $server key $keyFile
        if ($LASTEXITCODE -ne 0) { throw 'Update server key generation failed.' }
        $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
        $listener.Start()
        try { $script:port = $listener.LocalEndpoint.Port }
        finally { $listener.Stop() }
        $properties = @("-p:KitUpdateFeed=http://127.0.0.1:$($script:port)/appcast.xml", "-p:KitUpdateKey=$key")
        foreach ($version in '1.0.0', '1.0.1') {
            $source = Join-Path $Out "publish $version"
            & $Publish -Version $version -Out $source -Properties $properties
            if ($LASTEXITCODE -ne 0) { throw "Publish failed for $version." }
            & (Join-Path $PSScriptRoot 'build-setup.ps1') -Script $Script -Source $source -Out (Join-Path $Out $version)
        }
    }
    '2. Install 1.0.0 and wait for the app' = {
        $script:installAttempted = $true
        Assert-That ((Wait-Setup (Start-Setup '1.0.0' 'install')) -eq 0) 'Fresh setup failed.'
        Wait-Until 'The installed app did not start.' { Get-AppProcess }
        $script:original = Get-AppProcess | Select-Object -First 1
        Assert-That (Test-FileVersion '1.0.0') 'Expected the installed file version to be 1.0.0.'
        Assert-That (-not (Test-Guarded $script:original.Id)) 'The installed app inherited RedirectionGuard from the setup.'
        Write-Host "Installed app PID $($script:original.Id)"
    }
    '3. Reject the changed setup without starting it' = {
        Use-Feed 'changed' '--changed' {
            param($requests)
            $trace = "update-processes-$([Guid]::NewGuid().ToString('N'))"
            # Polling could miss a setup that exits immediately.
            Register-CimIndicationEvent -Query 'SELECT * FROM Win32_ProcessStartTrace' -SourceIdentifier $trace | Out-Null
            try {
                $launcher = Request-Update
                Wait-Until 'The app did not request the changed setup.' {
                    (Get-Content -LiteralPath $requests) -ccontains $setupPath
                } 120
                Start-Sleep -Seconds 5
                $started = @(Get-Event -SourceIdentifier $trace -ErrorAction SilentlyContinue |
                    ForEach-Object { $_.SourceEventArgs.NewEvent })
                Assert-That (@($started | Where-Object ProcessID -eq $launcher).Count -gt 0) 'The process trace missed the update command.'
                $setups = @($started | Where-Object { Test-SetupProcess $_.ProcessName })
                Assert-That ($setups.Count -eq 0) "A setup process started: $($setups.ProcessName -join ', ')."
                Assert-That (-not $script:original.HasExited) "App PID $($script:original.Id) exited after the changed download."
                Assert-That (Test-FileVersion '1.0.0') 'The changed setup altered the installed version.'
            } finally {
                Unregister-Event -SourceIdentifier $trace
                Remove-Event -SourceIdentifier $trace -ErrorAction SilentlyContinue
            }
        }
    }
    '4. Install the signed update and restart into 1.0.1' = {
        Use-Feed 'signed' @() {
            $clock = [Diagnostics.Stopwatch]::StartNew()
            [void](Request-Update)
            Wait-Until 'The app did not restart into registered version 1.0.1.' {
                $entry = Get-ItemProperty -LiteralPath $registry -ErrorAction SilentlyContinue
                $replacement = Get-AppProcess | Where-Object Id -ne $script:original.Id | Select-Object -First 1
                $script:original.HasExited -and $replacement -and (Test-FileVersion '1.0.1') -and
                    $entry.DisplayName -eq $defines.AppName -and $entry.DisplayVersion -eq '1.0.1'
            } (120 - [int][Math]::Ceiling($clock.Elapsed.TotalSeconds))
            $updated = (Get-AppProcess | Select-Object -First 1).Id
            Assert-That (-not (Test-Guarded $updated)) 'The updated app inherited RedirectionGuard from the setup.'
            Write-Host "Updated app PID $updated"
            # Setup watches the restarted app before releasing the transaction for uninstall.
            Wait-Until 'The update setup did not exit.' {
                -not (Get-Process -Name 'setup-*' -ErrorAction SilentlyContinue |
                    Where-Object { Test-SetupProcess "$($_.ProcessName).exe" })
            } 60
        }
    }
    '5. Uninstall with everything: no folder of the app is left' = {
        Invoke-Uninstall 'uninstall' '/DELETEDATA=1'
        foreach ($path in $dataFolders) { Assert-That (-not (Test-Path -LiteralPath $path)) "Uninstall with /DELETEDATA=1 left $path." }
        $names = @($folder, $defines.AppName | ForEach-Object { $_ -replace '\W' } | Select-Object -Unique)
        # Temp belongs to Windows: .NET unpacks one-file programs there.
        $left = @(
            Get-ChildItem -LiteralPath $env:USERPROFILE -Directory -Force
            Get-ChildItem -LiteralPath $env:LOCALAPPDATA, $env:APPDATA -Directory -Force -Recurse -Depth 2 -ErrorAction SilentlyContinue |
                Where-Object { -not $_.FullName.StartsWith((Join-Path $env:LOCALAPPDATA 'Temp') + '\', 'OrdinalIgnoreCase') }
        ) | Where-Object { $found = $_.Name -replace '\W'; $names | Where-Object { $found -like "$_*" } }
        Assert-That (@($left).Count -eq 0) "Uninstall with /DELETEDATA=1 left: $($left.FullName -join ', ')."
    }
}

try {
    foreach ($step in $steps.GetEnumerator()) {
        Invoke-Step $step.Key $step.Value
        if ($script:failures -gt 0) { break }
    }
} finally {
    [IO.File]::Delete($keyFile)
    if ($script:installAttempted -and (Get-AppProcess)) {
        Invoke-Step 'Ask the remaining app to quit' { Quit-App }
    }
}

Write-Host "$script:failures update checks failed. Logs: $logs"
if ($script:failures -gt 0) { exit 1 }
exit 0

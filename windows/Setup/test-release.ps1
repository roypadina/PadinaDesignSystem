#Requires -Version 7.2
# Proves one release of an app on a throwaway Windows, with the very files that users get and the real update key.
# Before it is public: -Release is a folder with the setup, appcast.xml and appcast.xml.signature. github.com then leads to this PC.
# When it is public: without -Release. The app and this script ask the real github.com.
# The version before it updates itself: the last public one, as users have it. For a first release, 0.0.1 built from the same source with the same key and feed.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$App,
    [Parameter(Mandatory)][string]$Key,
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$Out,
    [string]$Release,
    [string]$Relay
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test-tools.ps1')
Assert-That ($IsWindows -and $env:CI) 'This changes the hosts file and the trusted certificates: only for a throwaway Windows in CI.'
$App = (Resolve-Path -LiteralPath $App).Path
$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
$logs = Join-Path $Out 'logs'
[void][IO.Directory]::CreateDirectory($logs)

$defines = @{}
foreach ($line in Get-Content -LiteralPath (Join-Path $App 'setup.iss')) {
    if ($line -match '^\s*#define\s+(\w+)\s+"([^"]+)"') { $defines[$Matches[1]] = $Matches[2] }
}
$folder = $defines.AppFolder ?? $defines.AppSlug
$setupName = "$($defines.SetupName ?? $folder)-Setup.exe"
$repoPath = ([uri]$defines.RepoUrl).AbsolutePath.Trim('/')
$feed = "https://github.com/$repoPath/releases/latest/download/appcast.xml"
$install = Join-Path $env:LOCALAPPDATA "Programs\$folder"
$exe = Join-Path $install $defines.AppExe
$data = ($defines.DataDir ?? "{localappdata}\$($defines.AppName)").Replace('{localappdata}', $env:LOCALAPPDATA).Replace('{userappdata}', $env:APPDATA)
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) "$($defines.AppName).lnk"
$registry = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$($defines.AppId)_is1"
$hosts = Join-Path $env:SystemRoot 'System32\drivers\etc\hosts'
$hostsBefore = [IO.File]::ReadAllText($hosts)
$server = Join-Path $Out 'server\updateserver.dll'
$certificate = Join-Path $Out 'github.pfx'
$script:failures = 0
$script:tried = $false

function Get-AppProcess {
    Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($exe)) -ErrorAction SilentlyContinue | Where-Object { $_.Path -ieq $exe }
}

function Test-Installed([string]$Wanted) {
    $entry = Get-ItemProperty -LiteralPath $registry -ErrorAction SilentlyContinue
    $info = [IO.File]::Exists($exe) ? [Diagnostics.FileVersionInfo]::GetVersionInfo($exe) : $null
    $entry.DisplayVersion -eq $Wanted -and $info -and "$($info.FileMajorPart).$($info.FileMinorPart).$($info.FileBuildPart)" -eq (($Wanted -split '\.')[0..2] -join '.')
}

function Set-Hosts([string[]]$Names) {
    [IO.File]::WriteAllText($hosts, $hostsBefore + "`r`n" + (($Names | ForEach-Object { "127.0.0.1 $_" }) -join "`r`n") + "`r`n")
    Clear-DnsClientCache
}

function Get-Saved([string]$Name) { (Get-Content -LiteralPath (Join-Path $data 'kit.json') -Raw -ErrorAction SilentlyContinue | ConvertFrom-Json -AsHashtable)?["updates.$Name"] }
function Get-Answer { Get-Saved 'lastCheckResult' }
function Test-Sent([string]$Requests, [string]$File) { (Get-Content -LiteralPath $Requests) -ccontains "sent $File" }

# A failed command must not leave an empty signature behind: the app would refuse that for another reason.
function Get-Signature([string]$KeyFile, [string]$File) {
    $signature = dotnet $server sign $KeyFile $File
    Assert-That ($LASTEXITCODE -eq 0 -and [Convert]::FromBase64String($signature).Length -eq 64) "No signature for $File."
    $signature
}

# Runs the stand-in for github.com with these files while the body runs.
function Use-Release([string]$Name, [string]$Files, [scriptblock]$Body) {
    $requests = Join-Path $logs "$Name-requests.log"
    $start = [Diagnostics.ProcessStartInfo]::new((Get-Command dotnet -CommandType Application | Select-Object -First 1).Source)
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    foreach ($arg in $server, 'github', $certificate, $repoPath, $Version, $Files, $requests) { $start.ArgumentList.Add($arg) }
    $process = [Diagnostics.Process]::Start($start)
    try {
        Assert-That ($process.StandardOutput.ReadLineAsync().WaitAsync([TimeSpan]::FromSeconds(60)).GetAwaiter().GetResult() -eq 'Ready') 'The stand-in for github.com did not start.'
        & $Body $requests
    } finally {
        $process.StandardInput.Close()
        if (-not $process.WaitForExit(10000)) { $process.Kill() }
        $process.Dispose()
    }
}

function Request-Update {
    $process = Start-Program $exe '--install-update'
    Assert-That ($process.WaitForExit(15000)) '--install-update did not return.'
    Assert-That ($process.ExitCode -eq 0) "--install-update returned $($process.ExitCode)."
}

function Test-Refused([string]$Name, [string]$Files, [bool]$AsksForSetup) {
    Use-Release $Name $Files {
        param($requests)
        $before = (Get-AppProcess | Select-Object -First 1).Id
        $failedBefore = "$(Get-Saved 'lastFailedCheck')"
        $trace = "release-$([Guid]::NewGuid().ToString('N'))"
        # Polling could miss a setup that exits immediately.
        Register-CimIndicationEvent -Query 'SELECT * FROM Win32_ProcessStartTrace' -SourceIdentifier $trace | Out-Null
        try {
            Request-Update
            # The app must have had every byte, and then have said no itself: a broken download would look the same from outside.
            if ($AsksForSetup) {
                Wait-Until 'The app did not download the setup.' { Test-Sent $requests $setupName } 120
                Wait-Until 'The app kept the setup.' { -not (Get-ChildItem -Path (Join-Path $data 'Updates\setup-*.exe') -ErrorAction SilentlyContinue) } 60
            } else {
                Wait-Until "The app did not say that the check failed: $(Get-Answer)" {
                    (Test-Sent $requests 'appcast.xml') -and (Test-Sent $requests 'appcast.xml.signature') -and
                        "$(Get-Saved 'lastFailedCheck')" -cne $failedBefore -and (Get-Answer) -like 'Could not check for updates*'
                } 60
            }
            Start-Sleep -Seconds 3
            $names = @(Get-Event -SourceIdentifier $trace -ErrorAction SilentlyContinue | ForEach-Object { $_.SourceEventArgs.NewEvent.ProcessName })
            Assert-That ($names -contains $defines.AppExe) 'The process trace missed the update command.'
            Assert-That (-not ($names -match '^setup-[0-9a-f]{32}\.(exe|tmp)$')) "A setup started: $($names -join ', ')."
        } finally {
            Unregister-Event -SourceIdentifier $trace
            Remove-Event -SourceIdentifier $trace -ErrorAction SilentlyContinue
        }
        Assert-That (@(Get-Content -LiteralPath $requests | Where-Object { $_.EndsWith("/$setupName") }).Count -gt 0 -eq $AsksForSetup) 'The setup was asked for before the feed was found good, or not at all.'
        Assert-That ((Get-AppProcess).Id -contains $before) 'The app ended.'
        Assert-That (Test-Installed $old) 'The installed version changed.'
        Write-Host "Refused. The app says: $(Get-Answer)"
    }
}

function New-Files([string]$Name) {
    $path = Join-Path $Out "files\$Name"
    [void][IO.Directory]::CreateDirectory($path)
    if ($Name -ne 'none') { Copy-Item -Path (Join-Path $Release '*') -Include $setupName, 'appcast.xml', 'appcast.xml.signature' -Destination $path }
    $path
}

function Install-Fresh([string]$Setup, [string]$Wanted, [string]$Log) {
    $script:tried = $true
    $process = Start-Program $Setup @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=$(Join-Path $logs "$Log.log")")
    Assert-That ((Wait-Setup $process) -eq 0) 'The setup failed.'
    Wait-Until 'The installed app did not start.' { Get-AppProcess }
    Assert-That (Test-Installed $Wanted) "Not version $Wanted."
}

function Test-Update {
    $before = (Get-AppProcess | Select-Object -First 1).Id
    Request-Update
    Wait-Until "The app did not restart into version $Version. It says: $(Get-Answer)" {
        (Get-AppProcess | Where-Object Id -ne $before) -and -not (Get-Process -Id $before -ErrorAction SilentlyContinue) -and (Test-Installed $Version)
    } 180
    Wait-Until 'The update setup did not exit.' { -not (Get-Process -Name 'setup-*' -ErrorAction SilentlyContinue) } 60
    # The setup watches the new version for 30 seconds and brings the old one back when it ends.
    Assert-That (Test-Installed $Version) "The setup went back to $old."
    Assert-That ([bool](Get-AppProcess)) 'The updated app is not running.'
    Assert-That (-not (Test-Guarded (Get-AppProcess | Select-Object -First 1).Id)) 'The updated app inherited RedirectionGuard from the setup.'
    Write-Host "Updated from $old to $Version."
}

$public = Invoke-RestMethod "https://api.github.com/repos/$repoPath/releases?per_page=100" -Headers @{ Authorization = "Bearer $env:GH_TOKEN" } |
    ForEach-Object { $_ } | Where-Object { -not $_.draft -and -not $_.prerelease -and $_.tag_name -match '^v\d+(\.\d+)+$' } |
    ForEach-Object { [version]$_.tag_name.Substring(1) } | Where-Object { $_ -lt [version]$Version } | Sort-Object | Select-Object -Last 1
$old = $public ? "$public" : '0.0.1'

$steps = [ordered]@{
    ($public ? "Download the public $old" : "Build $old with the real feed and key") = {
        Assert-That (-not (Test-Path -LiteralPath $install) -and -not (Test-Path -LiteralPath $data)) "$($defines.AppName) is already here."
        # The release's setup has the relay built in: a test is no user.
        if ($Relay) { Set-Hosts $Relay }
        if ($public) {
            [void][IO.Directory]::CreateDirectory((Join-Path $Out $old))
            Invoke-WebRequest "https://github.com/$repoPath/releases/download/v$old/$setupName" -OutFile (Join-Path $Out "$old\$setupName")
            return
        }
        $source = Join-Path $Out 'publish'
        & (Join-Path $App 'publish.ps1') -Version $old -Out $source -Properties "-p:KitUpdateFeed=$feed", "-p:KitUpdateKey=$Key"
        if ($LASTEXITCODE) { throw 'Publish failed.' }
        & (Join-Path $App 'external/PadinaDesignSystem/windows/Setup/build-setup.ps1') -Script (Join-Path $App 'setup.iss') -Source $source -Out (Join-Path $Out $old)
    }
}
if ($Release) {
    $Release = (Resolve-Path -LiteralPath $Release).Path
    $steps['Lead github.com to this PC'] = {
        dotnet build (Join-Path $PSScriptRoot 'UpdateServer') --artifacts-path (Join-Path $Out 'build') -o (Join-Path $Out 'server')
        if ($LASTEXITCODE) { throw 'The server build failed.' }
        $names = 'github.com', 'release-assets.githubusercontent.com'
        $cert = New-SelfSignedCertificate -DnsName $names -CertStoreLocation 'Cert:\LocalMachine\My' -KeyExportPolicy Exportable
        [IO.File]::WriteAllBytes($certificate, $cert.Export('Pfx', ''))
        $root = [Security.Cryptography.X509Certificates.X509Store]::new('Root', 'LocalMachine')
        $root.Open('ReadWrite')
        $root.Add([Security.Cryptography.X509Certificates.X509CertificateLoader]::LoadCertificate($cert.RawData))
        $root.Close()
        Set-Hosts (@($names) + @($Relay | Where-Object { $_ }))
        $script:setupFile = Join-Path $Release $setupName
    }
    $steps["Install $old. The repo has no release: no error, and the app goes on"] = {
        Install-Fresh (Join-Path $Out "$old\$setupName") $old 'install-old'
        Use-Release 'none' (New-Files 'none') {
            Request-Update
            Wait-Until "The app says: $(Get-Answer)" { (Get-Answer) -eq 'There is no published version right now.' }
            Assert-That (Test-Installed $old) 'The installed version changed.'
        }
    }
    $steps['Refuse a feed that was changed after signing'] = {
        $files = New-Files 'feed'
        $cast = Join-Path $files 'appcast.xml'
        [IO.File]::AppendAllText($cast, "`n")
        Test-Refused 'feed' $files $false
    }
    $steps['Refuse a feed and a setup signed with another key'] = {
        $files = New-Files 'key'
        $other = Join-Path $Out 'other-key'
        dotnet $server key $other | Out-Null
        Assert-That ($LASTEXITCODE -eq 0) 'No other key.'
        $cast = Join-Path $files 'appcast.xml'
        $signed = Get-Signature $other (Join-Path $files $setupName)
        $text = [IO.File]::ReadAllText($cast)
        $changed = $text -replace 'edSignature="[^"]+"', "edSignature=`"$signed`""
        Assert-That ($changed -cne $text) 'The feed has no signature to replace.'
        [IO.File]::WriteAllText($cast, $changed)
        [IO.File]::WriteAllText("$cast.signature", (Get-Signature $other $cast))
        [IO.File]::Delete($other)
        Test-Refused 'key' $files $false
    }
    $steps['Refuse a setup with one changed byte'] = {
        $files = New-Files 'setup'
        $file = [IO.File]::Open((Join-Path $files $setupName), 'Open', 'ReadWrite')
        try {
            $file.Position = [long]($file.Length / 2)
            $byte = $file.ReadByte()
            $file.Position--
            $file.WriteByte($byte -bxor 1)
        } finally { $file.Dispose() }
        Test-Refused 'setup' $files $true
    }
    $steps["Update from $old to $Version with the real signature"] = {
        Use-Release 'release' (New-Files 'release') { Test-Update }
    }
} else {
    $steps['Download the setup as a user does, and compare its SHA-256'] = {
        $script:setupFile = Join-Path $Out $setupName
        Invoke-WebRequest "https://github.com/$repoPath/releases/latest/download/$setupName" -OutFile $script:setupFile
        $notes = (Invoke-RestMethod "https://api.github.com/repos/$repoPath/releases/latest" -Headers @{ Authorization = "Bearer $env:GH_TOKEN" })
        Assert-That ($notes.tag_name -ceq "v$Version" -and -not $notes.prerelease) "The latest release is $($notes.tag_name)."
        $sum = (Get-FileHash -LiteralPath $script:setupFile -Algorithm SHA256).Hash.ToLowerInvariant()
        Assert-That (($notes.body -split '\r?\n')[0] -ceq "SHA-256: $sum") "The first line of the notes is not the sum of the download, $sum."
        Write-Host "$setupName $sum"
    }
    $steps["Install $old and update it from github.com"] = {
        Install-Fresh (Join-Path $Out "$old\$setupName") $old 'install-old'
        Test-Update
    }
}
$steps['Uninstall with everything'] = {
    Invoke-Uninstall 'uninstall-updated' '/DELETEDATA=1'
    Assert-That (-not (Test-Path -LiteralPath $data)) "Uninstall with /DELETEDATA=1 left $data."
}
$steps["Install $Version fresh, and uninstall it"] = {
    Install-Fresh $script:setupFile $Version 'install-new'
    if ($Relay) {
        $code = [IO.Path]::ChangeExtension($exe, '.dll')
        if (-not [IO.File]::Exists($code)) { $code = $exe }
        $built = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($code))
        # In the file: the name, one byte with the length of the address, the address.
        $address = $built -cmatch '(?s)KitFeedbackEndpoint(.)(https?://[\x21-\x7E]+)' ? $Matches[2].Substring(0, [Math]::Min([int][char]$Matches[1], $Matches[2].Length)) : 'nowhere'
        Assert-That ($address.TrimEnd('/') -ceq "https://$Relay") "Reports and usage data go to $address."
        Write-Host "Reports and usage data go to $address."
    }
    if (-not $Release) {
        Request-Update
        Wait-Until "The app says: $(Get-Answer)" { (Get-Answer) -eq 'You have the newest version.' }
        Assert-That (Test-Installed $Version) 'The installed version changed.'
        Write-Host "The app says: $(Get-Answer)"
    }
    Invoke-Uninstall 'uninstall-new' '/DELETEDATA=1'
}

try {
    foreach ($step in $steps.GetEnumerator()) {
        Invoke-Step $step.Key $step.Value
        if ($script:failures -gt 0) { break }
    }
} finally {
    if ($script:tried -and (Get-AppProcess)) { Invoke-Step 'Ask the remaining app to quit' { Quit-App } }
    [IO.File]::WriteAllText($hosts, $hostsBefore)
    Clear-DnsClientCache
}

Write-Host "$script:failures release checks failed. Logs: $logs"
exit ($script:failures -gt 0 ? 1 : 0)

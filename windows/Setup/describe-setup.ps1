#Requires -Version 7.2
# Writes build.json beside a release's setup: what the release tool needs to know, and to check, before it signs.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Script,
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][Collections.IDictionary]$Built
)

$ErrorActionPreference = 'Stop'
$defines = @{}
foreach ($line in Get-Content -LiteralPath $Script) {
    if ($line -match '^\s*#define\s+(\w+)\s+"([^"]+)"') { $defines[$Matches[1]] = $Matches[2] }
}
if ($defines.RepoUrl -ne "https://github.com/$env:GITHUB_REPOSITORY") { throw "RepoUrl in $Script is not this repo." }

# A publish script can forget -Properties. The app would then never update, and nobody would notice.
$program = Join-Path $Source $defines.AppExe
$code = [IO.Path]::ChangeExtension($program, '.dll')
if (-not [IO.File]::Exists($code)) { $code = $program }
$text = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($code))
foreach ($name in $Built.Keys) {
    if (-not $text.Contains($Built[$name], [StringComparison]::Ordinal)) { throw "$name is not built into $code." }
}

$setup = @(Get-ChildItem -LiteralPath $Out -Filter '*-Setup.exe' -File)
if ($setup.Count -ne 1) { throw "Expected one setup in $Out." }
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo($program)
[ordered]@{
    repo = $env:GITHUB_REPOSITORY
    commit = $env:GITHUB_SHA
    name = $defines.AppName
    slug = $defines.AppSlug
    version = $version.ProductVersion
    file = $setup[0].Name
    length = $setup[0].Length
    sha256 = (Get-FileHash -LiteralPath $setup[0].FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    feed = $Built.KitUpdateFeed
    key = $Built.KitUpdateKey
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Out 'build.json') -Encoding utf8
Get-Content -LiteralPath (Join-Path $Out 'build.json')

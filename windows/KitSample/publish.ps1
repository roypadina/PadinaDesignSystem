#Requires -Version 7.2
[CmdletBinding()]
param(
    [string]$Version,
    [Parameter(Mandatory)][string]$Out,
    [string[]]$Properties = @()
)

$ErrorActionPreference = 'Stop'
$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
$work = Join-Path $Out ".publish-$([Guid]::NewGuid().ToString('N'))"
$build = @('-c', 'Release', '-r', 'win-x64', '--self-contained', '-p:DebugType=None', '-p:DebugSymbols=false',
    '--artifacts-path', $work)
if ($Version) { $build += "-p:Version=$Version" }
try {
    dotnet publish (Join-Path $PSScriptRoot 'App') @build @Properties -p:PublishSingleFile=false -o $Out
    if ($LASTEXITCODE -ne 0) { throw 'App publish failed.' }
    $tools = Join-Path $work 'tool'
    dotnet publish (Join-Path $PSScriptRoot 'Tool') @build -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true -o $tools
    if ($LASTEXITCODE -ne 0) { throw 'Tool publish failed.' }
    Copy-Item -LiteralPath (Join-Path $tools 'kitsample-tool.exe') -Destination $Out
} finally {
    if ([IO.Directory]::Exists($work)) { [IO.Directory]::Delete($work, $true) }
}

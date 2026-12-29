#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Script,
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Out,
    [string]$SignCommand
)

$ErrorActionPreference = 'Stop'
$Script = (Resolve-Path -LiteralPath $Script).Path
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
[void][IO.Directory]::CreateDirectory($Out)

# The official release and its asset digest are both pinned.
$version = '7.1.1'
$sha256 = '8a5a6711c3766a6e5fb74f280ba0e3551e719ce94538d901fdbd1f8f9920b3f0'
$asset = "innosetup-$version-x64.exe"
$url = "https://github.com/jrsoftware/issrc/releases/download/is-7_1_1/$asset"
$cache = Join-Path $env:LOCALAPPDATA "PadinaSetup\Inno Setup $version"
$cachedCompiler = Join-Path $cache 'ISCC.exe'

function Find-Compiler {
    $candidates = @(
        $cachedCompiler
        (Get-Command ISCC.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty Source)
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 7\ISCC.exe')
        (Join-Path $env:ProgramFiles 'Inno Setup 7\ISCC.exe')
    )
    foreach ($file in $candidates) {
        if ($file -and [IO.File]::Exists($file)) {
            $reported = & $file --version 2>$null
            if ($LASTEXITCODE -eq 0 -and ($reported -join '').Trim() -eq $version) {
                return $file
            }
        }
    }
}

$compiler = Find-Compiler
if (-not $compiler) {
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $cache))
    # A private download avoids colliding with another build. The compiler install is serialized.
    $lockPath = "$cache.lock"
    $deadline = [DateTime]::UtcNow.AddMinutes(2)
    do {
        try { $lock = [IO.File]::Open($lockPath, 'OpenOrCreate', 'ReadWrite', 'None') }
        catch [IO.IOException] {
            if ([DateTime]::UtcNow -ge $deadline) { throw }
            Start-Sleep -Milliseconds 250
        }
    } until ($lock)
    try {
        $compiler = Find-Compiler
        if (-not $compiler) {
            $download = Join-Path (Split-Path -Parent $cache) "$([Guid]::NewGuid().ToString('N'))-$asset"
            try {
                Write-Host "Downloading Inno Setup $version from $url"
                Invoke-WebRequest -Uri $url -OutFile $download
                $actual = (Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash
                if ($actual -ne $sha256) { throw "Inno Setup SHA-256 mismatch. Expected $sha256, got $actual." }
                Write-Host "Verified Inno Setup SHA-256 $actual"
                $start = [Diagnostics.ProcessStartInfo]::new($download)
                foreach ($arg in @('/CURRENTUSER', '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART',
                        '/SP-', '/NOICONS', "/DIR=$cache", "/LOG=$(Join-Path $Out 'inno-bootstrap.log')")) {
                    $start.ArgumentList.Add($arg)
                }
                $install = [Diagnostics.Process]::Start($start)
                try {
                    $install.WaitForExit()
                    if ($install.ExitCode -ne 0) { throw "Inno Setup bootstrap exited $($install.ExitCode)." }
                } finally {
                    $install.Dispose()
                }
                $compiler = Find-Compiler
                if (-not $compiler) { throw "Inno Setup $version was not installed in $cache." }
            } finally {
                if ([IO.File]::Exists($download)) { [IO.File]::Delete($download) }
            }
        }
    } finally {
        $lock.Dispose()
    }
}

# The app's icon as a sharp picture for the corner of the window and for the last page, in the sizes that Inno's help lists for 100 to 250 %.
function Save-Pictures([string]$Icon, [string]$Folder) {
    Add-Type -AssemblyName System.Drawing
    [void][IO.Directory]::CreateDirectory($Folder)
    # Not Icon's constructor: it never finds the picture of 256 pixels.
    $largest = [Drawing.Icon]::ExtractIcon($Icon, 0, 256)
    $picture = $largest.ToBitmap()
    if ($picture.Width -ne 256) { throw "Cannot read a picture of 256 pixels from $Icon." }
    $edges = [Drawing.Imaging.ImageAttributes]::new()
    $edges.SetWrapMode([Drawing.Drawing2D.WrapMode]::TileFlipXY)
    foreach ($size in '58x58', '77x77', '97x97', '116x116', '124x124', '143x143', '159x159',
        '202x386', '269x515', '336x643', '403x772', '430x824', '498x953', '534x1022') {
        [int]$width, [int]$height = $size -split 'x'
        $small = [Drawing.Bitmap]::new($width, $height)
        $graphics = [Drawing.Graphics]::FromImage($small)
        $graphics.InterpolationMode = 'HighQualityBicubic'
        $graphics.PixelOffsetMode = 'HighQuality'
        $kind, $part = if ($width -eq $height) { 'small', 0.76 } else { 'large', 0.5 }  # Its place reaches to the window's edge.
        $inner = [int]($width * $part)
        $place = [Drawing.Rectangle]::new([int](($width - $inner) / 2), [int](($height - $inner) / 2), $inner, $inner)
        $graphics.DrawImage($picture, $place, 0, 0, $picture.Width, $picture.Height, 'Pixel', $edges)
        $graphics.Dispose()
        $small.Save((Join-Path $Folder "$kind-$size.png"), [Drawing.Imaging.ImageFormat]::Png)
        $small.Dispose()
    }
    $edges.Dispose(); $picture.Dispose(); $largest.Dispose()
}

$compilerArgs = @('-ni', "-DSourceDir=$Source", "-O$Out")
# Is the relay's address built in (PadinaKit.targets)? In the program, the name stands right before the length of the value.
$text = Get-Content -LiteralPath $Script -Raw
$appExe = [regex]::Match($text, '(?m)^\s*#define\s+AppExe\s+"([^"]+)"').Groups[1].Value
if ($appExe) {
    $code = [IO.Path]::ChangeExtension((Join-Path $Source $appExe), '.dll')
    if (-not [IO.File]::Exists($code)) { $code = Join-Path $Source $appExe }
    if ([Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($code)) -cnotmatch 'KitFeedbackEndpoint[\x01-\xFE]') { $compilerArgs += '-DNoUsageData' }
}
if ($SignCommand) { $compilerArgs += '-DPadinaSign', "-sPadina=$SignCommand" }
$images = Join-Path ([IO.Path]::GetTempPath()) "padina-setup-$([Guid]::NewGuid().ToString('N'))"
try {
    $appIcon = [regex]::Match($text, '(?m)^\s*#define\s+AppIcon\s+"([^"]+)"').Groups[1].Value
    if ($appIcon) {
        Save-Pictures (Join-Path ([IO.Path]::GetDirectoryName($Script)) $appIcon) $images
        $compilerArgs += "-DIconPictures=$images"
    }
    Write-Host "Compiling $Script with $compiler"
    & $compiler @compilerArgs $Script
    if ($LASTEXITCODE -ne 0) { throw "ISCC exited $LASTEXITCODE compiling $Script." }
} finally {
    if ([IO.Directory]::Exists($images)) { [IO.Directory]::Delete($images, $true) }
}

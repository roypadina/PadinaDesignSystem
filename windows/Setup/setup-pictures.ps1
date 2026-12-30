#Requires -Version 7.2
# For CI: clicks through the sample's setup and uninstall in light and dark mode and takes a picture of each step.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Setup,
    [Parameter(Mandatory)][string]$Out
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test-tools.ps1')
$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
[void][IO.Directory]::CreateDirectory($Out)
$install = Join-Path $env:LOCALAPPDATA 'Programs\kit-sample'
$data = Join-Path $env:LOCALAPPDATA 'KitSample'
$env:KITSAMPLE_HOME = $data
$icon = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\KitSample\App\AppIcon.ico')).Path
$theme = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'

Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class Screens
{
    private delegate bool Each(IntPtr window, IntPtr state);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Each each, IntPtr state);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, Each each, IntPtr state);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int size);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr first, IntPtr second);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Bounds bounds);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
    [StructLayout(LayoutKind.Sequential)] public struct Bounds { public int Left, Top, Right, Bottom; }

    public static string Text(IntPtr window)
    {
        var text = new StringBuilder(400);
        GetWindowText(window, text, text.Capacity);
        return text.ToString();
    }

    /// <summary>The window, then the button in it, or nothing.</summary>
    public static IntPtr[] Button(string title, string label)
    {
        IntPtr[] found = null;
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window) || !Text(window).Contains(title)) return true;
            EnumChildWindows(window, (child, _) =>
            {
                if (!IsWindowVisible(child) || !IsWindowEnabled(child) || Text(child).Replace("&", "") != label) return true;
                found = new[] { window, child };
                return false;
            }, IntPtr.Zero);
            return found == null;
        }, IntPtr.Zero);
        return found;
    }

    public static void Click(IntPtr button) => PostMessage(button, 0xF5, IntPtr.Zero, IntPtr.Zero);
    public static Bounds Place(IntPtr window) { GetWindowRect(window, out var bounds); return bounds; }
}
'@

function Save-Screen([string]$Name) {
    $screen = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $picture = [Drawing.Bitmap]::new($screen.Width, $screen.Height)
    $graphics = [Drawing.Graphics]::FromImage($picture)
    $graphics.CopyFromScreen($screen.Location, [Drawing.Point]::Empty, $screen.Size)
    $graphics.Dispose()
    $picture.Save((Join-Path $Out "$Name.png"), [Drawing.Imaging.ImageFormat]::Png)
    $picture
}

# Waits for the button, takes the picture, checks that the window is as light or dark as it should be, and clicks.
function Step-Window([string]$Name, [string]$Label, [IntPtr]$After = [IntPtr]::Zero) {
    $script:hit = $null
    Wait-Until "$Name`: no window with the button '$Label'." {
        $script:hit = [Screens]::Button('Kit Sample', $Label)
        $script:hit -and $script:hit[0] -ne $After
    } 60
    $window, $button = $script:hit
    [void][Screens]::SetForegroundWindow($window)
    Start-Sleep -Milliseconds 700
    $picture = Save-Screen $Name
    $place = [Screens]::Place($window)
    $sum = 0; $count = 0
    for ($x = [Math]::Max($place.Left, 0) + 12; $x -lt [Math]::Min($place.Right, $picture.Width) - 12; $x += 7) {
        for ($y = [Math]::Max($place.Top, 0) + 40; $y -lt [Math]::Min($place.Bottom, $picture.Height) - 12; $y += 7) {
            $sum += $picture.GetPixel($x, $y).GetBrightness(); $count++
        }
    }
    $picture.Dispose()
    $brightness = $sum / $count
    Write-Host ("{0}: '{1}', brightness {2:0.00}" -f $Name, [Screens]::Text($window), $brightness)
    if ($Name.StartsWith('dark')) { Assert-That ($brightness -lt 0.4) "$Name is not dark." }
    else { Assert-That ($brightness -gt 0.7) "$Name is not light." }
    [Screens]::Click($button)
    $window
}

function Compare-Icon([string]$File, [string]$Name) {
    $shown = [Drawing.Icon]::ExtractIcon($File, 0, 256).ToBitmap()
    $shown.Save((Join-Path $Out "$Name.png"), [Drawing.Imaging.ImageFormat]::Png)
    $own = [Drawing.Icon]::ExtractIcon($icon, 0, 256).ToBitmap()
    $different = 0
    foreach ($x in 0..15) {
        foreach ($y in 0..15) {
            $a = $shown.GetPixel($x * 16 + 8, $y * 16 + 8); $b = $own.GetPixel($x * 16 + 8, $y * 16 + 8)
            $off = ([Math]::Abs($a.A - $b.A), [Math]::Abs($a.R - $b.R), [Math]::Abs($a.G - $b.G), [Math]::Abs($a.B - $b.B) | Measure-Object -Maximum).Maximum
            if (($a.A -or $b.A) -and $off -gt 8) { $different++ }
        }
    }
    Write-Host "$Name`: $different of 256 points differ from the app's icon."
    Assert-That ($different -le 5) "$Name is not the app's icon."
}

$before = Get-ItemProperty -LiteralPath $theme -ErrorAction SilentlyContinue
if (-not $before) { New-Item -Path $theme -Force | Out-Null }
try {
    foreach ($mode in 'light', 'dark') {
        foreach ($name in 'AppsUseLightTheme', 'SystemUsesLightTheme') {
            Set-ItemProperty -LiteralPath $theme -Name $name -Type DWord -Value ([int]($mode -eq 'light'))
        }
        # Once with the guard on: that proves the check below can see it in the app.
        $guard = $mode -eq 'light'
        $run = Start-Program $Setup @("/LOG=$(Join-Path $Out "$mode-setup.log")"; if ($guard) { '/REDIRECTIONGUARD' })
        [void](Step-Window "$mode-1-ready" 'Install')
        Start-Sleep -Milliseconds 900
        (Save-Screen "$mode-2-installing").Dispose()
        [void](Step-Window "$mode-3-done" 'Finish')
        Assert-That ($run.WaitForExit(30000)) 'Setup did not end.'
        $running = Join-Path $data 'running.txt'
        Wait-Until 'The sample did not start.' { (Test-Path -LiteralPath $running) -and [IO.File]::ReadAllText($running) -match '^\S+ \d+' }
        Assert-That ((Test-Guarded ([int][IO.File]::ReadAllText($running).Split(' ')[1])) -eq $guard) "The app that the last page started: RedirectionGuard is not $guard."

        $uninstaller = Join-Path $install 'unins000.exe'
        if ($mode -eq 'light') { Compare-Icon $Setup 'icon-setup'; Compare-Icon $uninstaller 'icon-uninstall' }
        $run = Start-Program $uninstaller @("/LOG=$(Join-Path $Out "$mode-uninstall.log")")
        $sure = Step-Window "$mode-4-uninstall" 'Yes'
        [void](Step-Window "$mode-5-data" 'Yes' $sure)
        Start-Sleep -Milliseconds 500
        (Save-Screen "$mode-6-uninstalling").Dispose()
        [void](Step-Window "$mode-7-removed" 'OK')
        Wait-Until 'The program folder was left behind.' { -not (Test-Path -LiteralPath $install) }
        Assert-That (-not (Test-Path -LiteralPath $data)) 'The saved data was left behind.'
    }
} catch {
    (Save-Screen 'failed').Dispose()
    throw
} finally {
    foreach ($name in 'AppsUseLightTheme', 'SystemUsesLightTheme') {
        if ($null -ne $before.$name) { Set-ItemProperty -LiteralPath $theme -Name $name -Value $before.$name }
        else { Remove-ItemProperty -LiteralPath $theme -Name $name -ErrorAction SilentlyContinue }
    }
}

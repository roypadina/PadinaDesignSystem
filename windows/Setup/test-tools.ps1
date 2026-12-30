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

function Quit-App {
    $process = Start-Program $exe '--quit'
    Assert-That ($process.WaitForExit(15000)) '--quit did not return.'
    Assert-That ($process.ExitCode -eq 0) "--quit returned $($process.ExitCode)."
}

function Start-Setup([string]$Build, [string]$LogName, [string[]]$Options = @()) {
    $setup = Join-Path $Out "$Build\$setupName"
    $log = Join-Path $logs "$LogName.log"
    Write-Host "$Build setup, log $log"
    Start-Program $setup (@('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=$log") + $Options)
}

function Wait-Setup($Process) {
    Assert-That ($Process.WaitForExit(90000)) "Setup PID $($Process.Id) timed out."
    Write-Host "Setup PID $($Process.Id) exited with $($Process.ExitCode)."
    $Process.ExitCode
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

Add-Type -Namespace Padina -Name Guard -MemberDefinition @'
[DllImport("kernel32.dll", SetLastError = true)]
public static extern bool GetProcessMitigationPolicy(IntPtr process, int policy, out uint flags, UIntPtr size);
'@

# Windows' RedirectionGuard: with it a program cannot follow a junction that a normal user made.
function Test-Guarded([int]$Id) {
    $flags = [uint32]0
    $read = [Padina.Guard]::GetProcessMitigationPolicy((Get-Process -Id $Id).Handle, 16, [ref]$flags, [UIntPtr]::new([uint32]4))
    Assert-That $read "Cannot read the guard of process $Id."
    ($flags -band 1) -eq 1
}

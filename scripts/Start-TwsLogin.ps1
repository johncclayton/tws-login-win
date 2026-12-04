<#
.SYNOPSIS
    Starts TWS and logs it in with tws-login-win, writing everything to a log file. This is what the scheduled task
    from Install-TwsLoginTask.ps1 runs.
.DESCRIPTION
    Starts tws.exe (or tws1.exe) from -TwsDir, then runs

        tws-login-win login <Credentials> --mode <Mode> --pid <that TWS>

    and appends every line to -LogPath, so a run that nobody watches still leaves its ABORT line behind.

    Works beside TWS instances started by hand. Before starting TWS it sorts every running TWS by mode: started by
    this script for paper or live (it remembers which), else logged in, where TWS's main window says
    "Simulated Trading" for paper and not for live.
      - A TWS of -Mode is running: does nothing (exit 0). Logging the same account in twice would answer TWS's
        "Existing session detected" with Continue Login, disconnecting the session already there.
      - Only TWS of the other mode: starts a -Mode TWS beside them.
      - A TWS whose mode cannot be known yet (starting, at its Login window, restarting): waits up to 2 minutes for
        it to log in, then gives up (exit 1) rather than guess.
    Refuses to start when not on an
    interactive desktop, i.e. from a task set to "Run whether user is logged on or not": TWS's Login window is never
    visible there, so the login would only wait for it until it timed out.

    Exit code: 0 logged in, or a TWS of -Mode was already running; otherwise tws-login-win's, or 1.
.EXAMPLE
    .\Start-TwsLogin.ps1 -Mode paper -TwsDir C:\Jts\1051 -ToolPath C:\Tools\tws-login-win.exe
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidateSet('paper', 'live')] [string] $Mode,
    [Parameter(Mandatory)] [string] $TwsDir,
    [Parameter(Mandatory)] [string] $ToolPath,
    # paper, live, op://vault/item or the path of an IBC-style ini file, as for tws-login-win login.
    [string] $Credentials = $Mode,
    [string] $LogPath = (Join-Path $env:LOCALAPPDATA "tws-login-win\$Mode.log")
)
$ErrorActionPreference = 'Stop'

$stateDir = Join-Path $env:LOCALAPPDATA 'tws-login-win'
# The TWS this script started for this mode: "<process id> <start time, UTC ticks>".
$stateFile = Join-Path $stateDir "$Mode.tws"
New-Item -ItemType Directory -Force -Path $stateDir, (Split-Path $LogPath -Parent) | Out-Null

# Keep the log from growing forever: one older generation is kept.
if ((Test-Path -LiteralPath $LogPath) -and (Get-Item -LiteralPath $LogPath).Length -gt 1MB) {
    Move-Item -LiteralPath $LogPath -Destination "$LogPath.old" -Force
}

function Write-RunLog([string] $Line) {
    Add-Content -LiteralPath $LogPath -Value $Line -Encoding UTF8
}

function Write-Note([string] $Message) {
    Write-RunLog "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss.fff')] Start-TwsLogin: $Message"
}

function Get-StartedTws([string] $ForMode) {
    # The TWS a run for $ForMode started, if it is still running (same id and start time), else $null.
    $file = Join-Path $stateDir "$ForMode.tws"
    if (-not (Test-Path -LiteralPath $file)) { return $null }
    $id, $ticks = (Get-Content -LiteralPath $file -Raw).Trim() -split ' '
    $process = Get-Process -Id $id -ErrorAction SilentlyContinue
    if ($process -and $process.StartTime.ToUniversalTime().Ticks -eq [long] $ticks) { return $process }
    return $null
}

# Visible top-level window titles of one process, to tell a logged-in TWS's mode from its main window.
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class TwsLoginWindowTitles
{
    delegate bool EnumWindowsProc(IntPtr window, IntPtr param);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc callback, IntPtr param);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int max);

    public static string[] Of(int processId)
    {
        var titles = new List<string>();
        EnumWindows((window, param) =>
        {
            uint owner;
            GetWindowThreadProcessId(window, out owner);
            if ((int)owner == processId && IsWindowVisible(window))
            {
                var text = new StringBuilder(512);
                GetWindowText(window, text, text.Capacity);
                titles.Add(text.ToString());
            }
            return true;
        }, IntPtr.Zero);
        return titles.ToArray();
    }
}
'@

function Get-TwsMode([Diagnostics.Process] $Process) {
    # paper or live, and how that is known; Mode $null while it cannot be known (TWS starting, or at its Login window).
    # Window titles are not logged: TWS puts the account number in its main window's title.
    foreach ($candidate in 'paper', 'live') {
        $started = Get-StartedTws $candidate
        if ($started -and $started.Id -eq $Process.Id) {
            return @{ Mode = $candidate; How = "started by the $candidate task" }
        }
    }
    $titles = [TwsLoginWindowTitles]::Of($Process.Id)
    if ($titles -like '*Interactive Brokers*') {
        if ($titles -like '*Simulated Trading*') { return @{ Mode = 'paper'; How = 'logged in: its main window says Simulated Trading' } }
        return @{ Mode = 'live'; How = 'logged in: its main window does not say Simulated Trading' }
    }
    return @{ Mode = $null; How = 'not logged in, so its mode is unknown' }
}

function Get-RunningTws {
    # Every running TWS, with its mode. Named tws.exe or tws1.exe (or tws<digits>.exe), as tws-login-win counts them.
    @(Get-Process | Where-Object { $_.ProcessName -match '^tws\d*$' } | ForEach-Object {
        $mode = Get-TwsMode $_
        [pscustomobject]@{ Process = $_; Mode = $mode.Mode; How = $mode.How }
    })
}

function Format-Tws($Tws) { "pid $($Tws.Process.Id) (started $($Tws.Process.StartTime), $($Tws.How))" }

try {
    Write-Note "---- $Mode login as $([Security.Principal.WindowsIdentity]::GetCurrent().Name)"

    $session = [Diagnostics.Process]::GetCurrentProcess().SessionId
    if ($session -eq 0 -or -not [Environment]::UserInteractive) {
        Write-Note ("ABORT: not on an interactive desktop (session $session): TWS's Login window would not be visible. " +
            "Set the task to 'Run only when user is logged on', or reinstall it with Install-TwsLoginTask.ps1.")
        exit 1
    }

    # TWS started by hand count as much as those started by a task. Logging in an account that a running TWS already
    # has would answer "Existing session detected" with Continue Login, disconnecting that session. So: a TWS of this
    # mode means nothing to do; one whose mode cannot be known yet (starting, at its Login window, or restarting) is
    # given $unknownPatience to log in, and then this run gives up rather than guess.
    $unknownPatience = [TimeSpan]::FromMinutes(2)
    $deadline = (Get-Date) + $unknownPatience
    $waitNoted = $false
    while ($true) {
        $running = Get-RunningTws
        $same = @($running | Where-Object { $_.Mode -eq $Mode })
        if ($same.Count) {
            Write-Note "a $Mode TWS is already running, $(Format-Tws $same[0]): nothing to do."
            exit 0
        }
        $unknown = @($running | Where-Object { -not $_.Mode })
        if (-not $unknown.Count) { break }
        if ((Get-Date) -ge $deadline) {
            Write-Note ("ABORT: TWS $(($unknown | ForEach-Object { Format-Tws $_ }) -join ', ') did not log in within " +
                "$($unknownPatience.TotalMinutes) minutes. It may be about to log in to this account, so no $Mode TWS was " +
                "started. Log it in or close it, then run the task again.")
            exit 1
        }
        if (-not $waitNoted) {
            Write-Note "waiting up to $($unknownPatience.TotalMinutes) minutes for TWS $(($unknown | ForEach-Object { Format-Tws $_ }) -join ', ') to log in, to learn its mode."
            $waitNoted = $true
        }
        Start-Sleep -Seconds 5
    }
    foreach ($other in $running) { Write-Note "a $($other.Mode) TWS is running, $(Format-Tws $other): starting a $Mode TWS beside it." }

    $exe = 'tws.exe', 'tws1.exe' | ForEach-Object { Join-Path $TwsDir $_ } |
        Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $exe) {
        Write-Note "ABORT: neither tws.exe nor tws1.exe in $TwsDir."
        exit 1
    }
    if (-not (Test-Path -LiteralPath $ToolPath)) {
        Write-Note "ABORT: $ToolPath not found."
        exit 1
    }

    $tws = Start-Process -FilePath $exe -WorkingDirectory $TwsDir -PassThru
    Set-Content -LiteralPath $stateFile -Value "$($tws.Id) $($tws.StartTime.ToUniversalTime().Ticks)"
    Write-Note "started $exe, pid $($tws.Id)"

    # tws-login-win writes UTF-8 when redirected. Its stderr lines must not stop this script, hence Continue.
    [Console]::OutputEncoding = [Text.Encoding]::UTF8
    $ErrorActionPreference = 'Continue'
    & $ToolPath login $Credentials --mode $Mode --pid $tws.Id 2>&1 | ForEach-Object { Write-RunLog "$_" }
    $code = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'

    Write-Note "tws-login-win exited $code"
    exit $code
}
catch {
    Write-Note "ABORT: $($_.Exception.Message)"
    exit 1
}

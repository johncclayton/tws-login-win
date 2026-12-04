<#
.SYNOPSIS
    Registers a scheduled task that starts TWS and logs it in, as the current Windows user and only while that user
    is logged on.
.DESCRIPTION
    The task runs Start-TwsLogin.ps1 (which must sit beside this script) on the triggers given: -At on -DaysOfWeek,
    and/or -AtLogOn (one minute after this user logs on).

    The task works beside TWS instances you start by hand. Before starting TWS, a run sorts every running TWS by
    mode: started by this task for paper or live (it remembers which), or else logged in, where TWS's main window
    says "Simulated Trading" for paper and not for live. Then:
      - a TWS of the task's mode is running (yours or the task's): it does nothing, logs why, and exits 0. Logging
        the same account in twice would answer TWS's "Existing session detected" with Continue Login, disconnecting
        the session already there;
      - only TWS of the other mode are running: it starts its own TWS beside them;
      - a TWS is running whose mode cannot be known yet, because it is starting, restarting or at its Login window:
        it waits up to 2 minutes for that TWS to log in, then gives up (exit 1) rather than guess.

    The task is always set to "Run only when user is logged on", as you. TWS shows its Login window on your desktop,
    and tws-login-win can only log in a window it can see. A task set to "Run whether user is logged on or not" runs
    on a hidden desktop instead, where the login waits five minutes for a window that never shows. A locked screen
    is fine: the login sends no keystrokes or clicks.

    Before registering, this checks what a run needs: TWS in -TwsDir, tws-login-win.exe, the Java Access Bridge
    enabled for you, and the credentials (the 1Password item variable, or the ini file).

    Each run appends to -LogPath. Look there first when a run did not log in.

    Run it as the Windows user who uses TWS, from a normal (not "Run as administrator") PowerShell: the task is
    registered for whoever runs this script. Windows PowerShell 5.1 and PowerShell 7 both work.

    For all of this, including the examples: Get-Help .\Install-TwsLoginTask.ps1 -Full

.PARAMETER Mode
    paper or live: which kind of account the task logs in. Passed to tws-login-win as --mode, so a run stops before
    sending anything if the credentials turn out to be for the other mode. Required.

.PARAMETER TwsDir
    The TWS install folder: the one holding tws.exe or tws1.exe (tws.exe is used if both are there). Each TWS version
    installs into its own folder, so after a TWS upgrade, reinstall the task with the new folder and -Force.
    Default: C:\Jts\1051.

.PARAMETER Credentials
    Where the user name and password come from, exactly as tws-login-win login takes them:
      paper            the 1Password item named in the TWS_LOGIN_PAPER_1PASSWORD_ITEM environment variable
      live             the 1Password item named in the TWS_LOGIN_LIVE_1PASSWORD_ITEM environment variable
      op://vault/item  that 1Password item (vault and item by name or by ID)
      C:\path\x.ini    an IBC-style ini file (IbLoginId, IbPassword, TradingMode)
    paper and live must match -Mode. The environment variable must be set for your user (or the machine), not only
    in the current window, because the task does not see this window's variables. A relative ini path is made
    absolute. Default: the value of -Mode.

.PARAMETER ToolPath
    tws-login-win.exe to run. Default: the one beside this script (as in a release download), otherwise the first on
    PATH. Use the self-contained tws-login-win.exe, or tws-login-win-net10.exe if the .NET 10 runtime is installed.

.PARAMETER At
    Time of day to start TWS, e.g. 08:00 or 17:45, in this PC's local time zone. Only the time is used. Repeats on
    -DaysOfWeek. Give -At, -AtLogOn, or both.

.PARAMETER DaysOfWeek
    The days -At applies to: one or more of Monday, Tuesday, Wednesday, Thursday, Friday, Saturday, Sunday,
    separated by commas. Default: Monday to Friday. Ignored without -At.

.PARAMETER AtLogOn
    Also start TWS one minute after you log on to Windows. A run does nothing while a TWS of this mode is running,
    so -At and -AtLogOn together never start two copies.

.PARAMETER WakeToRun
    Wake the PC from sleep for the -At start. Without it, a PC asleep at that time runs the task when it next wakes
    (if you are logged on). Hibernate and shut-down PCs are not woken. Windows must allow wake timers (Power Options:
    Sleep, Allow wake timers).

.PARAMETER TaskName
    The task's name, inside the \tws-login-win\ folder of Task Scheduler. Default: "paper login" or "live login".
    Give each task a different name to have more than one per mode, e.g. two TWS versions.

.PARAMETER LogPath
    The file each run appends to: when TWS started, every line tws-login-win wrote, and its exit code. Over 1 MB it
    is renamed to <name>.old and a new one is begun. Default: %LOCALAPPDATA%\tws-login-win\<mode>.log.

.PARAMETER Force
    Replace an existing task of the same name. Use it to change any setting: run this script again with every
    parameter as you want it now (settings are not merged with the old task).

.PARAMETER WhatIf
    Do every check and show the task that would be registered, but register nothing.

.EXAMPLE
    .\Install-TwsLoginTask.ps1 -Mode paper -At 08:00

    The smallest useful setup: on weekdays at 08:00, start C:\Jts\1051's TWS and log the paper account in from the
    1Password item named in TWS_LOGIN_PAPER_1PASSWORD_ITEM.

.EXAMPLE
    .\Install-TwsLoginTask.ps1 -Mode paper -TwsDir C:\Jts\1051 -At 08:00 -AtLogOn

    As above, and also one minute after you log on, so TWS is running whenever you are logged on. If 08:00 comes
    while the TWS started at logon is still running, that run does nothing.

.EXAMPLE
    .\Install-TwsLoginTask.ps1 -Mode paper -AtLogOn

    Only at logon: no fixed time. Suits a PC that is switched on each morning.

.EXAMPLE
    [Environment]::SetEnvironmentVariable('TWS_LOGIN_LIVE_1PASSWORD_ITEM', 'op://Brokerage/TWS Live', 'User')
    [Environment]::SetEnvironmentVariable('OP_SERVICE_ACCOUNT_TOKEN', '<token>', 'User')
    .\Install-TwsLoginTask.ps1 -Mode live -At 07:30 -WakeToRun

    Fully unattended live login: the 1Password item holds the user name, password and the Mobile Authenticator
    one-time password field, and a 1Password service account lets op read it while 1Password is locked. Wakes the
    PC at 07:30 on weekdays if it is asleep. Read docs\security-model.md before storing both factors this way.

.EXAMPLE
    .\Install-TwsLoginTask.ps1 -Mode live -TwsDir C:\Jts\1051 -Credentials C:\Jts\config.ini -ToolPath C:\Jts\tws-login-win.exe -At 07:30

    Live login from an IBC-style ini file, with the tool kept in C:\Jts. An ini file holds no second factor: TWS
    waits on its code screen until someone enters the code or approves the login on their phone. Restrict the ini
    file to your user (docs\security-model.md, "Ini files").

.EXAMPLE
    .\Install-TwsLoginTask.ps1 -Mode paper -Credentials 'op://Brokerage/TWS Paper 2' -TaskName 'paper login (second account)' -LogPath "$env:LOCALAPPDATA\tws-login-win\paper2.log" -At 08:10

    A second paper account from a named 1Password item, as its own task with its own log. It cannot run beside the
    first paper account: a run does nothing while any paper TWS is running, so use it at times when the first is
    closed.

.EXAMPLE
    .\Install-TwsLoginTask.ps1 -Mode paper -At 08:00
    .\Install-TwsLoginTask.ps1 -Mode live  -At 08:05

    Paper and live side by side: two tasks, two TWS processes, two logs (paper.log and live.log). Each login is tied
    to its own TWS, so the times may be the same; a few minutes apart just keeps them easier to follow.

.EXAMPLE
    .\Install-TwsLoginTask.ps1 -Mode paper -At 06:45 -DaysOfWeek Monday,Wednesday,Friday

    Only on some days. For every day of the week:
    -DaysOfWeek Monday,Tuesday,Wednesday,Thursday,Friday,Saturday,Sunday

.EXAMPLE
    .\Install-TwsLoginTask.ps1 -Mode paper -TwsDir C:\Jts\1052 -At 08:00 -AtLogOn -Force

    After upgrading TWS to a version in a new folder: replaces the existing "paper login" task with one pointing at
    C:\Jts\1052. -Force replaces the whole task, so give every parameter you want, not only the changed one.

.EXAMPLE
    .\Install-TwsLoginTask.ps1 -Mode live -At 07:30 -WhatIf

    Checks everything and shows what would be registered, without registering it.

.EXAMPLE
    Start-ScheduledTask -TaskPath '\tws-login-win\' -TaskName 'paper login'
    Get-Content "$env:LOCALAPPDATA\tws-login-win\paper.log" -Tail 20 -Wait

    Runs the task now, exactly as at 08:00, and follows its log (Ctrl+C to stop following). A good test right after
    installing. Close that mode's TWS first, or the run finds it running and does nothing (it logs that). TWS of
    the other mode can stay open.

.EXAMPLE
    Get-ScheduledTask -TaskPath '\tws-login-win\' | Get-ScheduledTaskInfo | Format-Table TaskName, LastRunTime, LastTaskResult, NextRunTime

    When each task last ran, with what exit code (0 logged in or already running, 1 aborted: see the log), and when
    it runs next.

.EXAMPLE
    (Get-ScheduledTask -TaskPath '\tws-login-win\' -TaskName 'paper login').Principal | Format-List UserId, LogonType

    Confirms the task runs as you, only while you are logged on: LogonType is Interactive. A task made by hand with
    "Run whether user is logged on or not" shows Password or S4U instead, and cannot log TWS in.

.EXAMPLE
    Unregister-ScheduledTask -TaskPath '\tws-login-win\' -TaskName 'paper login' -Confirm:$false

    Removes the task. Its log and %LOCALAPPDATA%\tws-login-win stay until you delete them.

.NOTES
    Before installing (the script checks each, and stops with the fix if one is missing):
      - TWS installed, English user interface, in -TwsDir.
      - The Java Access Bridge on for your user: <TwsDir>\jre\bin\jabswitch -enable, then restart TWS.
      - The credentials: the 1Password item variable set for your user, or the ini file present.
      - tws-login-win login working when you run it by hand. Get that right first; the task adds nothing to it.

    If PowerShell refuses to run the script ("running scripts is disabled", or "not digitally signed" for a
    downloaded copy), either unblock the download once, after checking it against SHA256SUMS:
        Unblock-File .\Install-TwsLoginTask.ps1, .\Start-TwsLogin.ps1
    or run it as:
        powershell -ExecutionPolicy Bypass -File .\Install-TwsLoginTask.ps1 -Mode paper -At 08:00
    The task itself starts Start-TwsLogin.ps1 with -ExecutionPolicy Bypass, so it does not depend on this.

    What it creates:
      - A task \tws-login-win\<TaskName> in Task Scheduler (taskschd.msc), running
        powershell.exe -File Start-TwsLogin.ps1 ... from beside this script. Keep both scripts where they are: moving
        or deleting them breaks the task; reinstall with -Force after a move.
      - When it runs: -LogPath, and %LOCALAPPDATA%\tws-login-win\<mode>.tws, holding the process id and start time of
        the TWS it started, so a later run can tell that TWS is still running.

    When it runs:
      - Logged on, screen unlocked or locked: runs. The Login window is filled in through the Java Access Bridge, with
        no keystrokes or clicks, so a locked screen does not matter.
      - Logged off: does not run. A missed -At start runs as soon as Task Scheduler can, e.g. at your next logon.
      - Asleep: runs on waking, or at -At with -WakeToRun.
      - On battery: runs.
      - A run is stopped after 20 minutes; a login takes at most about 8. TWS keeps running after the task ends.

    Troubleshooting: the log's last lines say what happened.
      - "ABORT: not on an interactive desktop": the task was changed to "Run whether user is logged on or not".
        Reinstall with this script and -Force.
      - "ABORT: no ready TWS Login form within 300s": TWS did not show its Login window. Did TWS start? Is something
        else showing first, such as an update prompt?
      - "the Java Access Bridge is off": run jabswitch -enable as above and restart TWS.
      - "op item get ... failed", or a long wait before it: 1Password was locked. Use a service account token
        (OP_SERVICE_ACCOUNT_TOKEN) or keep 1Password unlocked.
      - "a paper TWS is already running ...: nothing to do": a TWS of this mode is open, started by the task or by
        you; the line says which, and how its mode was told. Close it if the task should start TWS.
      - "ABORT: TWS pid ... did not log in within 2 minutes": a TWS sat at its Login window (or was still starting),
        so its mode was unknown, and the task did not risk logging an account in twice. Log that TWS in, or close it.
      - No log at all: the task did not start. In taskschd.msc, check the task's History tab and Last Run Result.
      - Any other "ABORT:" line: see the Troubleshooting table in the README.
.LINK
    https://github.com/johncclayton/tws-login-win#running-from-task-scheduler
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)] [ValidateSet('paper', 'live')] [string] $Mode,
    [string] $TwsDir = 'C:\Jts\1051',
    [string] $Credentials,
    [string] $ToolPath,
    [datetime] $At,
    [DayOfWeek[]] $DaysOfWeek = @('Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday'),
    [switch] $AtLogOn,
    [switch] $WakeToRun,
    [string] $TaskName = "$Mode login",
    [string] $LogPath = (Join-Path $env:LOCALAPPDATA "tws-login-win\$Mode.log"),
    [switch] $Force
)
$ErrorActionPreference = 'Stop'
$taskPath = '\tws-login-win\'

function Get-FullPath([string] $Path) { (Resolve-Path -LiteralPath $Path).ProviderPath }

# --- What a run needs: checked now rather than at 08:00 with nobody watching.

if (-not $PSBoundParameters.ContainsKey('At') -and -not $AtLogOn) {
    throw 'Give at least one trigger: -At <time> and/or -AtLogOn.'
}

$runner = Join-Path $PSScriptRoot 'Start-TwsLogin.ps1'
if (-not (Test-Path -LiteralPath $runner)) { throw "Start-TwsLogin.ps1 must sit beside this script: $runner not found." }

if (-not (Test-Path -LiteralPath $TwsDir -PathType Container)) { throw "TWS folder $TwsDir not found." }
$TwsDir = Get-FullPath $TwsDir
if (-not ('tws.exe', 'tws1.exe' | Where-Object { Test-Path -LiteralPath (Join-Path $TwsDir $_) })) {
    throw "Neither tws.exe nor tws1.exe in ${TwsDir}: give -TwsDir the TWS install folder, e.g. C:\Jts\1051."
}

if (-not $ToolPath) {
    $beside = Join-Path $PSScriptRoot 'tws-login-win.exe'
    $onPath = Get-Command tws-login-win.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    $ToolPath = if (Test-Path -LiteralPath $beside) { $beside } elseif ($onPath) { $onPath.Source }
    if (-not $ToolPath) { throw 'tws-login-win.exe is neither beside this script nor on PATH: give -ToolPath.' }
}
if (-not (Test-Path -LiteralPath $ToolPath -PathType Leaf)) { throw "-ToolPath $ToolPath not found." }
$ToolPath = Get-FullPath $ToolPath

if (-not (Test-Path -LiteralPath (Join-Path $env:USERPROFILE '.accessibility.properties'))) {
    throw ("The Java Access Bridge is off for ${env:USERNAME}: run '$TwsDir\jre\bin\jabswitch -enable' once, " +
        'then restart TWS if it is running.')
}

if (-not $Credentials) { $Credentials = $Mode }
$usesOnePassword = $true
if ($Credentials -in 'paper', 'live') {
    if ($Credentials -ne $Mode) { throw "-Credentials $Credentials does not match -Mode $Mode." }
    $variable = "TWS_LOGIN_$($Mode.ToUpperInvariant())_1PASSWORD_ITEM"
    if (-not ([Environment]::GetEnvironmentVariable($variable, 'User') -or
              [Environment]::GetEnvironmentVariable($variable, 'Machine'))) {
        throw ("$variable is not set for your user, so the task would not see it: " +
            "[Environment]::SetEnvironmentVariable('$variable', 'op://<vault>/<item>', 'User')")
    }
}
elseif ($Credentials -notlike 'op://*') {
    if (-not (Test-Path -LiteralPath $Credentials -PathType Leaf)) { throw "Ini file $Credentials not found." }
    $Credentials = Get-FullPath $Credentials
    $usesOnePassword = $false
}
if ($usesOnePassword -and -not [Environment]::GetEnvironmentVariable('OP_SERVICE_ACCOUNT_TOKEN', 'User')) {
    Write-Warning ('OP_SERVICE_ACCOUNT_TOKEN is not set for your user: op will use your own 1Password sign-in, and if ' +
        '1Password is locked when the task runs, the login stops. See docs/security-model.md before adding a token.')
}
if ($Mode -eq 'live' -and -not $usesOnePassword) {
    Write-Warning 'A live login from an ini file needs someone to enter or approve the second factor when the task runs.'
}

foreach ($value in $TwsDir, $ToolPath, $Credentials, $LogPath, $runner) {
    if ($value.Contains('"')) { throw "Paths may not contain a double quote: $value" }
}

$existing = Get-ScheduledTask -TaskPath $taskPath -TaskName $TaskName -ErrorAction SilentlyContinue
if ($existing -and -not $Force) { throw "Task $taskPath$TaskName exists: pass -Force to replace it." }

# --- The task.

$user = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$arguments = @(
    '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-WindowStyle', 'Hidden',
    '-File', "`"$runner`"",
    '-Mode', $Mode,
    '-TwsDir', "`"$TwsDir`"",
    '-ToolPath', "`"$ToolPath`"",
    '-Credentials', "`"$Credentials`"",
    '-LogPath', "`"$LogPath`""
) -join ' '
$action = New-ScheduledTaskAction -Execute $powershell -Argument $arguments -WorkingDirectory $TwsDir

$triggers = @()
if ($PSBoundParameters.ContainsKey('At')) {
    $triggers += New-ScheduledTaskTrigger -Weekly -DaysOfWeek $DaysOfWeek -At $At
}
if ($AtLogOn) {
    $logOn = New-ScheduledTaskTrigger -AtLogOn -User $user
    $logOn.Delay = 'PT1M' # let the desktop settle first
    $triggers += $logOn
}

# Interactive: runs in your logged-on session, on your desktop, and only while you are logged on. No password stored.
$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited

# A login takes at most about 8 minutes (300 s for the Login window, 180 s after Log In); TWS keeps running after the
# task ends. StartWhenAvailable: a start missed while the PC was off or you were logged off runs at the next chance.
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable `
    -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Minutes 20) -WakeToRun:$WakeToRun

$description = "Starts TWS from $TwsDir and logs it in ($Mode) with tws-login-win. Log: $LogPath"

if ($PSCmdlet.ShouldProcess("$taskPath$TaskName", "register for $user")) {
    Register-ScheduledTask -TaskPath $taskPath -TaskName $TaskName -Action $action -Trigger $triggers `
        -Principal $principal -Settings $settings -Description $description -Force:$Force | Out-Null

    Write-Host "Registered $taskPath$TaskName for $user (runs only while you are logged on)."
    Write-Host "  TWS:         $TwsDir"
    Write-Host "  tool:        $ToolPath"
    Write-Host "  credentials: $Credentials (--mode $Mode)"
    if ($PSBoundParameters.ContainsKey('At')) { Write-Host "  at:          $($At.ToString('HH:mm')) on $($DaysOfWeek -join ', ')" }
    if ($AtLogOn) { Write-Host '  at logon:    one minute after you log on' }
    if ($WakeToRun) { Write-Host '  wakes the PC from sleep for -At' }
    Write-Host "  log:         $LogPath"
    Write-Host ''
    Write-Host "Try it now:    Start-ScheduledTask -TaskPath '$taskPath' -TaskName '$TaskName'"
    Write-Host "Remove it:     Unregister-ScheduledTask -TaskPath '$taskPath' -TaskName '$TaskName'"
}

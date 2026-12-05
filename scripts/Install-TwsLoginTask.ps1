<#
.SYNOPSIS
    Registers a scheduled task that starts TWS and logs it in, as the current Windows user and only while that user
    is logged on. With -Remove, removes such a task again.
.DESCRIPTION
    The task runs "tws-login-win.exe start" on the triggers given: -At on -DaysOfWeek, and/or -AtLogOn (one minute
    after this user logs on). The task holds no logic of its own; tws-login-win decides what each run does:
      - the account's API port (-Port) answers: the account is logged in already, by this task or by hand, so the
        run does nothing. Logging the same account in twice would answer TWS's "Existing session detected" with
        Continue Login, disconnecting the session already there;
      - a TWS of this mode is logged in but its port is silent (API socket off, or another port): the run refuses
        rather than log the account in a second time;
      - one TWS Login window is showing (you started TWS and left it at the Login window): the run logs that one in;
      - no Login window: the run starts TWS from -TwsDir, as its own shortcut does, and logs it in;
      - another start for the same port is under way (the overlay, or this task's other trigger): the run waits for it.
    So the task works beside TWS instances you start by hand, and beside TWS of the other mode.

    The task is always set to "Run only when user is logged on", as you. TWS shows its Login window on your desktop,
    and tws-login-win can only log in a window it can see. A task set to "Run whether user is logged on or not" runs
    on a hidden desktop instead, where nothing can be logged in (tws-login-win now says so at once). A locked screen
    is fine: the login sends no keystrokes or clicks.

    Before registering, this runs "tws-login-win check" with the environment the task will have, and stops with
    every problem it reports: not on your desktop, the Java Access Bridge not enabled for you, no TWS in -TwsDir,
    the credentials (the 1Password item variable, op on PATH, the ini file).

    Each run appends to -LogPath. Its last line says how the run ended; look there first.

    Run it as the Windows user who uses TWS, from a normal (not "Run as administrator") PowerShell: the task is
    registered for whoever runs this script. Windows PowerShell 5.1 and PowerShell 7 both work. Windows 10 1809 or
    later (the task runs the tool through conhost.exe --headless, so no window shows).

    -Remove takes a task away again: .\Install-TwsLoginTask.ps1 -Remove -Mode paper

    For all of this, including the examples: Get-Help .\Install-TwsLoginTask.ps1 -Full

.PARAMETER Mode
    paper or live: which kind of account the task logs in. Passed to tws-login-win as --mode, so a run stops before
    sending anything if the credentials turn out to be for the other mode. Required, except with -Remove and
    -TaskName.

.PARAMETER TwsDir
    TWS's version folder: the one holding tws1.exe or tws.exe (tws1.exe is used if both are there). TWS is started
    from it as its desktop shortcut does, with its settings kept in that folder. Each TWS version installs into its
    own folder, so after a TWS upgrade, reinstall the task with the new folder and -Force. Default: C:\Jts\1051.

.PARAMETER Credentials
    Where the user name and password come from, as tws-login-win takes them:
      paper            the 1Password item named in the TWS_LOGIN_PAPER_1PASSWORD_ITEM environment variable
      live             the 1Password item named in the TWS_LOGIN_LIVE_1PASSWORD_ITEM environment variable
      op://vault/item  that 1Password item (vault and item by name or by ID)
      C:\path\x.ini    an IBC-style ini file (IbLoginId, IbPassword, TradingMode)
    paper and live must match -Mode. The environment variable must be set for your user (or the machine), not only
    in the current window, because the task does not see this window's variables. A relative ini path is made
    absolute. Default: the value of -Mode.

.PARAMETER Port
    The account's API port, as set in TWS (File > Global Configuration > API > Settings, "Socket port"). A port that
    answers is how a run knows the account is logged in already, so it must be this account's, and "Enable ActiveX
    and Socket Clients" must be ticked there. Default: TWS's own, 7497 for paper and 7496 for live.

.PARAMETER WaitApi
    After logging in, wait up to this many seconds for the API port to answer, so the log says whether programs can
    connect. Without it, a run ends once TWS's main window shows.

.PARAMETER ToolPath
    tws-login-win.exe to run. Default: the one beside this script (as in a release download), otherwise the first on
    PATH. Use the self-contained tws-login-win.exe, or tws-login-win-net10.exe if the .NET 10 runtime is installed.
    The task runs it from where it is: after moving it, reinstall with -Force.

.PARAMETER At
    Time of day to start TWS, e.g. 08:00 or 17:45, in this PC's local time zone. Only the time is used. Repeats on
    -DaysOfWeek. Give -At, -AtLogOn, or both.

.PARAMETER DaysOfWeek
    The days -At applies to: one or more of Monday, Tuesday, Wednesday, Thursday, Friday, Saturday, Sunday,
    separated by commas. Default: Monday to Friday. Ignored without -At.

.PARAMETER AtLogOn
    Also start TWS one minute after you log on to Windows. A run does nothing while the account is logged in, so -At
    and -AtLogOn together never start two copies.

.PARAMETER WakeToRun
    Wake the PC from sleep for the -At start. Without it, a PC asleep at that time runs the task when it next wakes
    (if you are logged on). Hibernate and shut-down PCs are not woken. Windows must allow wake timers (Power Options:
    Sleep, Allow wake timers).

.PARAMETER TaskName
    The task's name, inside the \tws-login-win\ folder of Task Scheduler. Default: "paper login" or "live login".
    Give each task a different name to have more than one per mode, e.g. two accounts.

.PARAMETER LogPath
    The file each run appends to: every line tws-login-win wrote, with the date, ending with how the run ended. Over
    1 MB it is renamed to <name>.old and a new one is begun. Default: %LOCALAPPDATA%\tws-login-win\<mode>.log.

.PARAMETER Force
    Replace an existing task of the same name. Use it to change any setting: run this script again with every
    parameter as you want it now (settings are not merged with the old task).

.PARAMETER Remove
    Remove the task instead of registering one: the task named by -TaskName, or "<Mode> login" from -Mode. Nothing
    else is checked or needed. Removes the \tws-login-win\ folder from Task Scheduler too once no task is left in it.
    TWS is not touched: a TWS the task started keeps running, logged in. The log and %LOCALAPPDATA%\tws-login-win stay
    (delete them by hand if you want them gone); with -Remove, -LogPath is ignored. A run under way at that moment is
    left to finish. Removing a task that does not exist is an error. Only tasks of the user running this can be
    removed; others need an administrator, in taskschd.msc.

.PARAMETER WhatIf
    Do every check and show the task that would be registered, but register nothing. With -Remove: show what would
    be removed, and remove nothing.

.EXAMPLE
    .\Install-TwsLoginTask.ps1 -Mode paper -At 08:00

    The smallest useful setup: on weekdays at 08:00, start C:\Jts\1051's TWS and log the paper account in from the
    1Password item named in TWS_LOGIN_PAPER_1PASSWORD_ITEM. Nothing happens on a day the paper account is already
    logged in.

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
    .\Install-TwsLoginTask.ps1 -Mode paper -Credentials 'op://Brokerage/TWS Paper 2' -Port 7498 -TaskName 'paper login (second account)' -LogPath "$env:LOCALAPPDATA\tws-login-win\paper2.log" -At 08:10

    A second paper account from a named 1Password item, as its own task with its own log. Set that account's API
    port to 7498 in its TWS first: the port is how each run tells the accounts apart, so both can run side by side.

.EXAMPLE
    .\Install-TwsLoginTask.ps1 -Mode paper -At 08:00
    .\Install-TwsLoginTask.ps1 -Mode live  -At 08:00

    Paper and live side by side: two tasks, two TWS processes, two logs (paper.log and live.log). The same time is
    fine: two starts never take the same Login window.

.EXAMPLE
    .\Install-TwsLoginTask.ps1 -Mode live -At 07:30 -WaitApi 120

    Also wait, after the login, until the API port answers (up to two minutes), so the log's last line says whether
    programs can connect: "its API answers on port 7496", or an "api-silent" ABORT naming the setting to check.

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
    installing. With the paper account logged in already, the log says so and nothing is started.

.EXAMPLE
    Get-ScheduledTask -TaskPath '\tws-login-win\' | Get-ScheduledTaskInfo | Format-Table TaskName, LastRunTime, NextRunTime
    Get-Content "$env:LOCALAPPDATA\tws-login-win\paper.log" -Tail 1

    When each task last ran and runs next, and how the paper task's last run ended. Task Scheduler's Last Run Result
    is conhost's, always 0; the log's last line is the run's own result: a sentence for "logged in" or "logged in
    already", "ABORT: <reason>" otherwise.

.EXAMPLE
    (Get-ScheduledTask -TaskPath '\tws-login-win\' -TaskName 'paper login').Principal | Format-List UserId, LogonType

    Confirms the task runs as you, only while you are logged on: LogonType is Interactive. A task made by hand with
    "Run whether user is logged on or not" shows Password or S4U instead, and cannot log TWS in.

.EXAMPLE
    .\Install-TwsLoginTask.ps1 -Remove -Mode paper

    Removes the "paper login" task. TWS keeps running if it is, and the log stays in %LOCALAPPDATA%\tws-login-win.
    To stop starting TWS for a while without losing the settings, disable the task instead:
        Disable-ScheduledTask -TaskPath '\tws-login-win\' -TaskName 'paper login'
    and Enable-ScheduledTask to turn it back on.

.EXAMPLE
    .\Install-TwsLoginTask.ps1 -Remove -TaskName 'paper login (second account)'

    Removes a task registered with its own -TaskName. To see the names: Get-ScheduledTask -TaskPath '\tws-login-win\'

.EXAMPLE
    Get-ScheduledTask -TaskPath '\tws-login-win\' | ForEach-Object { .\Install-TwsLoginTask.ps1 -Remove -TaskName $_.TaskName }
    Remove-Item "$env:LOCALAPPDATA\tws-login-win" -Recurse

    Removes every tws-login-win task and all logs: a complete uninstall of the scheduling. (Close any TWS the tasks
    started yourself, if you want them gone too.)

.NOTES
    Before installing (the script checks each through "tws-login-win check", and stops with the fix if one is
    missing):
      - TWS installed, English user interface, in -TwsDir.
      - The Java Access Bridge on for your user: <TwsDir>\jre\bin\jabswitch -enable, then restart TWS.
      - The credentials: the 1Password item variable set for your user and op on PATH, or the ini file present.
      - In TWS, for the account: API > Settings, "Enable ActiveX and Socket Clients" ticked, on -Port.
      - tws-login-win start working when you run it by hand. Get that right first; the task adds nothing to it.

    If PowerShell refuses to run the script ("running scripts is disabled", or "not digitally signed" for a
    downloaded copy), either unblock the download once, after checking it against SHA256SUMS:
        Unblock-File .\Install-TwsLoginTask.ps1
    or run it as:
        powershell -ExecutionPolicy Bypass -File .\Install-TwsLoginTask.ps1 -Mode paper -At 08:00
    The task itself runs no script, so it does not depend on this.

    What it creates: a task \tws-login-win\<TaskName> in Task Scheduler (taskschd.msc), running
        conhost.exe --headless "<ToolPath>" start <Credentials> --mode <Mode> --tws-dir "<TwsDir>" --log "<LogPath>"
    and, while a run is under way, a file in %LOCALAPPDATA%\tws-login-win\starts saying which TWS it is logging in.
    Nothing else: no service, no registry setting, no environment variable, no copy of the tool. -Remove takes the
    task (and the empty folder) away; the logs are the only thing left behind.

    When it runs:
      - Logged on, screen unlocked or locked: runs. The Login window is filled in through the Java Access Bridge, with
        no keystrokes or clicks, so a locked screen does not matter.
      - Logged off: does not run. A missed -At start runs as soon as Task Scheduler can, e.g. at your next logon.
      - Asleep: runs on waking, or at -At with -WakeToRun.
      - On battery: runs.
      - A run is stopped after 20 minutes; a login takes at most about 8. TWS keeps running after the task ends.

    Troubleshooting: the log's last line says how the run ended.
      - "... answers (...): the paper account is logged in already; nothing started.": as meant. Close that TWS if
        the task should start one.
      - "ABORT: ... not running on the logged-on user's desktop": the task was changed to "Run whether user is logged
        on or not". Reinstall with this script and -Force.
      - "ABORT: ... is logged in, but port ... does not answer": a TWS of this mode is logged in with its API socket
        off, or on another port than -Port. Tick "Enable ActiveX and Socket Clients", or reinstall with its -Port.
      - "ABORT: ... Login window shows a second-factor screen, not the Login form" or "... Login windows are showing":
        a TWS was left part-way through a login. Finish or close it.
      - "ABORT: no ready TWS Login form within 300s": TWS did not show its Login window. Did TWS start? Is something
        else showing first, such as an update prompt?
      - "the Java Access Bridge is off": run jabswitch -enable as above and restart TWS.
      - "op item get ... failed", or a long wait before it: 1Password was locked. Use a service account token
        (OP_SERVICE_ACCOUNT_TOKEN) or keep 1Password unlocked.
      - No log at all: the task did not start. In taskschd.msc, check the task's History tab.
      - Any other "ABORT:" line: see the Troubleshooting table in the README.
.LINK
    https://github.com/johncclayton/tws-login-win#running-it-from-task-scheduler
#>
[CmdletBinding(SupportsShouldProcess, DefaultParameterSetName = 'Install')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Install')]
    [Parameter(ParameterSetName = 'Remove')]
    [ValidateSet('paper', 'live')] [string] $Mode,
    [Parameter(Mandatory, ParameterSetName = 'Remove')] [switch] $Remove,
    [string] $TwsDir = 'C:\Jts\1051',
    [string] $Credentials,
    [ValidateRange(1, 65535)] [int] $Port,
    [ValidateRange(1, 3600)] [int] $WaitApi,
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

if ($Remove) {
    if (-not $Mode -and -not $PSBoundParameters.ContainsKey('TaskName')) {
        throw 'Say which task to remove: -Mode paper, -Mode live, or -TaskName <name>.'
    }
    $task = Get-ScheduledTask -TaskPath $taskPath -TaskName $TaskName -ErrorAction SilentlyContinue
    if (-not $task) {
        $names = @(Get-ScheduledTask -TaskPath $taskPath -ErrorAction SilentlyContinue | ForEach-Object { "'$($_.TaskName)'" })
        throw ("There is no task $taskPath$TaskName to remove. " +
            $(if ($names) { "Tasks there: $($names -join ', ')." } else { 'There are no tws-login-win tasks.' }))
    }
    if ($PSCmdlet.ShouldProcess("$taskPath$TaskName", 'remove')) {
        Unregister-ScheduledTask -TaskPath $taskPath -TaskName $TaskName -Confirm:$false
        Write-Host "Removed $taskPath$TaskName. TWS, if running, keeps running; logs stay in $(Join-Path $env:LOCALAPPDATA 'tws-login-win')."
        # Unregister-ScheduledTask leaves the folder; take it away once it holds nothing.
        if (-not (Get-ScheduledTask -TaskPath $taskPath -ErrorAction SilentlyContinue)) {
            try {
                $service = New-Object -ComObject Schedule.Service
                $service.Connect()
                $service.GetFolder('\').DeleteFolder($taskPath.Trim('\'), 0)
            } catch {
                Write-Warning "The empty Task Scheduler folder $taskPath could not be removed: $($_.Exception.Message)"
            }
        }
    }
    return
}

if (-not $PSBoundParameters.ContainsKey('At') -and -not $AtLogOn) {
    throw 'Give at least one trigger: -At <time> and/or -AtLogOn.'
}

if (-not $ToolPath) {
    $beside = Join-Path $PSScriptRoot 'tws-login-win.exe'
    $onPath = Get-Command tws-login-win.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    $ToolPath = if (Test-Path -LiteralPath $beside) { $beside } elseif ($onPath) { $onPath.Source }
    if (-not $ToolPath) { throw 'tws-login-win.exe is neither beside this script nor on PATH: give -ToolPath.' }
}
if (-not (Test-Path -LiteralPath $ToolPath -PathType Leaf)) { throw "-ToolPath $ToolPath not found." }
$ToolPath = (Resolve-Path -LiteralPath $ToolPath).ProviderPath

# Full paths, as the task starts in System32; the tool reports anything that is not there.
if (Test-Path -LiteralPath $TwsDir -PathType Container) { $TwsDir = (Resolve-Path -LiteralPath $TwsDir).ProviderPath }
if (-not $Credentials) { $Credentials = $Mode }
if ($Credentials -notin 'paper', 'live' -and $Credentials -notlike 'op://*' -and (Test-Path -LiteralPath $Credentials -PathType Leaf)) {
    $Credentials = (Resolve-Path -LiteralPath $Credentials).ProviderPath
}
$LogPath = [IO.Path]::GetFullPath($LogPath)
foreach ($value in $TwsDir, $ToolPath, $Credentials, $LogPath) {
    if ($value.Contains('"')) { throw "Paths may not contain a double quote: $value" }
}

# The start's own options, shared by the check below and the task.
$options = @('--mode', $Mode, '--tws-dir', $TwsDir)
if ($PSBoundParameters.ContainsKey('Port')) { $options += '--port', $Port }

# --- tws-login-win check, with the environment the task will have: environment variables as stored for this user and
# the machine, not as changed in this window only.

function Get-StoredVariable([string] $Name) {
    $user = [Environment]::GetEnvironmentVariable($Name, 'User')
    $machine = [Environment]::GetEnvironmentVariable($Name, 'Machine')
    if ($Name -eq 'PATH') { return (@($machine, $user) | Where-Object { $_ }) -join ';' }
    if ($null -ne $user) { $user } else { $machine }
}

$check = New-Object System.Diagnostics.ProcessStartInfo $ToolPath
$check.UseShellExecute = $false
$check.RedirectStandardOutput = $true
$check.RedirectStandardError = $true
$check.Arguments = (@('check', "`"$Credentials`"") + ($options | ForEach-Object { "`"$_`"" }) + '--json') -join ' '
foreach ($name in @($check.EnvironmentVariables.Keys)) {
    if ($name -eq 'PATH' -or $name -like 'TWS_LOGIN_*' -or $name -like 'OP_*') { $check.EnvironmentVariables.Remove($name) }
}
foreach ($name in @('PATH') + @(([Environment]::GetEnvironmentVariables('Machine').Keys + [Environment]::GetEnvironmentVariables('User').Keys) |
        Where-Object { $_ -like 'TWS_LOGIN_*' -or $_ -like 'OP_*' } | Sort-Object -Unique)) {
    $value = Get-StoredVariable $name
    if ($value) { $check.EnvironmentVariables[$name] = [Environment]::ExpandEnvironmentVariables($value) }
}
$process = [Diagnostics.Process]::Start($check)
$stderr = $process.StandardError.ReadToEndAsync()
$stdout = $process.StandardOutput.ReadToEnd()
$process.WaitForExit()
$result = $null
try { $result = $stdout | ConvertFrom-Json } catch { }
if (-not $result -or $result.command -ne 'check') {
    throw ("$ToolPath check gave no result (exit $($process.ExitCode)); it may be older than the start and check " +
        "commands: use a tws-login-win newer than 0.1.0.`n$($stderr.Result)$stdout")
}
if ($result.outcome -ne 'ok') {
    $problems = @($result.problems) -join "`n  - "
    throw ("Not registered: tws-login-win check found what a run would stop on. Put these right, then run this " +
        "again:`n  - $problems")
}

$usesOnePassword = $Credentials -in 'paper', 'live' -or $Credentials -like 'op://*'
if ($usesOnePassword -and -not (Get-StoredVariable 'OP_SERVICE_ACCOUNT_TOKEN')) {
    Write-Warning ('OP_SERVICE_ACCOUNT_TOKEN is not set for your user: op will use your own 1Password sign-in, and if ' +
        '1Password is locked when the task runs, the login stops. See docs/security-model.md before adding a token.')
}
if ($Mode -eq 'live' -and -not $usesOnePassword) {
    Write-Warning 'A live login from an ini file needs someone to enter or approve the second factor when the task runs.'
}

$existing = Get-ScheduledTask -TaskPath $taskPath -TaskName $TaskName -ErrorAction SilentlyContinue
if ($existing -and -not $Force) { throw "Task $taskPath$TaskName exists: pass -Force to replace it." }

# --- The task.

$user = [Security.Principal.WindowsIdentity]::GetCurrent().Name
# conhost --headless: the tool's console never shows (no console or Windows Terminal window during the login).
$conhost = Join-Path $env:SystemRoot 'System32\conhost.exe'
$startOptions = $options
if ($PSBoundParameters.ContainsKey('WaitApi')) { $startOptions += '--wait-api', $WaitApi }
$arguments = (@('--headless', "`"$ToolPath`"", 'start', "`"$Credentials`"") +
    ($startOptions | ForEach-Object { "`"$_`"" }) + @('--log', "`"$LogPath`"")) -join ' '
$action = New-ScheduledTaskAction -Execute $conhost -Argument $arguments -WorkingDirectory (Split-Path $ToolPath)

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

$description = "Starts TWS from $TwsDir and logs it in ($Mode) with tws-login-win start. Log: $LogPath"

if ($PSCmdlet.ShouldProcess("$taskPath$TaskName", "register for $user")) {
    Register-ScheduledTask -TaskPath $taskPath -TaskName $TaskName -Action $action -Trigger $triggers `
        -Principal $principal -Settings $settings -Description $description -Force:$Force | Out-Null

    Write-Host "Registered $taskPath$TaskName for $user (runs only while you are logged on)."
    Write-Host "  TWS:         $TwsDir"
    Write-Host "  tool:        $ToolPath"
    Write-Host "  credentials: $Credentials (--mode $Mode)"
    Write-Host "  API port:    $($result.port) (answering means logged in already: the run does nothing)"
    if ($PSBoundParameters.ContainsKey('At')) { Write-Host "  at:          $($At.ToString('HH:mm')) on $($DaysOfWeek -join ', ')" }
    if ($AtLogOn) { Write-Host '  at logon:    one minute after you log on' }
    if ($WakeToRun) { Write-Host '  wakes the PC from sleep for -At' }
    if ($PSBoundParameters.ContainsKey('WaitApi')) { Write-Host "  waits up to ${WaitApi}s for the API port after logging in" }
    Write-Host "  log:         $LogPath"
    Write-Host ''
    Write-Host "Try it now:    Start-ScheduledTask -TaskPath '$taskPath' -TaskName '$TaskName'"
    $removeArgs = if ($PSBoundParameters.ContainsKey('TaskName')) { "-TaskName '$TaskName'" } else { "-Mode $Mode" }
    Write-Host "Remove it:     .\Install-TwsLoginTask.ps1 -Remove $removeArgs"
}

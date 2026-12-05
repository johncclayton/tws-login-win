# Starting and checking TWS belong to the tool; callers read its JSON results

The tool only logged in a TWS that something else had started. Everything around that was done by each caller.
The trading-day overlay (rt-automation) and the scheduled-task scripts in `scripts\` each did it again, in their own
way:

| Concern | Done by |
|---|---|
| Java Access Bridge enabled (`.accessibility.properties`) | overlay, installer script; the tool only notices 10 s after a Login window shows |
| TWS already running for this account | overlay (API port answers), runner script (window titles) |
| Login windows: start TWS, take the one showing, or refuse | overlay, parsing `login-windows` output |
| Which launcher to start, and how (`tws1.exe` before `tws.exe`, `-J-DjtsConfigDir=<folder>`, its folder) | overlay; the runner script got both the order and the argument wrong |
| Credentials spec (`op://vault/item`, full path of an `.ini`, `paper`/`live`) | tool, overlay, installer script |
| `op.exe` on `PATH` (fully qualified folders only) | tool, overlay |
| Interactive desktop (not session 0, as a task set to *Run whether user is logged on or not* runs) | runner script |
| API port answers after login | overlay |
| How a run ended | overlay, by parsing log text: `ABORT:` lines, time stamps, the wording of "not on the Login form", "Live credentials", "no code" |
| TWS gone but the tool still running | overlay's backstop; the tool already stops within a second through `--pid` |

Each copy can drift from the tool, and the overlay depends on the tool's log wording, which was never meant as an
interface.

## Decision

The tool owns starting and checking TWS, and callers use its command line, never its log text.

- **`TwsLogin.Core`**, a class library in this repository, holds the logic: the existing login flow and everything
  in the table. `tws-login-win.exe` becomes a thin command line over it. The library is not published; it is how
  this repository is organised, not an interface.
- **`check <credentials> --mode m --tws-dir D --port P`** runs the preflight and reads no secrets. It reports every
  problem at once: not an interactive desktop, bridge not enabled for this user, no launcher in the TWS folder,
  a malformed credentials spec or missing ini file, no `op.exe` on `PATH` for a 1Password item, a mode that does
  not match.
- **`start <credentials> --mode m --tws-dir D --port P [--wait-api s] [--log file]`** does what a launcher needs:
  1. the preflight, as `check`;
  2. **already running?** Anything answering on the API port means the account is logged in: done, as the overlay
     does today. Nothing is sent to the listener, so it needs no trust; the result names the process that owns the
     port (a TWS, or IB Gateway, which holds the account just the same), for information only;
  3. **a start already under way for this port** (another `start`, from any process): wait for it to end and report
     its outcome, never start a second TWS beside it;
  4. **port silent, but a TWS of this mode is logged in** (a signed TWS showing its main window, paper told by
     "Simulated Trading" in its title, read in-process and never logged): refuse as `api-silent`. That TWS has its
     API socket off or another port, and a second login would disconnect it;
  5. **Login windows**, for the time before a TWS opens its API port: none (apart from TWS that other starts, for
     other ports, are logging in) means start TWS; exactly one on the Login form means take it, as
     `login --existing` does; more than one means refuse;
  6. start the launcher as TWS's own shortcut does, and log in with `--pid` as `login` does;
  7. with `--wait-api`, wait for the port to answer, and report a silent one as `api-silent`.
- **`--json`** on `check`, `start` and `check-creds` makes stdout one JSON object, the result, and sends the log to
  stderr (as `login-windows` already does). It names the outcome (`already-running`, `logged-in`,
  `preflight-failed`, `start-in-progress`, `too-many-login-windows`, `not-on-login-form`, `tws-exited`, `api-silent`, `failed`) with its
  details: problems, TWS pid, port, mode, the abort reason, and for `check-creds` the mode and whether there is a
  one-time code. It carries a `contract` number. Fields are only ever added; a change that would break a reader
  raises the number.
- **`--log file`** appends the log to a file, for callers that do not capture output: Task Scheduler discards it.
- **Starts coordinate across processes.** Paper and live may start at the same moment, from the overlay or two
  tasks. A named mutex, per Windows session (a TWS's windows are only seen in its own), is held from step 3 until the chosen TWS is recorded as being logged in, and
  each start leaves a record (its port, its TWS pid, its own pid) until it ends. A start for the same port waits
  for it (step 3); a start for another port skips its TWS (step 5). A record whose own process is gone is ignored.
  This replaces the overlay's in-process list, which knew only the overlay's own starts: a scheduled task's TWS at
  its Login window would have been taken over a second time.
- **The API port is the key for "already running"**, not the mode or window titles. A clash ("Existing session
  detected", which the login answers with *Continue Login*, disconnecting the other session) needs the same
  IBKR user. TWS keeps its settings, the API port among them, per user, and two TWS cannot listen on one port: so
  a port belongs to one account. TWS opens the port only after login, so step 5 covers a TWS still at its Login
  window, and step 4 a logged-in TWS whose port is silent.

The callers then hold no logic of their own:

- **The scheduled task** runs `tws-login-win.exe start … --log …` directly. `scripts\Start-TwsLogin.ps1` goes.
- **`Install-TwsLoginTask.ps1`** registers the task and shows what `check` reports; it checks nothing itself.
- **The overlay** passes the port from `OrderClerkConnect.xml`, runs `start --json` for ▶ and `check --json` /
  `check-creds --json` for Settings, and maps the result to its own messages. Its `TraderWorkstationStart` checks,
  log parsing and backstop, and `TraderWorkstationFolder`, go.

The login itself stays in `tws-login-win.exe` for every caller: credentials never enter the overlay's process, the
Java Access Bridge DLL (which needs a message pump) never loads into a WPF app, and rt-automation keeps trusting one
executable pinned by its SHA-256.

## Considered

- **A NuGet package of the library** for in-process calls from the overlay: typed results and no process per
  Settings check, but a second artifact to release, pin and keep in step with the executable.
- **A git submodule and a project reference** from rt-automation: simplest to build, but the library would come
  from a commit and the executable from a release, free to drift apart, and it brings back building tws-login-win
  inside rt-automation, which rt-automation stopped doing for the pinned release.
- **Telling paper from live by window title** ("Simulated Trading" in the main window) as the key, as the runner
  script did: needs a logged-in TWS, reads a title that also holds the account number, and tells the mode, not the
  account. It stays only as the guard of step 4.
- **Requiring the port's listener to be a signed TWS**: nothing is sent to it, so trust buys nothing, and it would
  misreport IB Gateway holding the account.
- **Leaving the logic in the callers**: the state this decision ends.

## Consequences

- The JSON result is an interface: it is documented in the README, covered by tests, and only extended.
- `login`, `login-windows` and `check-creds` keep working as they are, for callers not yet moved; `start` uses the
  same login flow.
- A Settings check in the overlay starts a process (about 100 ms), and a result the overlay does not know (a newer
  tool) must be shown as a plain failure with its reason, not crash it.
- A logged-in TWS whose API socket is off used to be invisible to the overlay, which then started a second TWS and
  disconnected the first. Step 4 turns that into `api-silent`. It tells the mode, not the account: two paper
  accounts on one PC, one with its socket off, would block each other's starts until the socket is enabled. The
  README says to enable it.
- The overlay's behaviour changes in one way: starts by other processes are seen (it used to know only its own), so
  it waits for a scheduled task logging in the same port instead of taking its Login window.
- rt-automation moves in its own change, once a release with `start` exists, by raising the pinned version.

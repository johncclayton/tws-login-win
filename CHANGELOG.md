# Changelog

## Unreleased

- **`start`** brings one account's TWS up and logged in, beside TWS started by hand, TWS of the other mode and other
  starts running at the same time. The account's API port answering means it is logged in already: nothing is
  started. Otherwise it takes the one Login window showing, or starts TWS from `--tws-dir` as TWS's shortcut does,
  and logs in. It refuses, rather than log an account in twice, when a TWS of the mode is logged in with its port
  silent; starts for the same port wait for each other. See
  [ADR 0003](docs/adr/0003-start-and-check-in-the-tool.md).
- **`check`** reports, without starting anything or reading a secret, everything `start` would stop on: not the
  logged-on user's desktop (a task set to *Run whether user is logged on or not*), the Java Access Bridge not
  enabled, no `tws1.exe`/`tws.exe` in `--tws-dir`, credentials that cannot work (variable unset, no `op` on `PATH`,
  no ini file).
- **`--json`** on `start`, `check` and `check-creds`: stdout is one JSON result naming the outcome, for launchers
  to read instead of log text. **`--log <file>`** appends the log, dated, to a file, rotated at 1 MB.
- `scripts\Install-TwsLoginTask.ps1` registers a scheduled task that runs `start` (paper or live, at a time and/or
  at logon), always as the current user with *Run only when user is logged on*, through `conhost --headless` so no
  window shows. It checks the setup with `check`, using the environment the task will have; `-Remove` takes a task away again.
  Ships with the release.
- The code is now a library (`TwsLogin.Core`) with the command line over it; nothing changes for existing commands.
- Only processes named `tws` or `tws` plus digits count as TWS. `tws-login-win` itself used to match, and was
  logged as an unsigned TWS on every look.

## 0.1.0 (2026-11-05)

First public version, extracted from a private automation repository.

- `login`, `check-creds`, `inspect`, `login-windows`, `watch`; credentials from 1Password (with the one-time
  code) or an IBC-style ini file.
- **Only a TWS signed by Interactive Brokers gets credentials.** Windows of other processes are ignored, and the Java
  Access Bridge DLL must be validly signed. `--trust-unsigned` turns this off. See
  [ADR 0002](docs/adr/0002-trust-only-ibkr-signed-tws.md). The executable is the one Windows says the process
  runs from, held open while it is judged.
- `op` is looked for on `PATH` only (not the current or the tool's folder) and must be signed by AgileBits.
- The login's user name is replaced by `[user]` in every log line; fields that may hold typed text show their
  names by length only.
- An unexpected error ends as `ABORT: unexpected …` (exit code 1) instead of a crash with a stack trace.
- `IbPassword` in an ini file is taken exactly as written after `=`; it used to be trimmed, which broke passwords
  starting or ending with a space.
- `login-windows` writes its log to stderr; stdout holds only the `<pid> <screen>` lines.
- `--version` and `--help`; running with no command prints the usage (it used to run `inspect`).
- Released as two single-file `win-x64` exes, with `SHA256SUMS` and build provenance: `tws-login-win.exe`
  (self-contained) and `tws-login-win-net10.exe` (needs the .NET 10 runtime).

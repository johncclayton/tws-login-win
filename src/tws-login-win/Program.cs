using System.Text;

namespace tws_login_win;

/// <summary>
/// Entry point; the commands are listed in <see cref="Usage"/>. Exit codes: 0 done (login-windows: also with none
/// listed; start: also when already running), 1 aborted (the last line is "ABORT: reason"), 2 usage error.
/// Needs the Java Access Bridge: jabswitch -enable once per Windows user, then restart TWS.
/// The logic is in TwsLogin.Core; this only reads the command line and wires the Windows adapters in.
/// </summary>
static class Program
{
    const int Done = 0, Aborted = 1, UsageError = 2;

    public const string Usage = """
        tws-login-win <command> [options]

          start <credentials> --tws-dir <folder> [--mode paper|live] [--port n] [--wait-api s]
                                  bring this account's TWS up and logged in: nothing to do when its API port answers,
                                  else take the one Login window showing or start TWS, then log in
          check <credentials> --tws-dir <folder> [--mode paper|live] [--port n]
                                  what start would need first (desktop, Java Access Bridge, TWS folder, credentials,
                                  op on PATH), reading no secret; every problem at once
          login <credentials> [login-wait-s] [logged-in-wait-s] [--mode paper|live] [--pid n [--existing]]
                                  log the TWS Login window in; with a code source, enters the one-time code too
          check-creds <credentials> [--mode paper|live]
                                  load the credentials, touching no TWS; prints lengths and mode only
          inspect                 print the Login window's controls once (fields by length only)
          login-windows           print "<pid> <screen>" per visible Login window
          watch [seconds]         log new TWS windows and their controls as they change (default 150 s)

        <credentials>: live | paper (the 1Password item in TWS_LOGIN_LIVE_1PASSWORD_ITEM or
                       TWS_LOGIN_PAPER_1PASSWORD_ITEM), op://vault/item, or the path of an IBC-style ini file
                       (start and check: its full path)

          --mode paper|live       abort before sending anything unless the credentials are for this mode;
                                  start and check: needed unless the credentials are live or paper
          --tws-dir <folder>      TWS's version folder, e.g. C:\Jts\1051 (holds tws1.exe or tws.exe)
          --port n                the account's API port (default 7497 paper, 7496 live)
          --wait-api s            start: after the login, wait up to s seconds for the API port to answer
          --pid n                 only TWS process n counts; abort within about a second once it exits
          --existing              with --pid: judge n's Login window once; abort unless it shows the Login form
          --json                  start, check, check-creds: stdout is one JSON result, the log goes to stderr
          --log <file>            also append the log to this file (Task Scheduler keeps no output); past 1 MB it
                                  becomes <file>.old and a new one is begun
          --trust-unsigned        also drive a TWS not signed by Interactive Brokers (unsafe; see SECURITY.md)
          --version, --help

        Exit codes: 0 done, 1 aborted (last line "ABORT: <reason>"), 2 usage error.
        """;

    static string Version =>
        typeof(Program).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            is [System.Reflection.AssemblyInformationalVersionAttribute v, ..] ? v.InformationalVersion : "unknown";

    static int Main(string[] commandLine)
    {
        // Redirected (e.g. a launcher writing a log file), the output is UTF-8 so every message reads as written.
        if (Console.IsOutputRedirected)
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        if (Console.IsErrorRedirected)
            Console.SetError(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true });
        if (commandLine is ["--version"] or ["version"])
        {
            Console.WriteLine($"tws-login-win {Version}");
            return Done;
        }
        if (commandLine is [] or ["--help"] or ["-h"] or ["help"] or ["/?"])
        {
            Console.WriteLine(Usage);
            return commandLine is [] ? UsageError : Done;
        }

        var command = commandLine.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)) ?? "";
        var json = commandLine.Contains("--json");
        using var logFile = OpenLogFile(commandLine);
        // stdout is only for what launchers parse (login-windows' lines, the JSON result); the log goes to stderr then.
        var log = new ConsoleLog(json || command == "login-windows" ? Console.Error : Console.Out, logFile);

        int Abort(string message)
        {
            log.Info("ABORT: " + message);
            if (json)
                Console.Out.WriteLine(JsonResults.Failed(command, message));
            return Aborted;
        }

        try
        {
            return Run(commandLine, log, json);
        }
        catch (LoginAbortedException ex)
        {
            return Abort(ex.Message);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException
                                       or System.ComponentModel.Win32Exception)
        {
            return Abort($"the Java Access Bridge or Windows failed: {ex.Message}");
        }
        catch (FormatException ex)
        {
            Console.Error.WriteLine($"{ex.Message} (tws-login-win --help)");
            logFile?.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] usage error: {ex.Message}");
            if (json)
                Console.Out.WriteLine(JsonResults.Failed(command, $"usage error: {ex.Message}"));
            return UsageError;
        }
        catch (Exception ex)
        {
            // Anything else still ends as an abort: no stack trace, and no crash report holding the credentials.
            return Abort($"unexpected {ex.GetType().Name}: {ex.Message}");
        }
    }

    static int Run(string[] commandLine, ConsoleLog log, bool json)
    {
        var parsed = CommandLine.Parse(commandLine);
        var args = parsed.Args;
        var signatures = new Authenticode();
        var trustUnsigned = parsed.TrustUnsigned;
        var onePassword = new OpCli(signatures, requireSigned: !trustUnsigned);
        ICredentialSource Source(string spec) => CredentialSources.FromSpec(spec, Environment.GetEnvironmentVariable, onePassword);
        ICredentialSource Credentials()
        {
            var source = Source(Arg(args, 1)
                ?? throw new FormatException($"{args[0]} needs live, paper, an ini path or op://vault/item."));
            return parsed.Mode is { } wanted ? CredentialSources.ForMode(source, wanted) : source;
        }

        log.Info($"tws-login-win {Version}");
        var tools = new TwsTools(new Win32Desktop(), new JavaAccessBridge(signatures, requireSigned: !trustUnsigned),
            new MessagePumpingClock(), log);
        if (trustUnsigned)
            log.Info("WARNING: --trust-unsigned: credentials may go to a program that only looks like TWS.");
        else
            tools = TrustedTws.Scope(tools, new Win32ProcessImages(), signatures);
        if (parsed.Pid is { } pid)
        {
            var process = new OneTwsProcess(pid, Win32Process.HasExited(pid));
            process.ThrowIfExited();
            tools = process.Scope(tools);
        }
        var locator = new LoginFormLocator(tools);
        var machine = new WindowsMachine();
        switch (args[0])
        {
            case "start":
            {
                var (mode, port) = (parsed.StartMode(), parsed.StartPort());
                log.Info($"start {mode.ToString().ToLowerInvariant()} on port {port} from {parsed.TwsDir}");
                var services = new StartServices(tools, machine, new TcpApiPort(), new Win32TwsProcesses(),
                    FileStartRegistry.ForUser(), Source);
                var result = new StartFlow(services).Run(
                    new StartRequest(args[1], mode, parsed.TwsDir!, port) { WaitApi = parsed.WaitApi });
                log.Info(result.Succeeded ? result.Message : $"ABORT: {result.Message}");
                if (json)
                    Console.Out.WriteLine(JsonResults.Start(result, mode, port));
                return result.Succeeded ? Done : Aborted;
            }
            case "check":
            {
                var (mode, port) = (parsed.StartMode(), parsed.StartPort());
                var problems = Preflight.Problems(args[1], mode, parsed.TwsDir!, machine);
                foreach (var problem in problems)
                    log.Info($"preflight: {problem}");
                log.Info(problems.Count == 0
                    ? $"ready to start {mode.ToString().ToLowerInvariant()} TWS on port {port}."
                    : $"ABORT: {problems.Count} problem(s) to put right before starting.");
                if (json)
                    Console.Out.WriteLine(JsonResults.Check(problems, mode, port));
                return problems.Count == 0 ? Done : Aborted;
            }
            case "inspect":
                var form = locator.FindNow() ?? throw new LoginAbortedException("No visible TWS Login window found.");
                log.Info($"login window {form.Window}");
                using (var tree = form.Window.Controls())
                    foreach (var line in ControlDump.Lines(tree))
                        log.Info("  " + line);
                break;
            case "login":
                var source = Credentials();
                var credentials = source.Load();
                log.RedactUser(credentials.User);
                log.Info($"loaded {credentials} from {source.Description}");
                var timeouts = new LoginTimeouts(
                    Seconds(args, 2) ?? LoginTimeouts.Default.LoginForm,
                    Seconds(args, 3) ?? LoginTimeouts.Default.LoggedIn);
                new LoginFlow(locator, log).Run(credentials, timeouts, parsed.Existing);
                break;
            case "login-windows":
                // Plain lines, no time stamps: read by launchers.
                foreach (var window in LoginWindows.Lines(tools))
                    Console.WriteLine(window);
                break;
            case "watch":
                new WindowWatcher(tools).Watch(Seconds(args, 1) ?? TimeSpan.FromSeconds(150));
                break;
            case "check-creds":
                var checkedSource = Credentials();
                var loaded = checkedSource.Load();
                var message = $"{checkedSource.Description}: {loaded.Check()}";
                log.Info(message);
                if (json)
                    Console.Out.WriteLine(JsonResults.CheckCreds(loaded, message));
                break;
            default:
                Console.Error.WriteLine($"unknown command '{args[0]}'.{Environment.NewLine}{Environment.NewLine}{Usage}");
                return UsageError;
        }
        return Done;
    }

    const long LogFileLimit = 1024 * 1024;

    /// <summary>
    /// The <c>--log</c> file, appended to and readable while written; null without <c>--log</c>. Opened before the
    /// command line is checked, so a usage error is logged too.
    /// </summary>
    static StreamWriter? OpenLogFile(string[] commandLine)
    {
        var at = Array.IndexOf(commandLine, "--log");
        if (at < 0 || at + 1 >= commandLine.Length || commandLine[at + 1].StartsWith("--", StringComparison.Ordinal))
            return null;
        try
        {
            var path = Path.GetFullPath(commandLine[at + 1]);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // A scheduled task appends a run a day: past 1 MB the file becomes <file>.old and a new one is begun.
            if (new FileInfo(path) is { Exists: true, Length: > LogFileLimit })
                File.Move(path, path + ".old", overwrite: true);
            var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            return new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine($"cannot write the log file '{commandLine[at + 1]}': {ex.Message}");
            return null;
        }
    }

    static string? Arg(IReadOnlyList<string> args, int index) => index < args.Count ? args[index] : null;

    static TimeSpan? Seconds(IReadOnlyList<string> args, int index) =>
        Arg(args, index) is { } text
            ? int.TryParse(text, out var seconds) && seconds > 0
                ? TimeSpan.FromSeconds(seconds)
                : throw new FormatException($"argument {index + 1} must be a positive number of seconds, not '{text}'.")
            : null;
}

/// <summary>
/// The command line: the positional arguments, as they always were, and the options, which may come anywhere after
/// the command. Anything wrong is a <see cref="FormatException"/>.
/// </summary>
public sealed record CommandLine(IReadOnlyList<string> Args, int? Pid, bool Existing, TradingMode? Mode = null, bool TrustUnsigned = false)
{
    /// <summary><c>--tws-dir</c>: TWS's version folder, for start and check.</summary>
    public string? TwsDir { get; init; }

    /// <summary><c>--port</c>: the account's API port, for start and check.</summary>
    public int? Port { get; init; }

    /// <summary><c>--wait-api</c>: for start.</summary>
    public TimeSpan? WaitApi { get; init; }

    /// <summary><c>--log</c>: a file the log is appended to as well.</summary>
    public string? LogFile { get; init; }

    /// <summary><c>--json</c>: stdout is one JSON result.</summary>
    public bool Json { get; init; }

    static readonly string[] Commands = ["start", "check", "login", "check-creds", "inspect", "login-windows", "watch"];

    /// <summary>start and check: <c>--mode</c>, else the mode the credentials live or paper name.</summary>
    public TradingMode StartMode() =>
        Mode ?? (Args[1].ToLowerInvariant() switch
        {
            "paper" => TradingMode.Paper,
            "live" => TradingMode.Live,
            _ => throw new FormatException($"{Args[0]} needs --mode paper|live unless the credentials are live or paper."),
        });

    /// <summary>start and check: <c>--port</c>, else TWS's default for the mode.</summary>
    public int StartPort() => Port ?? ApiPorts.Default(StartMode());

    public static CommandLine Parse(string[] args)
    {
        var positional = new List<string>();
        int? pid = null, port = null;
        bool existing = false, trustUnsigned = false, json = false;
        TradingMode? mode = null;
        string? twsDir = null, logFile = null;
        TimeSpan? waitApi = null;
        string Value(ref int i, string option)
        {
            if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                throw new FormatException($"{option} needs a value.");
            return args[++i];
        }
        void Once(object? value, string option)
        {
            if (value is not null)
                throw new FormatException($"{option} given twice.");
        }
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--pid":
                    Once(pid, "--pid");
                    pid = int.TryParse(Value(ref i, "--pid"), out var id) && id > 0
                        ? id
                        : throw new FormatException("--pid needs a process id.");
                    break;
                case "--existing":
                    existing = true;
                    break;
                case "--trust-unsigned":
                    trustUnsigned = true;
                    break;
                case "--json":
                    json = true;
                    break;
                case "--mode":
                    Once(mode, "--mode");
                    mode = (i + 1 < args.Length ? args[++i].ToLowerInvariant() : null) switch
                    {
                        "paper" => TradingMode.Paper,
                        "live" => TradingMode.Live,
                        _ => throw new FormatException("--mode needs paper or live."),
                    };
                    break;
                case "--tws-dir":
                    Once(twsDir, "--tws-dir");
                    twsDir = Value(ref i, "--tws-dir");
                    break;
                case "--port":
                    Once(port, "--port");
                    port = int.TryParse(Value(ref i, "--port"), out var p) && p is > 0 and < 65536
                        ? p
                        : throw new FormatException("--port needs a port number, 1 to 65535.");
                    break;
                case "--wait-api":
                    Once(waitApi, "--wait-api");
                    waitApi = int.TryParse(Value(ref i, "--wait-api"), out var s) && s > 0
                        ? TimeSpan.FromSeconds(s)
                        : throw new FormatException("--wait-api needs a positive number of seconds.");
                    break;
                case "--log":
                    Once(logFile, "--log");
                    logFile = Value(ref i, "--log");
                    break;
                case var option when option.StartsWith("--", StringComparison.Ordinal):
                    throw new FormatException($"unknown option '{option}'.");
                default:
                    positional.Add(args[i]);
                    break;
            }
        }
        if (positional.Count == 0)
            throw new FormatException("no command given.");
        var command = positional[0];
        if (!Commands.Contains(command))
            return new CommandLine(positional, pid, existing, mode, trustUnsigned); // Main says "unknown command"
        if ((pid is not null || existing) && command != "login")
            throw new FormatException("--pid and --existing are for login only.");
        if (existing && pid is null)
            throw new FormatException("--existing needs --pid.");
        if (mode is not null && command is not ("login" or "check-creds" or "start" or "check"))
            throw new FormatException("--mode is for start, check, login and check-creds only.");
        if ((twsDir is not null || port is not null) && command is not ("start" or "check"))
            throw new FormatException("--tws-dir and --port are for start and check only.");
        if (waitApi is not null && command != "start")
            throw new FormatException("--wait-api is for start only.");
        if (json && command is not ("start" or "check" or "check-creds"))
            throw new FormatException("--json is for start, check and check-creds only.");
        if (command is "start" or "check")
        {
            if (positional.Count != 2)
                throw new FormatException($"{command} needs exactly one <credentials>: live, paper, op://vault/item or an ini file's full path.");
            if (twsDir is null)
                throw new FormatException($"{command} needs --tws-dir, TWS's version folder, e.g. C:\\Jts\\1051.");
        }
        var parsed = new CommandLine(positional, pid, existing, mode, trustUnsigned)
        {
            TwsDir = twsDir, Port = port, WaitApi = waitApi, LogFile = logFile, Json = json,
        };
        if (command is "start" or "check")
            _ = parsed.StartMode(); // a missing mode is a usage error, found before anything runs
        return parsed;
    }
}

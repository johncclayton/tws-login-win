namespace tws_login_win;

/// <summary>How a <c>start</c> ended; <see cref="StartResult.Name"/> gives each its name in the JSON result.</summary>
public enum StartOutcome
{
    /// <summary>The API port answers: the account is logged in already. Nothing was started.</summary>
    AlreadyRunning,

    /// <summary>TWS was started (or its Login window taken) and logged in.</summary>
    LoggedIn,

    /// <summary>Something must be put right first; nothing was started.</summary>
    PreflightFailed,

    /// <summary>Another start for the same port was still under way when this one gave up waiting for it.</summary>
    StartInProgress,

    /// <summary>More than one TWS Login window is showing, so which to take is not known.</summary>
    TooManyLoginWindows,

    /// <summary>The one TWS Login window showing is not on the Login form, e.g. at a second-factor screen.</summary>
    NotOnLoginForm,

    /// <summary>The TWS being logged in exited.</summary>
    TwsExited,

    /// <summary>A TWS of this mode is logged in, but the API port does not answer.</summary>
    ApiSilent,

    /// <summary>Anything else that stopped the start; the message says what.</summary>
    Failed,
}

/// <summary>
/// The end of a <c>start</c>. <see cref="Message"/> is one sentence for people; the other members are for callers.
/// </summary>
public sealed record StartResult(StartOutcome Outcome, string Message)
{
    /// <summary>What the preflight found, for <see cref="StartOutcome.PreflightFailed"/>.</summary>
    public IReadOnlyList<string> Problems { get; init; } = [];

    /// <summary>The TWS process the start chose, started or found, when there is one.</summary>
    public int? TwsProcessId { get; init; }

    /// <summary>The process listening on the API port, as "name (pid n)", for <see cref="StartOutcome.AlreadyRunning"/>.</summary>
    public string? PortOwner { get; init; }

    public bool Succeeded => Outcome is StartOutcome.AlreadyRunning or StartOutcome.LoggedIn;

    /// <summary>The outcome's name in the JSON result: already-running, logged-in, ...</summary>
    public static string Name(StartOutcome outcome) => outcome switch
    {
        StartOutcome.AlreadyRunning => "already-running",
        StartOutcome.LoggedIn => "logged-in",
        StartOutcome.PreflightFailed => "preflight-failed",
        StartOutcome.StartInProgress => "start-in-progress",
        StartOutcome.TooManyLoginWindows => "too-many-login-windows",
        StartOutcome.NotOnLoginForm => "not-on-login-form",
        StartOutcome.TwsExited => "tws-exited",
        StartOutcome.ApiSilent => "api-silent",
        _ => "failed",
    };
}

/// <param name="Credentials">live, paper, op://vault/item or the full path of an ini file.</param>
/// <param name="TwsDir">TWS's version folder, e.g. C:\Jts\1051.</param>
/// <param name="Port">The account's API port: "already running" is told by it.</param>
public sealed record StartRequest(string Credentials, TradingMode Mode, string TwsDir, int Port)
{
    /// <summary>After the login, how long to wait for the API port to answer; null to not wait.</summary>
    public TimeSpan? WaitApi { get; init; }

    public LoginTimeouts Timeouts { get; init; } = LoginTimeouts.Default;
}

/// <summary>What a start works with. <paramref name="Tools"/> sees only trusted TWS (ADR 0002).</summary>
/// <param name="Credentials">The credential source for a spec, as <see cref="CredentialSources.FromSpec"/> gives it.</param>
public sealed record StartServices(
    TwsTools Tools, IMachine Machine, IApiPort Port, ITwsProcesses Processes, IStartRegistry Registry,
    Func<string, ICredentialSource> Credentials);

/// <summary>
/// <c>start</c>: brings one account's TWS up and logged in, or says why not, so a launcher needs no logic of its own.
/// The steps (docs/adr/0003-start-and-check-in-the-tool.md):
/// <list type="number">
/// <item>the <see cref="Preflight"/>;</item>
/// <item>the API port answers: already running;</item>
/// <item>another start for this port is under way: wait for it;</item>
/// <item>the port is silent but a TWS of this mode is logged in: refuse, as a second login would disconnect it;</item>
/// <item>no Login window: start TWS; one on the Login form: take it; any other: refuse;</item>
/// <item>log in, as <c>login --pid</c> does;</item>
/// <item>optionally, wait for the API port.</item>
/// </list>
/// </summary>
public sealed class StartFlow(StartServices services)
{
    static readonly TimeSpan Poll = TimeSpan.FromSeconds(1);

    /// <summary>How long a logged-in TWS of this mode is given to open its API port, e.g. just after its login.</summary>
    public static readonly TimeSpan PortGrace = TimeSpan.FromSeconds(30);

    ILog Log => services.Tools.Log;

    IClock Clock => services.Tools.Clock;

    public StartResult Run(StartRequest request)
    {
        var mode = Name(request.Mode);
        var problems = Preflight.Problems(request.Credentials, request.Mode, request.TwsDir, services.Machine);
        if (problems.Count > 0)
        {
            foreach (var problem in problems)
                Log.Info($"preflight: {problem}");
            return new StartResult(StartOutcome.PreflightFailed,
                $"{mode} TWS not started: {string.Join(" ", problems)}") { Problems = problems };
        }
        if (Running(request) is { } running)
            return running;

        TwsCredentials credentials;
        try
        {
            var source = CredentialSources.ForMode(services.Credentials(request.Credentials), request.Mode);
            credentials = source.Load();
            Log.RedactUser(credentials.User);
            Log.Info($"loaded {credentials} from {source.Description}");
        }
        catch (LoginAbortedException ex)
        {
            return new StartResult(StartOutcome.Failed, ex.Message);
        }

        var deadline = Clock.Now + request.Timeouts.LoginForm + request.Timeouts.LoggedIn;
        while (true)
        {
            switch (Choose(request))
            {
                case Stop stop:
                    return stop.Result;
                case WaitForOther:
                    Log.Info($"another start for port {request.Port} is under way; waiting for it to end");
                    if (!Clock.WaitFor(() => services.Registry.Others().All(o => o.Port != request.Port), deadline - Clock.Now, Poll))
                        return new StartResult(StartOutcome.StartInProgress,
                            $"another start for port {request.Port} is still under way; nothing started.");
                    if (Running(request) is { } started)
                        return started;
                    Log.Info($"it ended with port {request.Port} silent; looking again");
                    continue;
                case PortSilent silent:
                    Log.Info($"{mode} TWS pid {silent.TwsProcessId} is logged in, but port {request.Port} is silent; "
                             + $"giving it {PortGrace.TotalSeconds:0}s");
                    if (Clock.WaitFor(() => services.Port.Answers(request.Port), PortGrace, Poll))
                        return AlreadyRunning(request);
                    return new StartResult(StartOutcome.ApiSilent,
                        $"{mode} TWS pid {silent.TwsProcessId} is logged in, but port {request.Port} does not answer: enable "
                        + "'ActiveX and Socket Clients' in its API settings, or check the port. Not starting a second TWS, "
                        + "whose login would disconnect it.") { TwsProcessId = silent.TwsProcessId };
                case Chosen chosen:
                    using (chosen.Record)
                        return LogIn(request, credentials, chosen.TwsProcessId, chosen.Existing);
            }
        }
    }

    abstract record Choice;

    sealed record Stop(StartResult Result) : Choice;

    sealed record WaitForOther : Choice;

    sealed record PortSilent(int TwsProcessId) : Choice;

    sealed record Chosen(int TwsProcessId, bool Existing, IDisposable Record) : Choice;

    /// <summary>Steps 3 to 5, one start at a time: what this start does, its TWS recorded before the lock is let go.</summary>
    Choice Choose(StartRequest request)
    {
        using var held = services.Registry.Lock();
        var others = services.Registry.Others();
        if (others.Any(o => o.Port == request.Port))
            return new WaitForOther();
        // Other starts' TWS (for other ports) are theirs: not a logged-in TWS of this mode, nor a Login window to take.
        var theirs = others.Select(o => o.TwsProcessId).OfType<int>().ToHashSet();

        if (services.Tools.Windows().FirstOrDefault(w =>
                w.Visible && !theirs.Contains(w.ProcessId) && MainWindow.Is(w) && MainWindow.Mode(w) == request.Mode) is { } main)
            return new PortSilent(main.ProcessId);

        var showing = LoginWindows.Showing(services.Tools).Where(w => !theirs.Contains(w.ProcessId)).ToList();
        switch (showing)
        {
            case []:
                var launcher = TwsLauncher.Find(request.TwsDir, services.Machine.FileExists)
                    ?? throw new LoginAbortedException(TwsLauncher.Problem(request.TwsDir, services.Machine.FileExists)!);
                var started = services.Processes.Start(launcher);
                Log.Info($"started {launcher} (pid {started})");
                return new Chosen(started, false, services.Registry.Record(request.Port, started));
            case [var window]:
                var screen = LoginWindows.Screen(window);
                if (screen != LoginScreen.Form)
                    return new Stop(new StartResult(StartOutcome.NotOnLoginForm,
                        $"TWS pid {window.ProcessId}'s Login window shows {Describe(screen)}, not the Login form: finish or "
                        + "cancel it in TWS, then start again.") { TwsProcessId = window.ProcessId });
                Log.Info($"taking TWS pid {window.ProcessId}'s Login window, already showing");
                return new Chosen(window.ProcessId, true, services.Registry.Record(request.Port, window.ProcessId));
            default:
                return new Stop(new StartResult(StartOutcome.TooManyLoginWindows,
                    $"{showing.Count} TWS Login windows are showing (pids "
                    + $"{string.Join(", ", showing.Select(w => w.ProcessId).Distinct())}): close all but one, then start again."));
        }
    }

    StartResult LogIn(StartRequest request, TwsCredentials credentials, int processId, bool existing)
    {
        var hasExited = services.Processes.HasExited(processId);
        var tools = new OneTwsProcess(processId, hasExited).Scope(services.Tools);
        try
        {
            new LoginFlow(new LoginFormLocator(tools), Log).Run(credentials, request.Timeouts, existing);
        }
        catch (LoginAbortedException ex)
        {
            return hasExited()
                ? new StartResult(StartOutcome.TwsExited, $"TWS pid {processId} exited before it was logged in.") { TwsProcessId = processId }
                : new StartResult(StartOutcome.Failed, ex.Message) { TwsProcessId = processId };
        }
        var mode = Name(request.Mode);
        if (request.WaitApi is { } wait)
        {
            if (!Clock.WaitFor(() => services.Port.Answers(request.Port), wait, Poll))
                return new StartResult(StartOutcome.ApiSilent,
                    $"{mode} TWS pid {processId} is logged in, but port {request.Port} did not answer within "
                    + $"{wait.TotalSeconds:0}s: enable 'ActiveX and Socket Clients' in its API settings, or check the port.")
                { TwsProcessId = processId };
            return new StartResult(StartOutcome.LoggedIn,
                $"{mode} TWS pid {processId} logged in; its API answers on port {request.Port}.") { TwsProcessId = processId };
        }
        return new StartResult(StartOutcome.LoggedIn, $"{mode} TWS pid {processId} logged in.") { TwsProcessId = processId };
    }

    /// <summary>Step 2: the API port answers, so the account is logged in already; null when it is silent.</summary>
    StartResult? Running(StartRequest request) =>
        services.Port.Answers(request.Port) ? AlreadyRunning(request) : null;

    StartResult AlreadyRunning(StartRequest request)
    {
        var owner = services.Port.Owner(request.Port);
        return new StartResult(StartOutcome.AlreadyRunning,
            $"port {request.Port} answers{(owner is null ? "" : $" ({owner})")}: the {Name(request.Mode)} account is "
            + "logged in already; nothing started.") { PortOwner = owner };
    }

    static string Describe(LoginScreen screen) => screen switch
    {
        LoginScreen.SecondFactor => "a second-factor screen",
        LoginScreen.Other => "something else (e.g. Authenticating...)",
        _ => $"nothing readable ({TwsWindow.BridgeHelp})",
    };

    static string Name(TradingMode mode) => mode.ToString().ToLowerInvariant();
}

using tws_login_win;
using Xunit;

namespace tws_login_win.Tests;

/// <summary>
/// <c>start</c>: one account's TWS brought up and logged in, beside whatever else runs on the desktop (TWS started
/// by hand, other starts from the overlay or scheduled tasks), never logging an account in twice.
/// </summary>
public class StartFlowTests
{
    const int Port = 7496;
    const int Started = 8001;
    const string Ini = @"C:\Jts\live.ini";
    static readonly TwsCredentials Live = new("liveuser1234", "an0ther-secret", TradingMode.Live);

    readonly FakeTws _tws = new();
    readonly FakeMachine _machine = new();
    readonly FakePort _port = new();
    readonly FakeProcesses _processes;
    readonly FakeRegistry _registry = new();
    int _loads;

    public StartFlowTests() => _processes = new FakeProcesses(_tws);

    StartResult Run(TimeSpan? waitApi = null) =>
        new StartFlow(new StartServices(_tws.Tools, _machine, _port, _processes, _registry, spec =>
            {
                Assert.Equal(Ini, spec);
                return new Source(() =>
                {
                    _loads++;
                    return Live;
                });
            }))
            .Run(new StartRequest(Ini, TradingMode.Live, @"C:\Jts\1051", Port) { WaitApi = waitApi });

    /// <summary>A Login window for <paramref name="processId"/> that logs in when Log In is pressed.</summary>
    FakeTws.Window LoginWindow(int processId)
    {
        var form = new FakeLoginForm();
        var window = _tws.Add("Login", "SunAwtFrame", form.Build, processId);
        form.OnLogIn = () =>
        {
            window.Content = TwsScreens.Authenticating;
            _tws.Add("Interactive Brokers", "SunAwtFrame", processId: processId);
        };
        return window;
    }

    [Fact]
    public void A_port_that_answers_means_logged_in_already_and_nothing_is_started()
    {
        _port.Answering = true;
        _port.OwnerName = "tws1 (pid 4242)";

        var result = Run();

        Assert.Equal(StartOutcome.AlreadyRunning, result.Outcome);
        Assert.Equal("tws1 (pid 4242)", result.PortOwner);
        Assert.Equal(0, _loads);
        Assert.Empty(_processes.Launched);
        Assert.Empty(_tws.Sent);
    }

    [Fact]
    public void Preflight_problems_stop_the_start_before_anything_is_looked_at()
    {
        _machine.Properties = null;
        _port.Answering = true;

        var result = Run();

        Assert.Equal(StartOutcome.PreflightFailed, result.Outcome);
        Assert.Equal([Preflight.BridgeOff], result.Problems);
        Assert.Equal(0, _port.Asked);
        Assert.Equal(0, _loads);
    }

    [Fact]
    public void No_TWS_starts_one_and_logs_it_in_recorded_until_done()
    {
        _processes.OnStart = pid => LoginWindow(pid);
        _registry.OnRecord = record => Assert.Equal((Port, Started), record);

        var result = Run();

        Assert.Equal(StartOutcome.LoggedIn, result.Outcome);
        Assert.Equal(Started, result.TwsProcessId);
        Assert.Equal([@"C:\Jts\1051\tws1.exe"], _processes.Launched);
        Assert.Equal(["set 'Username' 12 chars", "set 'Password' 14 chars", "press 'Log In'"], _tws.Sent);
        Assert.Equal(1, _registry.Recorded);
        Assert.Empty(_registry.Mine);
        Assert.Equal(0, _registry.Held);
    }

    [Fact]
    public void One_Login_window_showing_is_taken_instead_of_starting_TWS()
    {
        LoginWindow(4242);

        var result = Run();

        Assert.Equal(StartOutcome.LoggedIn, result.Outcome);
        Assert.Equal(4242, result.TwsProcessId);
        Assert.Empty(_processes.Launched);
        Assert.Contains("press 'Log In'", _tws.Sent);
    }

    [Fact]
    public void One_Login_window_not_on_the_form_is_left_alone()
    {
        _tws.Add("Second Factor Authentication", "SunAwtFrame", TwsScreens.DeviceChoice, processId: 4242);

        var result = Run();

        Assert.Equal(StartOutcome.NotOnLoginForm, result.Outcome);
        Assert.Equal(4242, result.TwsProcessId);
        Assert.Empty(_processes.Launched);
        Assert.Empty(_tws.Sent);
    }

    [Fact]
    public void Several_Login_windows_are_refused()
    {
        LoginWindow(4242);
        LoginWindow(4343);

        var result = Run();

        Assert.Equal(StartOutcome.TooManyLoginWindows, result.Outcome);
        Assert.Empty(_processes.Launched);
        Assert.Empty(_tws.Sent);
    }

    [Fact]
    public void A_logged_in_TWS_of_this_mode_with_a_silent_port_is_not_logged_in_twice()
    {
        _tws.Add("U1234567 Interactive Brokers", "SunAwtFrame", processId: 4242);
        var start = _tws.Now;

        var result = Run();

        Assert.Equal(StartOutcome.ApiSilent, result.Outcome);
        Assert.Equal(4242, result.TwsProcessId);
        Assert.Equal(start + StartFlow.PortGrace, _tws.Now);
        Assert.Empty(_processes.Launched);
        Assert.Empty(_tws.Sent);
        Assert.DoesNotContain(_tws.Logged, line => line.Contains("U1234567"));
    }

    [Fact]
    public void A_logged_in_TWS_of_this_mode_whose_port_opens_soon_is_running_already()
    {
        _tws.Add("Interactive Brokers", "SunAwtFrame", processId: 4242);
        _tws.OnSleep = () => _port.Answering |= _tws.Now >= new DateTimeOffset(2026, 10, 28, 9, 0, 5, TimeSpan.Zero);

        Assert.Equal(StartOutcome.AlreadyRunning, Run().Outcome);
        Assert.Empty(_processes.Launched);
    }

    [Fact]
    public void A_logged_in_TWS_of_the_other_mode_is_no_reason_not_to_start()
    {
        _tws.Add("DU1234567 Interactive Brokers (Simulated Trading)", "SunAwtFrame", processId: 4242);
        _processes.OnStart = pid => LoginWindow(pid);

        var result = Run();

        Assert.Equal(StartOutcome.LoggedIn, result.Outcome);
        Assert.Equal(Started, result.TwsProcessId);
    }

    [Fact]
    public void Another_start_for_this_port_is_waited_for()
    {
        _registry.Others.Add(new StartRecord(Port, 4242, 99));
        var otherEnds = _tws.Now + TimeSpan.FromSeconds(20);
        _tws.OnSleep = () =>
        {
            if (_tws.Now < otherEnds)
                return;
            _registry.Others.Clear();
            _port.Answering = true;
        };

        var result = Run();

        Assert.Equal(StartOutcome.AlreadyRunning, result.Outcome);
        Assert.Empty(_processes.Launched);
        Assert.Empty(_tws.Sent);
    }

    [Fact]
    public void Another_start_for_this_port_that_never_ends_is_given_up_on()
    {
        _registry.Others.Add(new StartRecord(Port, 4242, 99));

        Assert.Equal(StartOutcome.StartInProgress, Run().Outcome);
        Assert.Empty(_processes.Launched);
    }

    [Fact]
    public void Another_start_for_another_port_keeps_its_Login_window()
    {
        LoginWindow(4242);
        _registry.Others.Add(new StartRecord(7497, 4242, 99));
        _processes.OnStart = pid => LoginWindow(pid);

        var result = Run();

        Assert.Equal(StartOutcome.LoggedIn, result.Outcome);
        Assert.Equal(Started, result.TwsProcessId);
        Assert.Equal(["set 'Username' 12 chars", "set 'Password' 14 chars", "press 'Log In'"], _tws.Sent);
    }

    [Fact]
    public void TWS_exiting_during_the_login_says_so()
    {
        _processes.OnStart = pid => _tws.Exit(pid);

        var result = Run();

        Assert.Equal(StartOutcome.TwsExited, result.Outcome);
        Assert.Equal(Started, result.TwsProcessId);
        Assert.Empty(_registry.Mine);
    }

    [Fact]
    public void Wait_api_reports_whether_the_port_answers_after_the_login()
    {
        _processes.OnStart = pid => LoginWindow(pid);
        Assert.Equal(StartOutcome.ApiSilent, Run(TimeSpan.FromSeconds(60)).Outcome);
    }

    [Fact]
    public void Wait_api_ends_once_the_port_answers()
    {
        _processes.OnStart = pid =>
        {
            LoginWindow(pid);
            _tws.OnSleep = () => _port.Answering |= _tws.TwsWindows().Any(w => w.Title == "Interactive Brokers");
        };

        var result = Run(TimeSpan.FromSeconds(60));

        Assert.Equal(StartOutcome.LoggedIn, result.Outcome);
        Assert.Contains("API answers on port 7496", result.Message);
    }

    [Fact]
    public void The_JSON_result_names_the_outcome_and_holds_no_secret()
    {
        _processes.OnStart = pid => LoginWindow(pid);
        var json = JsonResults.Start(Run(), TradingMode.Live, Port);

        Assert.Equal(
            """{"contract":1,"command":"start","outcome":"logged-in","message":"live TWS pid 8001 logged in.","mode":"live","port":7496,"twsPid":8001}""",
            json);
        Assert.DoesNotContain("liveuser", json);
    }

    sealed class Source(Func<TwsCredentials> load) : ICredentialSource
    {
        public string Description => "test source";

        public TwsCredentials Load() => load();
    }

    sealed class FakePort : IApiPort
    {
        public bool Answering { get; set; }
        public string? OwnerName { get; set; }
        public int Asked { get; private set; }

        public bool Answers(int port)
        {
            Assert.Equal(Port, port);
            Asked++;
            return Answering;
        }

        public string? Owner(int port) => OwnerName;
    }

    sealed class FakeProcesses(FakeTws tws) : ITwsProcesses
    {
        public List<string> Launched { get; } = [];

        /// <summary>What the started TWS does, given its pid.</summary>
        public Action<int>? OnStart { get; set; }

        public int Start(string launcher)
        {
            Launched.Add(launcher);
            OnStart?.Invoke(Started);
            return Started;
        }

        public Func<bool> HasExited(int processId) => () => tws.HasExited(processId);
    }

    sealed class FakeRegistry : IStartRegistry
    {
        public List<StartRecord> Others { get; } = [];
        public List<(int Port, int Tws)> Mine { get; } = [];
        public int Held { get; private set; }
        public int Recorded { get; private set; }
        public Action<(int Port, int Tws)>? OnRecord { get; set; }

        public IDisposable Lock()
        {
            Held++;
            return new Undo(() => Held--);
        }

        IReadOnlyList<StartRecord> IStartRegistry.Others() => [.. Others];

        public IDisposable Record(int port, int twsProcessId)
        {
            Assert.Equal(1, Held); // recorded before the lock is let go
            var record = (port, twsProcessId);
            Mine.Add(record);
            Recorded++;
            OnRecord?.Invoke(record);
            return new Undo(() => Mine.Remove(record));
        }

        sealed class Undo(Action undo) : IDisposable
        {
            public void Dispose() => undo();
        }
    }
}

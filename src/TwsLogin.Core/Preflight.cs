namespace tws_login_win;

/// <summary>What the preflight reads about this PC and Windows user. Nothing in it is secret.</summary>
public interface IMachine
{
    /// <summary>
    /// Running on the logged-on user's desktop. Not so in session 0, where a scheduled task set to <i>Run whether
    /// user is logged on or not</i> runs: TWS's windows there are never seen.
    /// </summary>
    bool InteractiveDesktop { get; }

    /// <summary>The user's <c>%USERPROFILE%\.accessibility.properties</c>, null when there is none.</summary>
    string? AccessibilityProperties();

    bool FileExists(string path);

    /// <summary>An environment variable; null when not set.</summary>
    string? Variable(string name);
}

/// <summary>
/// What must hold before TWS is started and logged in, checked without starting anything or reading a secret: for
/// <c>check</c> and the first step of <c>start</c>. Every problem is reported at once, each as one sentence saying what
/// to do. See docs/adr/0003-start-and-check-in-the-tool.md.
/// </summary>
public static class Preflight
{
    public const string NotInteractive =
        "not running on the logged-on user's desktop (a scheduled task set to 'Run whether user is logged on or not' runs "
        + "out of sight, where TWS's Login window is never seen): set the task to 'Run only when user is logged on'.";

    public const string BridgeOff =
        "the Java Access Bridge is not enabled for this Windows user: run jabswitch -enable (in TWS's jre\\bin) once, then "
        + "restart TWS.";

    public static IReadOnlyList<string> Problems(string credentials, TradingMode mode, string twsDir, IMachine machine)
    {
        var problems = new List<string>();
        if (!machine.InteractiveDesktop)
            problems.Add(NotInteractive);
        if (!AccessBridgeEnabled(machine.AccessibilityProperties()))
            problems.Add(BridgeOff);
        if (TwsLauncher.Problem(twsDir, machine.FileExists) is { } launcher)
            problems.Add(launcher);
        if (CredentialSources.Problem(credentials, mode, machine.Variable, machine.FileExists) is { } source)
            problems.Add(source);
        return problems;
    }

    /// <summary>
    /// Whether <c>jabswitch -enable</c> has been run: it writes
    /// <c>assistive_technologies=com.sun.java.accessibility.AccessBridge</c> to the user's
    /// <c>.accessibility.properties</c>. A TWS started before that still has no bridge until restarted; the login
    /// notices that itself.
    /// </summary>
    public static bool AccessBridgeEnabled(string? accessibilityProperties) =>
        accessibilityProperties is not null
        && accessibilityProperties.Split('\n').Select(static line => line.Trim()).Any(static line =>
            !line.StartsWith('#')
            && line.StartsWith("assistive_technologies", StringComparison.Ordinal)
            && line.Contains("com.sun.java.accessibility.AccessBridge", StringComparison.Ordinal));
}

/// <summary>This PC and Windows user, as the preflight reads them.</summary>
sealed class WindowsMachine : IMachine
{
    public bool InteractiveDesktop =>
        Environment.UserInteractive && System.Diagnostics.Process.GetCurrentProcess().SessionId != 0;

    public string? AccessibilityProperties()
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".accessibility.properties");
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public bool FileExists(string path) => File.Exists(path);

    public string? Variable(string name) => Environment.GetEnvironmentVariable(name);
}

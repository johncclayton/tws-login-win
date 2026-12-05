using tws_login_win;
using Xunit;

namespace tws_login_win.Tests;

/// <summary>This PC and user as a test sets them up: by default everything a start needs is in place.</summary>
sealed class FakeMachine : IMachine
{
    public bool InteractiveDesktop { get; set; } = true;

    public string? Properties { get; set; } = "assistive_technologies=com.sun.java.accessibility.AccessBridge\r\n";

    public HashSet<string> Files { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        @"C:\Jts\1051\tws1.exe", @"C:\Jts\live.ini", @"C:\Tools\op.exe",
    };

    public Dictionary<string, string> Variables { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PATH"] = @"C:\Windows;C:\Tools",
        ["TWS_LOGIN_PAPER_1PASSWORD_ITEM"] = "op://Brokerage/tws-paper",
    };

    public string? AccessibilityProperties() => Properties;

    public bool FileExists(string path) => Files.Contains(path);

    public string? Variable(string name) => Variables.GetValueOrDefault(name);
}

/// <summary>
/// The preflight of <c>check</c> and <c>start</c>: every problem at once, each saying what to do, without starting
/// anything or reading a secret.
/// </summary>
public class PreflightTests
{
    readonly FakeMachine _machine = new();

    IReadOnlyList<string> Problems(string credentials = @"C:\Jts\live.ini", TradingMode mode = TradingMode.Live,
        string twsDir = @"C:\Jts\1051") => Preflight.Problems(credentials, mode, twsDir, _machine);

    [Fact]
    public void Nothing_missing_is_no_problem()
    {
        Assert.Empty(Problems());
        Assert.Empty(Problems("paper", TradingMode.Paper));
        Assert.Empty(Problems("op://Brokerage/tws-live", TradingMode.Live));
    }

    [Fact]
    public void Every_problem_is_reported_at_once()
    {
        _machine.InteractiveDesktop = false;
        _machine.Properties = null;

        Assert.Equal([Preflight.NotInteractive, Preflight.BridgeOff,
                      @"no tws1.exe or tws.exe in 'C:\Jts\9999': --tws-dir must be the full path of TWS's version folder, e.g. C:\Jts\1051.",
                      @"the ini file 'C:\Jts\nowhere.ini' does not exist."],
            Problems(@"C:\Jts\nowhere.ini", twsDir: @"C:\Jts\9999"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#assistive_technologies=com.sun.java.accessibility.AccessBridge")]
    [InlineData("screen_magnifier_present=true")]
    public void Bridge_not_enabled_is_a_problem(string? properties)
    {
        _machine.Properties = properties;

        Assert.Equal([Preflight.BridgeOff], Problems());
    }

    [Fact]
    public void Tws_exe_is_found_when_there_is_no_tws1_exe()
    {
        _machine.Files.Remove(@"C:\Jts\1051\tws1.exe");
        _machine.Files.Add(@"C:\Jts\1051\tws.exe");

        Assert.Empty(Problems());
        Assert.Equal(@"C:\Jts\1051\tws.exe", TwsLauncher.Find(@"C:\Jts\1051", _machine.FileExists));
    }

    [Fact]
    public void Tws1_exe_is_preferred_and_started_as_the_shortcut_does()
    {
        _machine.Files.Add(@"C:\Jts\1051\tws.exe");
        var launcher = TwsLauncher.Find(@"C:\Jts\1051\", _machine.FileExists);

        Assert.Equal(@"C:\Jts\1051\tws1.exe", launcher);
        var start = TwsLauncher.StartInfo(launcher!);
        Assert.Equal(@"C:\Jts\1051", start.WorkingDirectory);
        Assert.Equal([@"-J-DjtsConfigDir=C:\Jts\1051"], start.ArgumentList);
    }

    [Fact]
    public void A_relative_tws_folder_is_a_problem()
    {
        _machine.Files.Add(@"1051\tws1.exe");

        Assert.Single(Problems(twsDir: "1051"));
    }

    [Theory]
    [InlineData("paper", TradingMode.Live, "the credentials 'paper' are for paper trading, but the mode is live.")]
    [InlineData("live", TradingMode.Live, "TWS_LOGIN_LIVE_1PASSWORD_ITEM is not set; set it to the op://vault/item for live logins.")]
    [InlineData("op://Brokerage", TradingMode.Live, "'op://Brokerage' is not a 1Password item reference of the form op://vault/item.")]
    [InlineData("op://Brokerage//", TradingMode.Live, "'op://Brokerage//' is not a 1Password item reference of the form op://vault/item.")]
    [InlineData("live.ini", TradingMode.Live, "'live.ini' is not live, paper, op://vault/item or the full path of an ini file.")]
    public void Credentials_that_cannot_work_are_a_problem(string credentials, TradingMode mode, string problem)
    {
        Assert.Equal([problem], Problems(credentials, mode));
    }

    [Fact]
    public void The_1Password_item_named_by_the_variable_is_checked_too()
    {
        _machine.Variables["TWS_LOGIN_PAPER_1PASSWORD_ITEM"] = "op://just-a-vault";

        Assert.Equal(
            ["TWS_LOGIN_PAPER_1PASSWORD_ITEM's value 'op://just-a-vault' is not a 1Password item reference of the form op://vault/item."],
            Problems("paper", TradingMode.Paper));
    }

    [Fact]
    public void A_1Password_item_needs_op_in_a_fully_qualified_PATH_folder()
    {
        _machine.Variables["PATH"] = @"C:\Windows;.\Tools;Tools";
        _machine.Files.Add(@".\Tools\op.exe");

        Assert.Equal(
            ["the 1Password CLI 'op.exe' is not in any fully qualified folder on PATH: install it, or add its folder to PATH."],
            Problems("paper", TradingMode.Paper));
        Assert.Empty(Problems()); // an ini file needs no op
    }
}

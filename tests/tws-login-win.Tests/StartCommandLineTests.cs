using tws_login_win;
using Xunit;

namespace tws_login_win.Tests;

/// <summary>The command line of <c>start</c> and <c>check</c>, and the options they brought.</summary>
public class StartCommandLineTests
{
    static CommandLine Parse(string command) => CommandLine.Parse(command.Split(' '));

    [Fact]
    public void Start_takes_its_folder_port_and_api_wait()
    {
        var line = Parse(@"start op://Brokerage/tws-live --mode live --tws-dir C:\Jts\1051 --port 7600 --wait-api 90 --json --log C:\logs\live.log");

        Assert.Equal(["start", "op://Brokerage/tws-live"], line.Args);
        Assert.Equal(TradingMode.Live, line.StartMode());
        Assert.Equal(@"C:\Jts\1051", line.TwsDir);
        Assert.Equal(7600, line.StartPort());
        Assert.Equal(TimeSpan.FromSeconds(90), line.WaitApi);
        Assert.True(line.Json);
        Assert.Equal(@"C:\logs\live.log", line.LogFile);
    }

    [Theory]
    [InlineData(@"start paper --tws-dir C:\Jts\1051", TradingMode.Paper, 7497)]
    [InlineData(@"check LIVE --tws-dir C:\Jts\1051", TradingMode.Live, 7496)]
    [InlineData(@"check C:\Jts\x.ini --mode paper --tws-dir C:\Jts\1051", TradingMode.Paper, 7497)]
    public void The_mode_comes_from_live_or_paper_and_the_port_from_the_mode(string command, TradingMode mode, int port)
    {
        var line = Parse(command);

        Assert.Equal(mode, line.StartMode());
        Assert.Equal(port, line.StartPort());
    }

    [Theory]
    [InlineData(@"start paper")]
    [InlineData(@"start --tws-dir C:\Jts\1051")]
    [InlineData(@"start paper live --tws-dir C:\Jts\1051")]
    [InlineData(@"start C:\Jts\x.ini --tws-dir C:\Jts\1051")]
    [InlineData(@"start paper --tws-dir")]
    [InlineData(@"start paper --tws-dir C:\Jts\1051 --port 0")]
    [InlineData(@"start paper --tws-dir C:\Jts\1051 --port 65536")]
    [InlineData(@"start paper --tws-dir C:\Jts\1051 --wait-api 0")]
    [InlineData(@"start paper --tws-dir C:\Jts\1051 --pid 4242")]
    [InlineData(@"check paper --tws-dir C:\Jts\1051 --wait-api 30")]
    [InlineData(@"login paper --tws-dir C:\Jts\1051")]
    [InlineData(@"login paper --port 7497")]
    [InlineData(@"login paper --json")]
    [InlineData(@"login-windows --json")]
    [InlineData(@"start paper --tws-dir C:\Jts\1051 --log")]
    [InlineData(@"start paper --tws-dir C:\Jts\1051 --log --json")]
    public void Bad_start_and_check_lines_are_usage_errors(string command)
    {
        Assert.Throws<FormatException>(() => Parse(command));
    }

    [Fact]
    public void Json_and_log_work_for_check_creds_and_log_for_login()
    {
        Assert.True(Parse("check-creds paper --json").Json);
        Assert.Equal(@"C:\logs\x.log", Parse(@"login paper --log C:\logs\x.log").LogFile);
    }
}

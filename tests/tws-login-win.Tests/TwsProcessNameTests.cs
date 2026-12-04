using tws_login_win;
using Xunit;

namespace tws_login_win.Tests;

/// <summary>Which process names count as TWS: "tws" and then only digits, so never tws-login-win itself.</summary>
public class TwsProcessNameTests
{
    [Theory]
    [InlineData("tws")]
    [InlineData("tws1")]
    [InlineData("TWS")]
    [InlineData("Tws12")]
    public void Tws_and_tws_with_digits_count(string name) => Assert.True(Win32Desktop.IsTwsProcessName(name));

    [Theory]
    [InlineData("tws-login-win")]
    [InlineData("twsx")]
    [InlineData("tws1a")]
    [InlineData("ibgateway")]
    [InlineData("tw")]
    [InlineData("")]
    public void Other_names_do_not(string name) => Assert.False(Win32Desktop.IsTwsProcessName(name));
}

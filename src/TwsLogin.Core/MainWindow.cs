namespace tws_login_win;

/// <summary>
/// TWS's main window, which shows once it is logged in. Its title holds the account number, so it is only ever read
/// here, never logged.
/// </summary>
public static class MainWindow
{
    public static bool Is(TwsWindow window) =>
        window.IsFrame && window.Title.Contains("Interactive Brokers", StringComparison.Ordinal);

    /// <summary>The mode a main window is logged in for: a paper account's title says "Simulated Trading".</summary>
    public static TradingMode Mode(TwsWindow window) =>
        window.Title.Contains("Simulated Trading", StringComparison.OrdinalIgnoreCase) ? TradingMode.Paper : TradingMode.Live;
}

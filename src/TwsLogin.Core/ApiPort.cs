using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace tws_login_win;

/// <summary>
/// TWS's API port on this PC. TWS keeps its settings, the port among them, per IBKR user, and opens the port only
/// once logged in: a port that answers means its account is logged in here. Nothing is ever sent on it.
/// </summary>
public interface IApiPort
{
    /// <summary>Whether a connection to 127.0.0.1:<paramref name="port"/> is accepted within a second; it is closed at once.</summary>
    bool Answers(int port);

    /// <summary>The process listening on the port, as "name (pid n)", for logs only; null when it cannot be told.</summary>
    string? Owner(int port);
}

public static class ApiPorts
{
    /// <summary>TWS's defaults: 7497 for paper, 7496 for live.</summary>
    public static int Default(TradingMode mode) => mode == TradingMode.Paper ? 7497 : 7496;
}

sealed class TcpApiPort : IApiPort
{
    static readonly TimeSpan ConnectLimit = TimeSpan.FromSeconds(1);

    public bool Answers(int port)
    {
        using var client = new TcpClient();
        try
        {
            return client.ConnectAsync(IPAddress.Loopback, port).Wait(ConnectLimit) && client.Connected;
        }
        catch (AggregateException ex) when (ex.InnerException is SocketException)
        {
            return false;
        }
    }

    public string? Owner(int port)
    {
        if (ListeningProcess(port) is not { } pid)
            return null;
        try
        {
            using var process = Process.GetProcessById(pid);
            return $"{process.ProcessName} (pid {pid})";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return $"pid {pid}";
        }
    }

    const int AfInet = 2, AfInet6 = 23, TcpTableOwnerPidListener = 3;

    [DllImport("iphlpapi.dll")]
    static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int addressFamily, int tableClass, int reserved);

    /// <summary>The process listening on the port, over IPv4 or IPv6; null when none or the table cannot be read.</summary>
    static int? ListeningProcess(int port)
    {
        // Rows: MIB_TCPROW_OWNER_PID (24 bytes: port at 8, pid at 20) and MIB_TCP6ROW_OWNER_PID (56 bytes: port at
        // 20, pid at 52), after the row count. Ports are in network byte order, in the low 16 bits.
        foreach (var (family, rowSize, portAt, pidAt) in new[] { (AfInet, 24, 8, 20), (AfInet6, 56, 20, 52) })
        {
            int size = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref size, false, family, TcpTableOwnerPidListener, 0);
            if (size <= 0)
                continue;
            var table = Marshal.AllocHGlobal(size);
            try
            {
                if (GetExtendedTcpTable(table, ref size, false, family, TcpTableOwnerPidListener, 0) != 0)
                    continue;
                var rows = Marshal.ReadInt32(table);
                for (int i = 0; i < rows; i++)
                {
                    var row = table + 4 + i * rowSize;
                    var raw = (ushort)Marshal.ReadInt32(row + portAt);
                    if ((ushort)IPAddress.NetworkToHostOrder((short)raw) == port)
                        return Marshal.ReadInt32(row + pidAt);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(table);
            }
        }
        return null;
    }
}

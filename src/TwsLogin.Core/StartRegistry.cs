using System.Diagnostics;

namespace tws_login_win;

/// <summary>
/// A <c>start</c> under way: the API port it starts TWS for, the TWS it is logging in (null until chosen), and the
/// tws-login-win process doing it.
/// </summary>
public sealed record StartRecord(int Port, int? TwsProcessId, int OwnerProcessId);

/// <summary>
/// The starts under way on this desktop, whichever process runs them (the overlay, scheduled tasks, a console), so two
/// starts never pick the same Login window, nor start two TWS for one port.
/// </summary>
public interface IStartRegistry
{
    /// <summary>
    /// Held while a start looks at the desktop and chooses its TWS, until <see cref="Record"/> has recorded it: one start
    /// at a time chooses; the logins themselves overlap.
    /// </summary>
    IDisposable Lock();

    /// <summary>The starts under way now, other than this process's. A record whose process has gone is dropped.</summary>
    IReadOnlyList<StartRecord> Others();

    /// <summary>Records this process's start, for <paramref name="port"/> with TWS <paramref name="twsProcessId"/>, until disposed.</summary>
    IDisposable Record(int port, int twsProcessId);
}

/// <summary>
/// Starts recorded as files in <c>%LOCALAPPDATA%\tws-login-win\starts</c>, one per process, and a mutex per Windows
/// session: a TWS's windows can only be seen in its own session.
/// </summary>
sealed class FileStartRegistry(string folder) : IStartRegistry
{
    const string MutexName = @"Local\tws-login-win-start";

    public static FileStartRegistry ForUser() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "tws-login-win", "starts"));

    public IDisposable Lock()
    {
        var mutex = new Mutex(false, MutexName);
        try
        {
            mutex.WaitOne();
        }
        catch (AbandonedMutexException)
        {
            // Its holder died while choosing; the records say what it had recorded.
        }
        return new Release(() =>
        {
            mutex.ReleaseMutex();
            mutex.Dispose();
        });
    }

    public IReadOnlyList<StartRecord> Others()
    {
        if (!Directory.Exists(folder))
            return [];
        var records = new List<StartRecord>();
        foreach (var file in Directory.EnumerateFiles(folder, "*.start"))
        {
            string[] fields;
            try
            {
                fields = File.ReadAllText(file).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            }
            catch (IOException)
            {
                continue; // being written or removed
            }
            if (fields is [var port, var tws, var owner, var started]
                && int.TryParse(port, out var p) && int.TryParse(owner, out var o) && long.TryParse(started, out var s))
            {
                if (o == Environment.ProcessId)
                    continue;
                if (StartTicks(o) == s)
                {
                    records.Add(new StartRecord(p, int.TryParse(tws, out var t) ? t : null, o));
                    continue;
                }
            }
            TryDelete(file); // its process has gone (or the pid was reused), or the file is not a record
        }
        return records;
    }

    public IDisposable Record(int port, int twsProcessId)
    {
        Directory.CreateDirectory(folder);
        var owner = Environment.ProcessId;
        var file = Path.Combine(folder, $"{owner}.start");
        File.WriteAllText(file, $"{port} {twsProcessId} {owner} {StartTicks(owner)}");
        return new Release(() => TryDelete(file));
    }

    /// <summary>When the process started, so a reused pid is not taken for it; null when it is not running.</summary>
    static long? StartTicks(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.StartTime.ToUniversalTime().Ticks;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    sealed class Release(Action release) : IDisposable
    {
        bool _done;

        public void Dispose()
        {
            if (_done)
                return;
            _done = true;
            release();
        }
    }
}

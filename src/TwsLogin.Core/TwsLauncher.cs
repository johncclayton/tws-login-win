using System.Diagnostics;

namespace tws_login_win;

/// <summary>
/// Starting TWS from its version folder (e.g. <c>C:\Jts\1051</c>) as its installer's shortcut does: the launcher,
/// in that folder, told to keep its settings (<c>jts.ini</c> and the per-user folders) in that same folder.
/// </summary>
public static class TwsLauncher
{
    /// <summary>
    /// The launcher's names, preferred first. 10.51's installer and its updates leave only <c>tws1.exe</c>; older
    /// versions' shortcuts name <c>tws.exe</c>.
    /// </summary>
    static readonly string[] Names = ["tws1.exe", "tws.exe"];

    /// <summary>The launcher in <paramref name="folder"/>, or null when there is none or the folder is not a full path.</summary>
    public static string? Find(string folder, Func<string, bool> fileExists)
    {
        try
        {
            return Path.IsPathFullyQualified(folder)
                ? Names.Select(name => Path.Combine(Path.GetFullPath(folder), name)).FirstOrDefault(fileExists)
                : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>Why <paramref name="folder"/> is not a TWS folder; null when it is.</summary>
    public static string? Problem(string folder, Func<string, bool> fileExists) =>
        Find(folder, fileExists) is not null
            ? null
            : $"no tws1.exe or tws.exe in '{folder}': --tws-dir must be the full path of TWS's version folder, e.g. C:\\Jts\\1051.";

    /// <summary>What the shortcut runs for <paramref name="launcher"/>.</summary>
    public static ProcessStartInfo StartInfo(string launcher)
    {
        var folder = Path.GetDirectoryName(launcher)!;
        var start = new ProcessStartInfo(launcher) { UseShellExecute = false, WorkingDirectory = folder };
        start.ArgumentList.Add($"-J-DjtsConfigDir={folder}");
        return start;
    }
}

/// <summary>Starts TWS processes and follows them.</summary>
public interface ITwsProcesses
{
    /// <summary>Starts <paramref name="launcher"/> as <see cref="TwsLauncher.StartInfo"/> says; its process id.</summary>
    int Start(string launcher);

    /// <summary>Whether process <paramref name="processId"/> has exited; cheap, asked often.</summary>
    Func<bool> HasExited(int processId);
}

sealed class Win32TwsProcesses : ITwsProcesses
{
    public int Start(string launcher)
    {
        using var process = Process.Start(TwsLauncher.StartInfo(launcher))
            ?? throw new LoginAbortedException($"{launcher} did not start.");
        return process.Id;
    }

    public Func<bool> HasExited(int processId) => Win32Process.HasExited(processId);
}

using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace tws_login_win;

/// <summary>
/// The one JSON object <c>--json</c> writes to stdout (the log goes to stderr): how <c>start</c>, <c>check</c> or
/// <c>check-creds</c> ended, for launchers to read instead of log text. Fields are only ever added; a change that
/// would break a reader raises <see cref="Contract"/>. No secret is ever in it. See the README's "JSON results".
/// </summary>
public static class JsonResults
{
    public const int Contract = 1;

    public static string Start(StartResult result, TradingMode? mode, int? port) => Write("start", StartResult.Name(result.Outcome), result.Message, w =>
    {
        if (mode is { } m)
            w.WriteString("mode", Name(m));
        if (port is { } p)
            w.WriteNumber("port", p);
        if (result.TwsProcessId is { } pid)
            w.WriteNumber("twsPid", pid);
        if (result.PortOwner is { } owner)
            w.WriteString("portOwner", owner);
        Problems(w, result.Problems);
    });

    /// <summary><c>check</c>: <c>ok</c>, or <c>preflight-failed</c> with the problems.</summary>
    public static string Check(IReadOnlyList<string> problems, TradingMode mode, int port) =>
        Write("check", problems.Count == 0 ? "ok" : "preflight-failed",
            problems.Count == 0 ? $"ready to start {Name(mode)} TWS." : string.Join(" ", problems), w =>
            {
                w.WriteString("mode", Name(mode));
                w.WriteNumber("port", port);
                Problems(w, problems);
            });

    /// <summary><c>check-creds</c>: <c>ok</c> with the mode and whether a one-time code comes with them, or <c>failed</c>.</summary>
    public static string CheckCreds(TwsCredentials credentials, string message) =>
        Write("check-creds", "ok", message, w =>
        {
            w.WriteString("mode", Name(credentials.Mode));
            w.WriteBoolean("hasCode", credentials.OneTimeCode is not null);
        });

    /// <summary>Any command that stopped before it had a result of its own: <c>failed</c> and why.</summary>
    public static string Failed(string command, string message) => Write(command, "failed", message, _ => { });

    static string Write(string command, string outcome, string message, Action<Utf8JsonWriter> details)
    {
        using var buffer = new MemoryStream();
        // Relaxed escaping: ' stays readable; the JSON is never put in HTML.
        using (var w = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            w.WriteNumber("contract", Contract);
            w.WriteString("command", command);
            w.WriteString("outcome", outcome);
            w.WriteString("message", message);
            details(w);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    static void Problems(Utf8JsonWriter w, IReadOnlyList<string> problems)
    {
        if (problems.Count == 0)
            return;
        w.WriteStartArray("problems");
        foreach (var problem in problems)
            w.WriteStringValue(problem);
        w.WriteEndArray();
    }

    static string Name(TradingMode mode) => mode.ToString().ToLowerInvariant();
}

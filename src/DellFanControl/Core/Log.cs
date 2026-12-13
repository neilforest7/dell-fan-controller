using System;
using System.IO;

namespace DellFanControl;

/// <summary>Simple file + in-memory logger. Never throws.</summary>
internal static class Log
{
    private static readonly object Gate = new();

    public static string Dir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DellFanControl", "logs");

    /// <summary>Raised on the calling thread for every log line.</summary>
    public static event Action<string> Line;

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception ex = null)
        => Write("ERR ", ex == null ? message : $"{message} :: {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string message)
    {
        var now = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8));
        string line = $"{now:HH:mm:ss} SGT [{level}] {message}";
        try { Line?.Invoke(line); } catch { /* UI gone */ }

        try
        {
            Directory.CreateDirectory(Dir);
            File.AppendAllText(Path.Combine(Dir, $"app-{now:yyyyMMdd}.log"), line + Environment.NewLine);
        }
        catch { /* disk full / locked: ignore */ }
    }
}

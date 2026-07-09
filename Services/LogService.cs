using System;
using System.IO;

namespace DiceWidget.Services;

/// Tiny best-effort debug log, written right next to the exe (same folder
/// as settings.json and crash.log). Ported from the Tarkov Clock Widget's
/// LogService - exists so problems like "settings aren't being remembered"
/// or "the update check isn't finding anything" are visible instead of
/// silent, instead of only ever hearing about it from Dirk after the fact.
///
/// The Tarkov Clock Widget's exact same logger caught a real bug this way:
/// AppContext.BaseDirectory points somewhere like
/// C:\Users\<name>\AppData\Local\Temp\... instead of next to the actual exe
/// if the widget is launched straight out of a zip without extracting first
/// - which silently breaks settings/position persistence. Worth remembering
/// if Dirk ever reports "it's not saving my box position" again.
public static class LogService
{
    private static readonly string LogPath = Path.Combine(AppContext.BaseDirectory, "widget.log");
    private static readonly object Lock = new();

    public static void Log(string message)
    {
        try
        {
            lock (Lock)
            {
                File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Best-effort only. If we can't write the log, there's nothing
            // more useful to do about it here.
        }
    }
}

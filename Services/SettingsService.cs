using System;
using System.IO;
using System.Text.Json;

namespace DiceWidget.Services;

/// Everything the widget remembers between launches - currently just where
/// the Dice Box was left. Individual dice are NOT persisted (they're
/// spawned fresh each launch, same as before); this only covers the one
/// window that's meant to feel like a permanent fixture on the desktop,
/// same idea as the Tarkov Clock Widget remembering its own position.
public class AppSettings
{
    public double? BoxLeft { get; set; }
    public double? BoxTop { get; set; }
}

public static class SettingsService
{
    // Next to the exe, same place crash.log and widget.log live - keeps the
    // whole app portable (no installer, no registry, no AppData) and easy
    // to wipe by just deleting a file if something ever gets stuck.
    private static readonly string SettingsPath = Path.Combine(AppContext.BaseDirectory, "settings.json");

    /// Returns null if there's no settings file yet (first run) or it
    /// couldn't be read/parsed - callers should fall back to default
    /// placement in either case, never crash over a settings problem.
    public static AppSettings? Load()
    {
        // Logged first and unconditionally - this is the single most useful
        // line in widget.log for diagnosing "it doesn't remember my box
        // position" reports, since it shows exactly where the app thinks it
        // should be reading from. (The Tarkov Clock Widget caught a real bug
        // this way: launching straight out of a zip without extracting first
        // makes Windows run it from a temp folder, so it was reading/writing
        // settings somewhere that gets wiped, not next to the actual exe.)
        LogService.Log($"Settings: looking for '{SettingsPath}'");

        try
        {
            if (!File.Exists(SettingsPath))
            {
                LogService.Log("Settings: no settings.json found, using defaults");
                return null;
            }

            string json = File.ReadAllText(SettingsPath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json);

            if (settings == null)
            {
                LogService.Log("Settings: settings.json existed but deserialized to null, using defaults");
                return null;
            }

            LogService.Log($"Settings: loaded OK (BoxLeft={settings.BoxLeft}, BoxTop={settings.BoxTop})");
            return settings;
        }
        catch (Exception ex)
        {
            LogService.Log($"Settings: load FAILED - {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsPath, json);
            LogService.Log($"Settings: saved OK (BoxLeft={settings.BoxLeft}, BoxTop={settings.BoxTop}) -> '{SettingsPath}'");
        }
        catch (Exception ex)
        {
            // Best-effort save. If the folder is read-only or locked, the
            // widget should still run fine, it just won't remember its
            // position next time.
            LogService.Log($"Settings: save FAILED - {ex.GetType().Name}: {ex.Message}");
        }
    }
}

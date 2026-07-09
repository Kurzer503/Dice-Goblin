using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace DiceWidget.Services;

public class UpdateInfo
{
    public required string Version { get; init; }
    public required string DownloadUrl { get; init; }
}

/// Fully automatic self-update, ported directly from the Tarkov Clock
/// Widget's UpdateService (same mechanism, same GitHub Releases approach) -
/// just repointed at Dice Widget's own repo/exe name.
///
/// Repo confirmed by Dirk: https://github.com/Kurzer503/Dice-Goblin (the
/// widget's public/display name is "Dice Goblin" - the repo, releases, and
/// packaged zip all use that name now; the internal project/exe stays
/// "DiceWidget" per Dirk's earlier call to keep the codebase name as-is).
///
/// Each release published there should be tagged with the new version (e.g.
/// "v1.1.0" - the leading "v" is optional, stripped either way) and have
/// the built single-file exe attached as a release asset named EXACTLY
/// "DiceWidget.exe" - that's the filename this looks for among the
/// release's assets.
public static class UpdateService
{
    private const string ReleasesApiUrl =
        "https://api.github.com/repos/Kurzer503/Dice-Goblin/releases/latest";

    private const string AssetName = "DiceWidget.exe";

    private static readonly HttpClient Http = new HttpClient
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    static UpdateService()
    {
        // The GitHub API rejects requests with no User-Agent header
        // (returns 403), so this has to be set explicitly - HttpClient
        // doesn't send one by default.
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("DiceWidget-UpdateChecker");
        Http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    /// Returns null if no update is available, the check failed, the
    /// release's tag isn't a parseable version, or it doesn't have a
    /// matching asset - a failed check just means "try again next time,"
    /// not a crash or a user-facing error.
    public static async Task<UpdateInfo?> CheckForUpdateAsync(string currentVersion)
    {
        try
        {
            var json = await Http.GetStringAsync(ReleasesApiUrl);
            var release = JsonSerializer.Deserialize<GitHubRelease>(json);

            if (release?.TagName == null || release.Assets == null)
            {
                LogService.Log("Update: no release/assets found in API response");
                return null;
            }

            var tag = release.TagName.TrimStart('v', 'V');
            if (!Version.TryParse(tag, out var latest))
            {
                LogService.Log($"Update: couldn't parse release tag '{release.TagName}' as a version");
                return null;
            }
            if (!Version.TryParse(currentVersion, out var current))
            {
                LogService.Log($"Update: couldn't parse current version '{currentVersion}'");
                return null;
            }
            if (latest <= current)
            {
                LogService.Log($"Update: up to date (current v{current}, latest v{latest})");
                return null;
            }

            var asset = release.Assets.FirstOrDefault(a =>
                string.Equals(a.Name, AssetName, StringComparison.OrdinalIgnoreCase));
            if (asset?.BrowserDownloadUrl == null)
            {
                LogService.Log($"Update: v{tag} found but no asset named '{AssetName}' on the release");
                return null;
            }

            LogService.Log($"Update: v{tag} available (current v{current})");
            return new UpdateInfo { Version = tag, DownloadUrl = asset.BrowserDownloadUrl };
        }
        catch (Exception ex)
        {
            LogService.Log($"Update: check FAILED - {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    /// Downloads the new exe next to the current one, then writes and
    /// launches a tiny batch helper that:
    ///   1. waits for THIS process (DiceWidget.exe) to fully exit - required
    ///      because Windows won't let a running exe overwrite its own file
    ///      out from under itself;
    ///   2. swaps the new exe into place;
    ///   3. relaunches it;
    ///   4. deletes itself.
    /// The caller must shut the app down right after this returns true, so
    /// the file lock actually releases and step 1 can finish.
    public static async Task<bool> DownloadAndPrepareUpdateAsync(string downloadUrl)
    {
        try
        {
            var exeDir = AppContext.BaseDirectory;
            var currentExePath = Path.Combine(exeDir, AssetName);
            var newExePath = Path.Combine(exeDir, "DiceWidget.new.exe");
            var helperScriptPath = Path.Combine(exeDir, "update_helper.bat");

            var bytes = await Http.GetByteArrayAsync(downloadUrl);
            await File.WriteAllBytesAsync(newExePath, bytes);

            var script =
                "@echo off\r\n" +
                ":wait\r\n" +
                $"tasklist /fi \"imagename eq {AssetName}\" | find /i \"{AssetName}\" >nul\r\n" +
                "if not errorlevel 1 (\r\n" +
                "  timeout /t 1 /nobreak >nul\r\n" +
                "  goto wait\r\n" +
                ")\r\n" +
                $"move /y \"{newExePath}\" \"{currentExePath}\" >nul\r\n" +
                $"start \"\" \"{currentExePath}\"\r\n" +
                "del \"%~f0\"\r\n";

            await File.WriteAllTextAsync(helperScriptPath, script);

            LogService.Log($"Update: downloaded, launching swap helper -> '{helperScriptPath}'");

            // UseShellExecute=false + CreateNoWindow=true is what actually
            // suppresses the console window here - launching a .bat directly
            // with UseShellExecute=true still flashes a console on some
            // Windows versions regardless of WindowStyle.
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{helperScriptPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });

            return true;
        }
        catch (Exception ex)
        {
            LogService.Log($"Update: download/prep FAILED - {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    private class GitHubRelease
    {
        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("assets")]
        public List<GitHubAsset>? Assets { get; set; }
    }

    private class GitHubAsset
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("browser_download_url")]
        public string? BrowserDownloadUrl { get; set; }
    }
}

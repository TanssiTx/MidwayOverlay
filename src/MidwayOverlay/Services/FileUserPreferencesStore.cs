using System.Diagnostics;
using System.Text.Json;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

public sealed class FileUserPreferencesStore(string? path = null) : IUserPreferencesStore
{
    internal static string AppDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MidwayOverlay");
    private readonly string _path = Path.GetFullPath(path ?? Path.Combine(AppDirectory, "user_prefs.json"));

    public UserOverlayPrefs Load()
    {
        try
        {
            using var input = File.OpenRead(_path);
            var prefs = JsonSerializer.Deserialize(input, OverlayJsonContext.Default.UserOverlayPrefs);
            if (prefs?.CraftedAntiqueKeys is null || prefs.PinnedEquipmentKeys is null ||
                !Enum.IsDefined(prefs.AnchorSide) || prefs.PinnedEquipmentKeys.Any(string.IsNullOrWhiteSpace) ||
                prefs.CraftedAntiqueKeys.Any(string.IsNullOrWhiteSpace))
                throw new JsonException("偏好格式不完整。");
            if (prefs.Style is not null) prefs = prefs with { Style = prefs.Style.Normalize() };
            if (prefs.PrefsVersion < UserOverlayPrefs.CurrentVersion &&
                prefs.WindowSizes is { DrawerHeight: OverlayWindowSizes.FallbackDrawerHeight } legacySizes)
                prefs = prefs with { WindowSizes = legacySizes with { DrawerHeight = 0 } };
            return prefs;
        }
        catch (FileNotFoundException) { return UserOverlayPrefs.Default; }
        catch (DirectoryNotFoundException) { return UserOverlayPrefs.Default; }
        catch (JsonException)
        {
            string backup = $"{_path}.corrupt-{Guid.NewGuid():N}";
            File.Move(_path, backup);
            Trace.TraceWarning($"偏好文件已损坏，原件已保存在 {backup}。");
            return UserOverlayPrefs.Default;
        }
    }

    public void Save(UserOverlayPrefs prefs)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        string temp = $"{_path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, prefs, OverlayJsonContext.Default.UserOverlayPrefs);
                output.Flush(flushToDisk: true);
            }
            File.Move(temp, _path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }
}

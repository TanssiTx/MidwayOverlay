using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MidwayOverlay.Services;

public enum GsiConfigState
{
    DotaNotFound = 0,
    NotInstalled = 1,
    TokenMismatch = 2,
    NeedsUpgrade = 3,
    Installed = 4,
}

public static partial class GsiConfigInstaller
{
    public const string LaunchOption = "-gamestateintegration";
    private const string ConfigName = "gamestate_integration_midway.cfg";

    // 每个 Windows 用户有自己的固定令牌。配置内容和令牌均不进入日志。
    public static string GetOrCreateToken(string directory)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "gsi.token");
        if (!File.Exists(path))
        {
            string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            try { WriteNew(path, token, overwrite: false); }
            catch (IOException) when (File.Exists(path)) { /* 另一实例已先写入。 */ }
        }
        string saved = File.ReadAllText(path).Trim();
        if (saved.Length != 64 || !saved.All(char.IsAsciiHexDigit))
            throw new InvalidDataException("本机联动令牌损坏。请先移走 gsi.token 和原联动配置，再重新启用。");
        return saved;
    }

    public static string? FindSteamRoot()
    {
        if (!OperatingSystem.IsWindows()) return null;
        foreach(var (key,value) in new[]{
                    (@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath"),
                    (@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam","InstallPath"),
                    (@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam","InstallPath") })
            if(Registry.GetValue(key,value,null) is string path && Path.IsPathFullyQualified(path) &&
                Directory.Exists(Path.Combine(path,"steamapps")))return path;
        return null;
    }

    internal static uint? ActiveSteamAccount() => OperatingSystem.IsWindows() &&
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess", "ActiveUser", null) is int id && id != 0
        ? unchecked((uint)id) : null;

    // 只读当前桌面账号的 570 启动项；不修改 localconfig.vdf，不把其他启动参数写入诊断。
    internal static bool? InspectLaunchOption(string? steam, uint? account)
    {
        if (steam is null || account is null) return null;
        var path = Path.Combine(steam, "userdata", account.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), "config", "localconfig.vdf");
        if (!File.Exists(path)) return null;
        if (new FileInfo(path).Length > 32 * 1024 * 1024) return null;
        // 仅检查当前 570 节内的启动参数。其他游戏或备注里出现相同字符串不能算作已配置。
        string[] wanted = ["UserLocalConfigStore","Software","Valve","Steam","apps","570"];
        var args = VdfValue(File.ReadAllText(path),wanted,"LaunchOptions");
        return args?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Any(s => s.Trim('"').Equals(LaunchOption, StringComparison.OrdinalIgnoreCase));
    }

    // null 表示未找到目标节或无法读出结构；空字符串表示目标节存在但无此项。
    private static string? VdfValue(string text, string[] wanted, string field)
    {
        List<string> stack = []; string? key = null; bool found = false;
        foreach (Match token in VdfToken().Matches(text))
        {
            if (token.Value.StartsWith("//", StringComparison.Ordinal)) continue;
            if (token.Value == "{")
            {
                if (key is null || stack.Count >= 64) return null;
                stack.Add(key); key = null;
                if (stack.SequenceEqual(wanted,StringComparer.OrdinalIgnoreCase)) found = true;
            }
            else if (token.Value == "}")
            {
                if (stack.Count == 0 || key is not null) return null;
                stack.RemoveAt(stack.Count-1);
            }
            else if (key is null) key = token.Groups[1].Value;
            else
            {
                if (stack.SequenceEqual(wanted,StringComparer.OrdinalIgnoreCase) && key.Equals(field,StringComparison.OrdinalIgnoreCase))
                    return token.Groups[1].Value.Replace("\\\"","\"");
                key = null;
            }
        }
        return found && stack.Count == 0 ? "" : null;
    }

    [GeneratedRegex("""//[^\r\n]*|"((?:\\.|[^"\\])*)"|[{}]""")]
    private static partial Regex VdfToken();

    public static string? FindDotaDirectory(string steamRoot) => FindDotaDirectory(steamRoot, requireArt:false);
    internal static string? FindDotaDirectory(string steamRoot,bool requireArt)
    {
        var libraries = new List<string> { steamRoot };
        string vdf = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
            foreach (string line in File.ReadLines(vdf))
                if (LibraryPath().Match(line) is { Success: true } match)
                {
                    var path = match.Groups[1].Value.Replace(@"\\", @"\");
                    if (Path.IsPathFullyQualified(path)) libraries.Add(path);
                }
        foreach (var root in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string apps = Path.Combine(root, "steamapps"), manifest = Path.Combine(apps, "appmanifest_570.acf");
            string? installed = File.Exists(manifest) ? VdfValue(File.ReadAllText(manifest), ["AppState"], "installdir") : null;
            // Older or manually moved libraries may have no manifest. Keep the original layout supported.
            if (string.IsNullOrWhiteSpace(installed) || installed is "." or ".." || installed.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                installed = "dota 2 beta";
            foreach (string folder in new[]{installed,"dota 2 beta"}.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string dir=Path.Combine(apps,"common",folder,"game","dota");
                if(File.Exists(Path.Combine(dir,requireArt?"pak01_dir.vpk":"gameinfo.gi")))return dir;
            }
        }
        return null;
    }

    [GeneratedRegex("""^\s*"(?:path|\d+)"\s+"([^"]+)"\s*$""", RegexOptions.IgnoreCase)]
    private static partial Regex LibraryPath();

    /// <summary>检查当前 Dota 2 目录中的联动配置是否存在且与本机令牌一致。</summary>
    public static GsiConfigState InspectStatus(string token)
    {
        try
        {
            string? root = FindSteamRoot();
            string? dotaDir = root is null ? null : FindDotaDirectory(root);
            if (dotaDir is null) return GsiConfigState.DotaNotFound;
            string path = Path.Combine(dotaDir, "cfg", "gamestate_integration", ConfigName);
            if (!File.Exists(path)) return GsiConfigState.NotInstalled;
            return InspectContents(File.ReadAllText(path),token);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return GsiConfigState.NotInstalled;
        }
    }

    internal static GsiConfigState InspectContents(string text, string token)
    {
        if (VdfValue(text,["MidwayOverlay","auth"],"token") != token) return GsiConfigState.TokenMismatch;
        if (VdfValue(text,["MidwayOverlay"],"uri") != $"http://127.0.0.1:{LocalHttpGsiStateFeed.DefaultPort}/" ||
            new[] { "provider","map","player","hero","items" }.Any(key => VdfValue(text,["MidwayOverlay","data"],key) != "1"))
            return GsiConfigState.NeedsUpgrade;
        return GsiConfigState.Installed;
    }

    /// <summary>仅由玩家主动选择“安装 GSI 配置”触发。已有他人自定义内容的文件不会被覆盖。</summary>
    public static string Install(string dotaDirectory, string token)
    {
        if (token.Length != 64 || !token.All(char.IsAsciiHexDigit))
            throw new ArgumentException("无效的本机联动令牌。", nameof(token));
        if (!File.Exists(Path.Combine(dotaDirectory, "gameinfo.gi")))
            throw new DirectoryNotFoundException("未找到 Dota 2 的 game/dota 目录。");
        string dir = Path.Combine(dotaDirectory, "cfg", "gamestate_integration");
        string path = Path.Combine(dir, ConfigName);
        string cfg = $$"""
            "MidwayOverlay"
            {
                "uri"       "http://127.0.0.1:{{LocalHttpGsiStateFeed.DefaultPort}}/"
                "timeout"   "3.0"
                "buffer"    "0.2"
                "throttle"  "0.5"
                "heartbeat" "5.0"
                "auth" { "token" "{{token}}" }
                "data"
                {
                    "provider" "1"
                    "map"      "1"
                    "player"   "1"
                    "hero"     "1"
                    "items"    "1"
                }
            }
            """;
        Directory.CreateDirectory(dir);
        if (File.Exists(path))
        {
            string existing = File.ReadAllText(path);
            if (existing.ReplaceLineEndings() == cfg.ReplaceLineEndings()) return path;
            if (!existing.TrimStart().StartsWith("\"MidwayOverlay\"", StringComparison.Ordinal))
                throw new IOException($"已有不同的 {ConfigName}。请先备份并移走旧配置，再重试。");
        }
        WriteNew(path, cfg);
        return path;
    }

    private static void WriteNew(string path, string text, bool overwrite = true)
    {
        string temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temp, text);
            File.Move(temp, path, overwrite: overwrite);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

using Avalonia.Input;
using System.Text.Json.Serialization;
using InputKey = Avalonia.Input.Key;

namespace MidwayOverlay.Models;

/// <summary>偏好文件保存玩家看到的键名；注册和界面使用同一张键表。</summary>
public readonly record struct OverlayHotkey(string Modifier, string Key)
{
    private static readonly Dictionary<string, uint> Modifiers = new()
    {
        ["Alt"] = 1, ["Ctrl"] = 2, ["Shift"] = 4, ["Ctrl+Alt"] = 3,
        ["Alt+Shift"] = 5, ["Ctrl+Shift"] = 6, ["Ctrl+Alt+Shift"] = 7,
    };
    private static readonly Dictionary<string, uint> Keys = BuildKeys();
    internal static IReadOnlyList<string> ModifierNames { get; } = Modifiers.Keys.ToArray();
    internal static IReadOnlyList<string> KeyNames { get; } = Keys.Keys.ToArray();
    internal const string NoModifier = "无";
    internal bool Valid => Modifier is not null && Key is not null && Keys.ContainsKey(Key) &&
        (Modifiers.ContainsKey(Modifier) || Modifier == NoModifier && VirtualKey is >= 0x70 and <= 0x7A);
    internal bool ValidForSearch => Valid || Modifier == NoModifier && Key is "/" or ";" or "'" or "," or "." or "[" or "]" or "\\" or "-" or "=";
    internal uint ModifierCode => Modifier == NoModifier ? 0 : Modifiers[Modifier];
    internal uint VirtualKey => Keys[Key];
    // 同一组合始终对应同一 WM_HOTKEY ID，两个操作可以直接交换，不用先释放旧键。
    internal int RegistrationId => (int)(0x2000 | ModifierCode << 8 | VirtualKey);
    public override string ToString() => Modifier == NoModifier ? Key : $"{Modifier}+{Key}";

    internal static bool TryFromInput(KeyModifiers modifiers, Avalonia.Input.Key key, out OverlayHotkey result)
    {
        var modifier = modifiers switch
        {
            KeyModifiers.Alt => "Alt", KeyModifiers.Control => "Ctrl", KeyModifiers.Shift => "Shift",
            KeyModifiers.Control | KeyModifiers.Alt => "Ctrl+Alt", KeyModifiers.Control | KeyModifiers.Shift => "Ctrl+Shift",
            KeyModifiers.Alt | KeyModifiers.Shift => "Alt+Shift",
            KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift => "Ctrl+Alt+Shift",
            KeyModifiers.None => NoModifier, _ => "",
        };
        string name = key switch
        {
            >= InputKey.A and <= InputKey.Z => ((char)('A' + (int)key - (int)InputKey.A)).ToString(),
            >= InputKey.D0 and <= InputKey.D9 => ((char)('0' + (int)key - (int)InputKey.D0)).ToString(),
            >= InputKey.F1 and <= InputKey.F11 => $"F{1 + (int)key - (int)InputKey.F1}",
            InputKey.OemOpenBrackets => "[", InputKey.OemCloseBrackets => "]", InputKey.OemPipe => "\\",
            InputKey.OemQuestion => "/", InputKey.OemSemicolon => ";", InputKey.OemQuotes => "'",
            InputKey.OemPlus => "=", InputKey.OemMinus => "-", InputKey.OemComma => ",", InputKey.OemPeriod => ".",
            InputKey.Home => "Home", InputKey.End => "End", InputKey.PageUp => "PageUp", InputKey.PageDown => "PageDown",
            _ => "",
        };
        result = new(modifier, name);
        return result.ValidForSearch;
    }

    private static Dictionary<string, uint> BuildKeys()
    {
        Dictionary<string, uint> keys = new() { ["["] = 0xDB, ["]"] = 0xDD };
        for (int i = 1; i <= 11; i++) keys[$"F{i}"] = (uint)(0x6F + i); // F12 由 Windows 调试器保留。
        for (char c = 'A'; c <= 'Z'; c++) keys[c.ToString()] = c;
        for (char c = '0'; c <= '9'; c++) keys[c.ToString()] = c;
        keys.Add(",", 0xBC); keys.Add(".", 0xBE); keys.Add("/", 0xBF);
        keys.Add(";", 0xBA); keys.Add("'", 0xDE); keys.Add("\\", 0xDC);
        keys.Add("-", 0xBD); keys.Add("=", 0xBB);
        keys.Add("Home", 0x24); keys.Add("End", 0x23); keys.Add("PageUp", 0x21); keys.Add("PageDown", 0x22);
        return keys;
    }
}

public sealed record OverlayShortcuts(
    OverlayHotkey Drawer,
    OverlayHotkey Hud,
    bool EnableSlashSearch = true,
    OverlayHotkey? WideMode = null,
    OverlayHotkey? Topmost = null,
    OverlayHotkey? FullScreen = null,
    OverlayHotkey? HudVisibility = null,
    OverlayHotkey? Search = null,
    OverlayHotkey? ShopShelfScan = null)
{
    public static OverlayHotkey DefaultWideMode { get; } = new("Alt", "\\");
    public static OverlayHotkey DefaultTopmost { get; } = new("Alt+Shift", "P");
    public static OverlayHotkey DefaultFullScreen { get; } = new(OverlayHotkey.NoModifier, "F11");
    public static OverlayHotkey DefaultHudVisibility { get; } = new("Ctrl+Alt", "H");
    public static OverlayHotkey DefaultSearch { get; } = new(OverlayHotkey.NoModifier, "/");
    public static OverlayHotkey DefaultShopShelfScan { get; } = new("Alt+Shift", "S");
    public static OverlayShortcuts Default { get; } = new(new("Alt", "["), new("Alt", "]"));
    [JsonIgnore] public OverlayHotkey EffectiveWideMode => WideMode ?? DefaultWideMode;
    [JsonIgnore] public OverlayHotkey EffectiveTopmost => Topmost ?? DefaultTopmost;
    [JsonIgnore] public OverlayHotkey EffectiveFullScreen => FullScreen ?? DefaultFullScreen;
    [JsonIgnore] public OverlayHotkey EffectiveHudVisibility => HudVisibility ?? DefaultHudVisibility;
    [JsonIgnore] public OverlayHotkey EffectiveSearch => Search ?? DefaultSearch;
    [JsonIgnore] public OverlayHotkey EffectiveShopShelfScan => ShopShelfScan ?? DefaultShopShelfScan;
    internal OverlayHotkey[] GlobalKeys => [Drawer, Hud, EffectiveWideMode, EffectiveTopmost, EffectiveHudVisibility, EffectiveShopShelfScan];
    internal string? ValidationError =>
        GlobalKeys.Any(k => !k.Valid || k.Modifier == OverlayHotkey.NoModifier) ? "请为每个全局快捷键分别选择修饰键和按键。"
        : !EffectiveFullScreen.Valid ? "全屏快捷键不使用修饰键时，请选择 F1 至 F11。"
        : !EffectiveSearch.ValidForSearch ? "搜索键可用组合键、单独的标点或 F1 至 F11。"
        : EnableSlashSearch && (GlobalKeys.Contains(EffectiveSearch) || EffectiveFullScreen == EffectiveSearch) ? "搜索键与其他快捷键重复，请换一组按键。"
        : GlobalKeys.Append(EffectiveFullScreen).Distinct().Count() != GlobalKeys.Length + 1 ? "不同操作不能使用同一组快捷键。"
        : null;

    // 旧版自定义键可能恰好占用新增动作的默认键，只为缺失的动作另选组合。
    internal OverlayShortcuts CompleteLegacyBindings()
    {
        var used = new HashSet<OverlayHotkey> { Drawer, Hud, EffectiveFullScreen };
        foreach (var key in new[] { WideMode, Topmost, HudVisibility, ShopShelfScan }.OfType<OverlayHotkey>()) used.Add(key);
        OverlayHotkey? Fill(OverlayHotkey? saved, OverlayHotkey preferred)
        {
            if (saved.HasValue || used.Add(preferred)) return saved;
            return OverlayHotkey.ModifierNames.Select(m => new OverlayHotkey(m, preferred.Key)).First(k => used.Add(k));
        }
        return this with
        {
            WideMode = Fill(WideMode, DefaultWideMode),
            Topmost = Fill(Topmost, DefaultTopmost),
            HudVisibility = Fill(HudVisibility, DefaultHudVisibility),
            ShopShelfScan = Fill(ShopShelfScan, DefaultShopShelfScan),
        };
    }
}

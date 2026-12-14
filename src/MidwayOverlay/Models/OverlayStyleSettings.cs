namespace MidwayOverlay.Models;

public enum OverlayThemePreset
{
    CarnivalAmber = 0,
    DotaSlate = 1,
    DireCrimson = 2,
    ArcaneViolet = 3,
}

public enum OverlayCornerStyle
{
    Rounded = 0,
    Sharp = 1,
}

/// <summary>界面外观与透明度配置；加载旧配置缺失该字段时自动回退默认值。</summary>
public sealed record OverlayStyleSettings(
    OverlayThemePreset Theme = OverlayThemePreset.CarnivalAmber,
    int DrawerOpacityPercent = 94,
    int HudOpacityPercent = 88,
    int ScalePercent = 100,
    OverlayCornerStyle CornerStyle = OverlayCornerStyle.Rounded,
    bool CompactHud = false)
{
    public const int MinDrawerOpacity = 55;
    public const int MaxDrawerOpacity = 100;
    public const int MinHudOpacity = 35;
    public const int MaxHudOpacity = 100;
    public const int MinScalePercent = 50;
    public const int MaxScalePercent = 250;

    public static OverlayStyleSettings Default { get; } = new();

    public OverlayStyleSettings Normalize()
    {
        OverlayThemePreset theme = Enum.IsDefined(Theme) ? Theme : OverlayThemePreset.CarnivalAmber;
        OverlayCornerStyle corner = Enum.IsDefined(CornerStyle) ? CornerStyle : OverlayCornerStyle.Rounded;
        int drawerOpacity = Math.Clamp(DrawerOpacityPercent, MinDrawerOpacity, MaxDrawerOpacity);
        int hudOpacity = Math.Clamp(HudOpacityPercent, MinHudOpacity, MaxHudOpacity);
        int scale = Math.Clamp(ScalePercent, MinScalePercent, MaxScalePercent);
        return new(theme, drawerOpacity, hudOpacity, scale, corner, CompactHud);
    }
}

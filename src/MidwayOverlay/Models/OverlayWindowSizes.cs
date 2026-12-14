namespace MidwayOverlay.Models;

/// <summary>窗口尺寸以 DIP 保存。抽屉高度为 0 时按屏幕工作区（减去任务栏）高度的 3/4；挂件高度为 0 时随内容变化。</summary>
public sealed record OverlayWindowSizes(int DrawerWidth = 424, int DrawerHeight = 0, int HudWidth = 292, int HudHeight = 0)
{
    public static OverlayWindowSizes Default { get; } = new();
    public const int MinDrawerWidth = 376, MinDrawerHeight = 520, MinHudWidth = 220, MinHudHeight = 80;
    public const int FallbackDrawerHeight = 740;
    public const double DefaultDrawerHeightWorkAreaRatio = 0.75;

    internal string? Error => DrawerWidth is < MinDrawerWidth or > 7680 ? "抽屉宽度应为 376～7680。"
        : DrawerHeight != 0 && DrawerHeight is < MinDrawerHeight or > 4320 ? "抽屉高度应为 520～4320，或选择自动高度。"
        : HudWidth is < MinHudWidth or > 7680 ? "挂件宽度应为 220～7680。"
        : HudHeight != 0 && HudHeight is < MinHudHeight or > 4320 ? "挂件高度应为 80～4320，或选择自动高度。"
        : null;

    public static double ResolveDrawerHeight(int configuredHeight, int workingAreaHeightPx, double scaling)
    {
        if (workingAreaHeightPx <= 0) return configuredHeight > 0 ? configuredHeight : FallbackDrawerHeight;
        double s = scaling > 0 ? scaling : 1.0;
        double workDipHeight = workingAreaHeightPx / s;
        double maxDip = Math.Max(1, Math.Floor(workDipHeight));
        double minDip = Math.Min(MinDrawerHeight, maxDip);
        double raw = configuredHeight == 0
            ? Math.Round(workDipHeight * DefaultDrawerHeightWorkAreaRatio)
            : configuredHeight;
        return Math.Clamp(raw, minDip, maxDip);
    }
}

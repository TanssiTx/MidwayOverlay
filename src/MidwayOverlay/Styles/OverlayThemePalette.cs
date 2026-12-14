using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using MidwayOverlay.Models;

namespace MidwayOverlay.Styles;

/// <summary>
/// 将主题预设、抽屉背景透明度与圆角风格写入 Avalonia 动态资源，零反射且原生兼容 NativeAOT。
/// 文字与图标保持完全不透明，确保低背景透明度下依然清晰可读。
/// </summary>
public static class OverlayThemePalette
{
    private readonly record struct PaletteSpec(
        uint Paper,
        uint Paper2,
        uint Paper3,
        uint Paper4,
        uint Rule,
        uint RuleSubtle,
        uint DtBg,
        uint DtHeadBg,
        uint DtBoxBg,
        uint DtBoxHead,
        uint DtBorder,
        uint HudBg,
        uint Accent,
        uint AccentHover,
        uint AccentSoft,
        uint AccentInk,
        uint Focus);

    private static readonly PaletteSpec CarnivalAmber = new(
        Paper: 0x040810, Paper2: 0x080E18, Paper3: 0x111721, Paper4: 0x19212E,
        Rule: 0x202731, RuleSubtle: 0x171D26,
        DtBg: 0x040B11, DtHeadBg: 0x0A151C, DtBoxBg: 0x071319, DtBoxHead: 0x0D1B23, DtBorder: 0x212D35,
        HudBg: 0x040B11,
        Accent: 0xEDB980, AccentHover: 0xF4C895, AccentSoft: 0x261C10, AccentInk: 0x1B130A, Focus: 0xF4BD6A);

    private static readonly PaletteSpec DotaSlate = new(
        Paper: 0x060C11, Paper2: 0x0B131B, Paper3: 0x131E29, Paper4: 0x1B2A38,
        Rule: 0x233443, RuleSubtle: 0x182530,
        DtBg: 0x070E14, DtHeadBg: 0x0E1B25, DtBoxBg: 0x0A161F, DtBoxHead: 0x122330, DtBorder: 0x2B4152,
        HudBg: 0x070E14,
        Accent: 0x76B7D8, AccentHover: 0x90CBE8, AccentSoft: 0x122430, AccentInk: 0x08131A, Focus: 0x89C6E6);

    private static readonly PaletteSpec DireCrimson = new(
        Paper: 0x0B0708, Paper2: 0x130D0E, Paper3: 0x1E1517, Paper4: 0x2A1E20,
        Rule: 0x352527, RuleSubtle: 0x261A1C,
        DtBg: 0x0D0809, DtHeadBg: 0x191011, DtBoxBg: 0x140C0D, DtBoxHead: 0x221517, DtBorder: 0x422B2C,
        HudBg: 0x0D0809,
        Accent: 0xE68A76, AccentHover: 0xF1A08E, AccentSoft: 0x2D1614, AccentInk: 0x1C0C0A, Focus: 0xEF9B87);

    private static readonly PaletteSpec ArcaneViolet = new(
        Paper: 0x070611, Paper2: 0x0E0C1D, Paper3: 0x17142C, Paper4: 0x221E3D,
        Rule: 0x2C264A, RuleSubtle: 0x1F1B35,
        DtBg: 0x090715, DtHeadBg: 0x131028, DtBoxBg: 0x0F0C20, DtBoxHead: 0x1B1636, DtBorder: 0x382F5E,
        HudBg: 0x090715,
        Accent: 0xC69CFF, AccentHover: 0xD6B5FF, AccentSoft: 0x221638, AccentInk: 0x130A21, Focus: 0xCFA9FF);

    public static void ApplyToCurrentApplication(OverlayStyleSettings style)
    {
        if (Application.Current is { Resources: { } resources })
        {
            Apply(style, resources);
        }
    }

    public static void Apply(OverlayStyleSettings rawStyle, IResourceDictionary resources, bool hud = false)
    {
        OverlayStyleSettings style = rawStyle.Normalize();
        PaletteSpec spec = style.Theme switch
        {
            OverlayThemePreset.DotaSlate => DotaSlate,
            OverlayThemePreset.DireCrimson => DireCrimson,
            OverlayThemePreset.ArcaneViolet => ArcaneViolet,
            _ => CarnivalAmber,
        };

        double factor = (hud ? style.HudOpacityPercent : style.DrawerOpacityPercent) / 100.0;
        byte shellAlpha = ToAlpha(factor);
        byte layerAlpha = ToAlpha(Math.Min(1.0, factor + 0.03));
        byte cardAlpha = ToAlpha(Math.Min(1.0, factor + 0.06));
        byte accentSoftAlpha = ToAlpha(Math.Min(1.0, factor + 0.08));

        resources["Brush.Paper"] = Brush(spec.Paper, shellAlpha);
        resources["Brush.Paper2"] = Brush(spec.Paper2, layerAlpha);
        resources["Brush.Paper3"] = Brush(spec.Paper3, cardAlpha);
        resources["Brush.Paper4"] = Brush(spec.Paper4, 0xFF);
        resources["Brush.Rule"] = Brush(spec.Rule, 0xFF);
        resources["Brush.RuleSubtle"] = Brush(spec.RuleSubtle, 0xFF);

        resources["Brush.DtBg"] = Brush(spec.DtBg, layerAlpha);
        resources["Brush.DtHeadBg"] = Brush(spec.DtHeadBg, cardAlpha);
        resources["Brush.DtBoxBg"] = Brush(spec.DtBoxBg, cardAlpha);
        resources["Brush.DtBoxHead"] = Brush(spec.DtBoxHead, cardAlpha);
        resources["Brush.DtBorder"] = Brush(spec.DtBorder, 0xFF);
        resources["Brush.HudBg"] = Brush(spec.HudBg, ToAlpha(style.HudOpacityPercent / 100.0));

        resources["Brush.Accent"] = Brush(spec.Accent, 0xFF);
        resources["Brush.AccentHover"] = Brush(spec.AccentHover, 0xFF);
        resources["Brush.AccentSoft"] = Brush(spec.AccentSoft, accentSoftAlpha);
        resources["Brush.AccentInk"] = Brush(spec.AccentInk, 0xFF);
        resources["Brush.Focus"] = Brush(spec.Focus, 0xFF);
        resources["SliderTrackValueFill"] = resources["Brush.Accent"];
        resources["SliderThumbBackground"] = resources["Brush.Accent"];
        resources["SliderThumbBackgroundPointerOver"] = resources["Brush.AccentHover"];

        bool sharp = style.CornerStyle == OverlayCornerStyle.Sharp;
        resources["Radius.Shell"] = new CornerRadius(sharp ? 0 : 8);
        resources["Radius.Card"] = new CornerRadius(sharp ? 0 : 6);
        resources["Radius.Chip"] = new CornerRadius(sharp ? 0 : 4);
    }

    private static byte ToAlpha(double ratio) => (byte)Math.Clamp((int)Math.Round(ratio * 255.0), 0, 255);

    private static SolidColorBrush Brush(uint rgb, byte alpha)
        => new(Color.FromArgb(alpha, (byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF)));
}

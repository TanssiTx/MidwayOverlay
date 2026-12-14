using Avalonia;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

internal static class OverlayPlacement
{
    internal static PixelPoint Drawer(PixelRect game, PixelSize size, double scale, PixelRect? workArea = null)
    {
        var visible = workArea is { } work && game.Intersect(work) is { Width: > 0, Height: > 0 } intersection ? intersection : game;
        return Clamp(new(game.X + Px(16, scale), game.Y + Px(64, scale)), size, visible);
    }

    internal static PixelPoint Clamp(PixelPoint point, PixelSize size, PixelRect area)
        => new(Math.Clamp(point.X, area.X, Math.Max(area.X, area.Right - size.Width)),
               Math.Clamp(point.Y, area.Y, Math.Max(area.Y, area.Bottom - size.Height)));

    internal static int Px(double dip, double scale) => (int)Math.Ceiling(dip * scale);
}

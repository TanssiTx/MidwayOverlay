using Avalonia.Media;

namespace MidwayOverlay.Contracts;

/// <summary>
/// 根据图标键（如 hero:invoker、equip:black_king_bar）解码并缓存位图。
/// 缺失或 SVG 键返回 null，由 UI 层回退到内置矢量徽标。
/// </summary>
public interface IIconCatalog : IDisposable
{
    IImage? GetIcon(string? iconKey);
}

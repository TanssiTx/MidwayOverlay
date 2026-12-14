using System.Collections.Concurrent;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using MidwayOverlay.Contracts;

namespace MidwayOverlay.Services;

/// <summary>
/// 通过 Avalonia Skia 解码 Base64 WebP 与内嵌 SVG 图标并按需缓存，避免启动时一次性解码全部图片。
/// </summary>
public sealed class SkiaIconCatalog(
    IReadOnlyDictionary<string, string> webpAssets,
    IReadOnlyDictionary<string, string>? svgAssets = null) : IIconCatalog
{
    private readonly IReadOnlyDictionary<string, string> _webpAssets = webpAssets;
    private readonly IReadOnlyDictionary<string, string>? _svgAssets = svgAssets;
    private readonly ConcurrentDictionary<string, Bitmap?> _cache = new(StringComparer.Ordinal);
    private bool _disposed;

    public IImage? GetIcon(string? iconKey)
    {
        if (_disposed || string.IsNullOrWhiteSpace(iconKey))
        {
            return null;
        }

        return _cache.GetOrAdd(iconKey, DecodeBitmap);
    }

    private Bitmap? DecodeBitmap(string key)
    {
        if (_svgAssets is not null && _svgAssets.TryGetValue(key, out string? svgXml) && !string.IsNullOrWhiteSpace(svgXml))
        {
            return SvgIconRasterizer.RenderToAvaloniaBitmap(svgXml, 48, 48);
        }

        if ((!_webpAssets.TryGetValue(key, out string? base64) && !ActivityCatalog.ExtraIcons.TryGetValue(key, out base64))
            || string.IsNullOrWhiteSpace(base64))
        {
            return null;
        }

        try
        {
            byte[] bytes = Convert.FromBase64String(base64);
            using MemoryStream ms = new(bytes, writable: false);
            return new Bitmap(ms);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (Bitmap? bmp in _cache.Values)
        {
            bmp?.Dispose();
        }

        _cache.Clear();
    }
}

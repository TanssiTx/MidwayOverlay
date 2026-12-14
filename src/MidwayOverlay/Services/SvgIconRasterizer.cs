using System.Globalization;
using System.Xml;
using Avalonia.Media.Imaging;
using SkiaSharp;

namespace MidwayOverlay.Services;

/// <summary>将 Dota 2 简单矢量图标（viewBox + path，不含 defs/clipPath）通过 SkiaSharp 原生光栅化为位图。</summary>
internal static class SvgIconRasterizer
{
    private static readonly SKColor DefaultInk = new(0xF3, 0xEF, 0xE6, 0xFF);

    internal static SKBitmap? RenderToSkBitmap(string svgXml, int targetWidth = 48, int targetHeight = 48, SKColor? color = null)
    {
        if (string.IsNullOrWhiteSpace(svgXml)) return null;
        int w = Math.Clamp(targetWidth, 16, 256);
        int h = Math.Clamp(targetHeight, 16, 256);
        float vbX = 0, vbY = 0, vbW = 24, vbH = 24;
        List<(string Data, bool EvenOdd)> paths = [];

        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreWhitespace = true,
            };
            using var sr = new StringReader(svgXml);
            using var reader = XmlReader.Create(sr, settings);
            int skipDepth = 0;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    string local = reader.LocalName;
                    if (skipDepth > 0)
                    {
                        if (!reader.IsEmptyElement) skipDepth++;
                        continue;
                    }
                    if (local is "defs" or "clipPath" or "mask")
                    {
                        if (!reader.IsEmptyElement) skipDepth = 1;
                        continue;
                    }
                    if (local == "svg")
                    {
                        string? vb = reader.GetAttribute("viewBox");
                        if (!string.IsNullOrWhiteSpace(vb))
                        {
                            var parts = vb.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
                            if (parts.Length == 4
                                && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                                && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                                && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float vw) && vw > 0
                                && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float vh) && vh > 0)
                            {
                                vbX = x; vbY = y; vbW = vw; vbH = vh;
                            }
                        }
                    }
                    else if (local == "path")
                    {
                        string? d = reader.GetAttribute("d");
                        if (!string.IsNullOrWhiteSpace(d))
                        {
                            string? rule = reader.GetAttribute("fill-rule") ?? reader.GetAttribute("clip-rule");
                            bool evenOdd = string.Equals(rule, "evenodd", StringComparison.OrdinalIgnoreCase);
                            paths.Add((d, evenOdd));
                        }
                    }
                }
                else if (reader.NodeType == XmlNodeType.EndElement && skipDepth > 0)
                {
                    skipDepth--;
                }
            }
        }
        catch (XmlException)
        {
            return null;
        }

        if (paths.Count == 0) return null;

        var bitmap = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        float scale = Math.Min(w / vbW, h / vbH);
        float offsetX = (w - vbW * scale) * 0.5f - vbX * scale;
        float offsetY = (h - vbH * scale) * 0.5f - vbY * scale;
        canvas.Translate(offsetX, offsetY);
        canvas.Scale(scale, scale);

        using var paint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = color ?? DefaultInk,
        };
        int drawn = 0;
        foreach (var (data, evenOdd) in paths)
        {
            using var path = SKPath.ParseSvgPathData(data);
            if (path is null || path.IsEmpty) continue;
            path.FillType = evenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding;
            canvas.DrawPath(path, paint);
            drawn++;
        }
        if (drawn == 0)
        {
            bitmap.Dispose();
            return null;
        }
        return bitmap;
    }

    internal static Bitmap? RenderToAvaloniaBitmap(string svgXml, int targetWidth = 48, int targetHeight = 48)
    {
        using var sk = RenderToSkBitmap(svgXml, targetWidth, targetHeight);
        if (sk is null) return null;
        using var img = SKImage.FromBitmap(sk);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        if (data is null) return null;
        using var ms = new MemoryStream(data.ToArray(), writable: false);
        return new Bitmap(ms);
    }

    internal static void SaveAsWebp(string svgXml, string destination, int targetWidth = 48, int targetHeight = 48)
    {
        using var sk = RenderToSkBitmap(svgXml, targetWidth, targetHeight)
            ?? throw new InvalidDataException("无法解析矢量图标路径。");
        using var img = SKImage.FromBitmap(sk);
        using var encoded = img.Encode(SKEncodedImageFormat.Webp, 90)
            ?? throw new IOException("无法编码矢量图标。");
        using var file = File.Create(destination);
        encoded.SaveTo(file);
    }
}

using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services.ShopShelf;

/// <summary>
/// 面向迷乱奇境商店 2D 图标的同源 ZNCC 模板匹配器。
/// 复用工具箱内置或本机导出的官网图标，零反射读取像素；同时支持彩色匹配与 .Bought 灰度匹配。
/// </summary>
public sealed class ShopShelfIconMatcher : IDisposable
{
    private const int SampleW = 16;
    private const int SampleH = 12;
    private const int RgbDim = SampleW * SampleH * 3;
    private const int GrayDim = SampleW * SampleH;

    private const float ColorThreshold = 0.76f;
    private const float GrayBoughtThreshold = 0.80f;
    private const float HeroPoolPriorBonus = 0.03f;
    private const float MinRegionStdDev = 2.0f;

    public sealed record IconMatch(string Key, bool IsSouvenir, int BaseCost, float Score, bool MatchedGrayscale);

    private sealed record IconTemplate(
        string Key,
        bool IsSouvenir,
        int BaseCost,
        float[] RgbNorm,
        float[] GrayNorm);

    private readonly OverlayDataPack _pack;
    private readonly IIconCatalog _icons;
    private readonly Dictionary<string, HashSet<string>> _heroPoolCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, EquipmentEntry> _equipByKey;
    private readonly object _initLock = new();
    private volatile List<IconTemplate> _templates = [];
    private int _version;
    private int _builtVersion = -1;
    private volatile bool _disposed;

    public ShopShelfIconMatcher(OverlayDataPack pack, IIconCatalog icons)
    {
        _pack = pack ?? throw new ArgumentNullException(nameof(pack));
        _icons = icons ?? throw new ArgumentNullException(nameof(icons));
        _equipByKey = pack.Equipment.ToDictionary(e => e.Key, StringComparer.Ordinal);
    }

    public void InvalidateTemplates() => Interlocked.Increment(ref _version);

    public void PrewarmTemplates() => _ = EnsureTemplates();

    public void Dispose()
    {
        _disposed = true;
        _templates = [];
    }

    public int? GetBaseCost(string key) =>
        _equipByKey.TryGetValue(key, out var eq) && eq.Cost > 0 ? eq.Cost : null;

    public IconMatch? MatchRegion(
        in BgraFrame frame,
        int rx,
        int ry,
        int rw,
        int rh,
        HeroPoolProfile? hero,
        bool allowGrayBought = false,
        bool souvenirsOnly = false,
        bool itemsOnly = false,
        bool circularCrop = false)
    {
        var templates = EnsureTemplates();
        if (templates.Count == 0 || rw < 14 || rh < 14)
            return null;

        Span<float> sampleRgb = stackalloc float[RgbDim];
        Span<float> sampleGray = stackalloc float[GrayDim];
        if (!TrySampleRegion(in frame, rx, ry, rw, rh, circularCrop, sampleRgb, sampleGray, out float avgChroma))
            return null;

        bool preferGray = allowGrayBought && avgChroma < 14.0f;
        HashSet<string>? heroPool = hero is null ? null : GetHeroPrioritySet(hero);

        IconTemplate? bestTemplate = null;
        float bestAdjusted = float.NegativeInfinity;
        float bestRaw = 0f;
        bool bestUsedGray = false;

        foreach (var tpl in templates)
        {
            if (souvenirsOnly && !tpl.IsSouvenir) continue;
            if (itemsOnly && tpl.IsSouvenir) continue;

            float colorScore = Dot(sampleRgb, tpl.RgbNorm);
            float rawScore = colorScore;
            bool usedGray = false;

            if (preferGray)
            {
                float grayScore = Dot(sampleGray, tpl.GrayNorm);
                if (grayScore > rawScore)
                {
                    rawScore = grayScore;
                    usedGray = true;
                }
            }

            float adjusted = rawScore + (heroPool is not null && heroPool.Contains(tpl.Key) ? HeroPoolPriorBonus : 0f);
            if (adjusted > bestAdjusted)
            {
                bestAdjusted = adjusted;
                bestRaw = rawScore;
                bestTemplate = tpl;
                bestUsedGray = usedGray;
            }
        }

        if (bestTemplate is null)
            return null;

        float threshold = bestUsedGray ? GrayBoughtThreshold : ColorThreshold;
        if (bestAdjusted < threshold || bestRaw < threshold - HeroPoolPriorBonus)
            return null;

        return new IconMatch(bestTemplate.Key, bestTemplate.IsSouvenir, bestTemplate.BaseCost, Math.Clamp(bestRaw, 0f, 1f), bestUsedGray);
    }

    private List<IconTemplate> EnsureTemplates()
    {
        if (_disposed)
            return [];

        if (Volatile.Read(ref _builtVersion) == Volatile.Read(ref _version))
            return _templates;

        // 本机图标目录会在 UI 线程写入 DrawingImage；避免后台轮询线程跨线程创建 UI 对象或退出时死锁。
        if (Application.Current is not null && !Dispatcher.UIThread.CheckAccess())
        {
            try
            {
                return Dispatcher.UIThread.InvokeAsync(BuildTemplatesLocked)
                    .GetTask()
                    .WaitAsync(TimeSpan.FromMilliseconds(500))
                    .GetAwaiter()
                    .GetResult();
            }
            catch (Exception ex) when (ex is TimeoutException or OperationCanceledException or InvalidOperationException)
            {
                return [];
            }
        }

        return BuildTemplatesLocked();
    }

    private List<IconTemplate> BuildTemplatesLocked()
    {
        lock (_initLock)
        {
            if (_disposed)
                return [];

            int target = Volatile.Read(ref _version);
            if (_builtVersion == target)
                return _templates;

            var list = new List<IconTemplate>(_pack.Equipment.Count + (_pack.Souvenirs?.Count ?? 0));
            var seenKeys = new HashSet<string>(StringComparer.Ordinal);
            byte[] scratch = [];

            foreach (var eq in _pack.Equipment)
            {
                if (!seenKeys.Add(eq.Key)) continue;
                if (TryBuildTemplate(eq.Key, isSouvenir: false, eq.Cost, eq.IconKey, ref scratch, out var tpl))
                    list.Add(tpl);
            }

            if (_pack.Souvenirs is not null)
            {
                foreach (var souv in _pack.Souvenirs)
                {
                    if (!seenKeys.Add(souv.Id)) continue;
                    if (TryBuildTemplate(souv.Id, isSouvenir: true, 0, souv.IconKey, ref scratch, out var tpl))
                        list.Add(tpl);
                }
            }

            // 无论素材是否已就绪，均记录本版本已完成构建，避免空图期间每帧反复跨线程调度；待加载完成后再通过 InvalidateTemplates 重建。
            _templates = list;
            Volatile.Write(ref _builtVersion, target);
            return list;
        }
    }

    private bool TryBuildTemplate(
        string key,
        bool isSouvenir,
        int baseCost,
        string? iconKey,
        ref byte[] scratch,
        out IconTemplate template)
    {
        template = null!;
        if (string.IsNullOrWhiteSpace(iconKey))
            return false;

        try
        {
            var bmp = LocalIconCatalog.BitmapOf(_icons.GetIcon(iconKey));
            if (bmp is null)
                return false;

            int w = bmp.PixelSize.Width;
            int h = bmp.PixelSize.Height;
            if (w < 8 || h < 8)
                return false;

            int stride = w * 4;
            int needed = stride * h;
            if (scratch.Length < needed)
                scratch = new byte[needed];

            var handle = GCHandle.Alloc(scratch, GCHandleType.Pinned);
            try
            {
                using var fb = new PinnedBgraFramebuffer(handle.AddrOfPinnedObject(), new PixelSize(w, h), stride);
                bmp.CopyPixels(fb, AlphaFormat.Unpremul);
            }
            finally
            {
                handle.Free();
            }

            var frame = new BgraFrame(scratch, w, h, stride, 0);
            float[] rgbNorm = new float[RgbDim];
            float[] grayNorm = new float[GrayDim];
            if (!TrySampleRegion(in frame, 0, 0, w, h, isSouvenir, rgbNorm, grayNorm, out _))
                return false;

            template = new IconTemplate(key, isSouvenir, baseCost, rgbNorm, grayNorm);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private HashSet<string> GetHeroPrioritySet(HeroPoolProfile hero)
    {
        lock (_heroPoolCache)
        {
            if (_heroPoolCache.TryGetValue(hero.InternalName, out var cached))
                return cached;

            var set = new HashSet<string>(StringComparer.Ordinal);
            void CollectRecipe(string key, int depth)
            {
                if (depth > 4 || !set.Add(key)) return;
                if (_equipByKey.TryGetValue(key, out var entry) && entry.Recipe is { } recipe)
                {
                    foreach (string comp in recipe.Components)
                        CollectRecipe(comp, depth + 1);
                    if (recipe.AlternativeRoutes is not null)
                    {
                        foreach (var alt in recipe.AlternativeRoutes)
                            foreach (string comp in alt)
                                CollectRecipe(comp, depth + 1);
                    }
                }
            }

            foreach (string key in hero.ShopItems) CollectRecipe(key, 0);
            foreach (string key in hero.Antiques) CollectRecipe(key, 0);
            foreach (var extra in hero.ExtraAntiques) CollectRecipe(extra.Key, 0);
            if (hero.LtoAntiques is not null)
                foreach (string key in hero.LtoAntiques)
                    CollectRecipe(key, 0);
            foreach (var eq in _pack.Equipment)
                if (eq.IsLto) CollectRecipe(eq.Key, 0);
            if (hero.SouvenirPool is not null)
                foreach (string s in hero.SouvenirPool)
                    set.Add(s);
            if (hero.FlexSouvenirPool is not null)
                foreach (string s in hero.FlexSouvenirPool)
                    set.Add(s);

            _heroPoolCache[hero.InternalName] = set;
            return set;
        }
    }

    private static bool TrySampleRegion(
        in BgraFrame frame,
        int rx,
        int ry,
        int rw,
        int rh,
        bool circularCrop,
        Span<float> outRgbNorm,
        Span<float> outGrayNorm,
        out float avgChroma)
    {
        avgChroma = 0f;
        int x0 = Math.Clamp(rx, 0, frame.Width - 1);
        int y0 = Math.Clamp(ry, 0, frame.Height - 1);
        int x1 = Math.Clamp(rx + rw, x0 + 1, frame.Width);
        int y1 = Math.Clamp(ry + rh, y0 + 1, frame.Height);
        int cw = x1 - x0;
        int ch = y1 - y0;
        if (cw < 8 || ch < 8)
            return false;

        // 避开 1px 黑框、金边、左下角强化镶孔微标与纪念品圆环外沿。
        double leftFrac = circularCrop ? 0.22 : 0.18;
        double rightFrac = circularCrop ? 0.78 : 0.90;
        double topFrac = circularCrop ? 0.22 : 0.12;
        double botFrac = circularCrop ? 0.78 : 0.88;

        int sxStart = x0 + (int)Math.Round(cw * leftFrac);
        int sxEnd = x0 + (int)Math.Round(cw * rightFrac);
        int syStart = y0 + (int)Math.Round(ch * topFrac);
        int syEnd = y0 + (int)Math.Round(ch * botFrac);
        if (sxEnd <= sxStart + 4 || syEnd <= syStart + 4)
            return false;

        double spanX = sxEnd - sxStart;
        double spanY = syEnd - syStart;
        float chromaSum = 0f;

        for (int gy = 0; gy < SampleH; gy++)
        {
            int py0 = Math.Clamp(syStart + (int)(gy * spanY / SampleH), 0, frame.Height - 1);
            int py1 = Math.Clamp(syStart + (int)((gy + 1) * spanY / SampleH), py0 + 1, frame.Height);

            for (int gx = 0; gx < SampleW; gx++)
            {
                int px0 = Math.Clamp(sxStart + (int)(gx * spanX / SampleW), 0, frame.Width - 1);
                int px1 = Math.Clamp(sxStart + (int)((gx + 1) * spanX / SampleW), px0 + 1, frame.Width);

                float sumR = 0f, sumG = 0f, sumB = 0f;
                int cnt = 0;
                for (int y = py0; y < py1; y++)
                {
                    int rowBase = y * frame.StrideBytes;
                    for (int x = px0; x < px1; x++)
                    {
                        int idx = rowBase + x * 4;
                        byte b = frame.Buffer[idx];
                        byte g = frame.Buffer[idx + 1];
                        byte r = frame.Buffer[idx + 2];
                        sumB += b;
                        sumG += g;
                        sumR += r;
                        cnt++;
                    }
                }

                float avgR = sumR / cnt;
                float avgG = sumG / cnt;
                float avgB = sumB / cnt;
                int cellIdx = gy * SampleW + gx;
                int rgbIdx = cellIdx * 3;
                outRgbNorm[rgbIdx] = avgR;
                outRgbNorm[rgbIdx + 1] = avgG;
                outRgbNorm[rgbIdx + 2] = avgB;
                outGrayNorm[cellIdx] = 0.299f * avgR + 0.587f * avgG + 0.114f * avgB;

                float maxC = Math.Max(avgR, Math.Max(avgG, avgB));
                float minC = Math.Min(avgR, Math.Min(avgG, avgB));
                chromaSum += maxC - minC;
            }
        }

        avgChroma = chromaSum / GrayDim;
        return NormalizeVector(outRgbNorm, RgbDim, MinRegionStdDev) &&
               NormalizeVector(outGrayNorm, GrayDim, MinRegionStdDev);
    }

    private static bool NormalizeVector(Span<float> vec, int len, float minStd)
    {
        double sum = 0;
        for (int i = 0; i < len; i++) sum += vec[i];
        float mean = (float)(sum / len);

        double sq = 0;
        for (int i = 0; i < len; i++)
        {
            float d = vec[i] - mean;
            vec[i] = d;
            sq += d * d;
        }

        double std = Math.Sqrt(sq / len);
        if (std < minStd)
            return false;

        float invNorm = (float)(1.0 / Math.Sqrt(sq));
        for (int i = 0; i < len; i++)
            vec[i] *= invNorm;
        return true;
    }

    private static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        double s = 0;
        for (int i = 0; i < a.Length; i++)
            s += a[i] * b[i];
        return (float)s;
    }

    private sealed class PinnedBgraFramebuffer(nint address, PixelSize size, int rowBytes) : ILockedFramebuffer
    {
        public nint Address { get; } = address;
        public PixelSize Size { get; } = size;
        public int RowBytes { get; } = rowBytes;
        public Vector Dpi { get; } = new(96, 96);
        public PixelFormat Format => PixelFormats.Bgra8888;
        public void Dispose() { }
    }
}

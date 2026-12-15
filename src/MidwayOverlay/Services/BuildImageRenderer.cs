using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using SkiaSharp;

namespace MidwayOverlay.Services;

/// <summary>Build 分享长图排版（864px 宽，与 Web buildShareCard 对齐，支持 PNG / WebP 输出与自动分页）。</summary>
public sealed class BuildImageDocument : IDisposable
{
    private const int Width = 864, Margin = 44, ContentWidth = Width - 2 * Margin, StartY = 304, MaxY = 1380;
    private static readonly SKColor Paper = SKColor.Parse("#0b1420"), Panel = SKColor.Parse("#142230"),
        MetricBg = SKColor.Parse("#101b27"), Ink = SKColor.Parse("#f3ede0"), Light = SKColor.Parse("#cbd5dc"),
        Muted = SKColor.Parse("#98aab7"), Accent = SKColor.Parse("#f0c48b"), Rule = SKColor.Parse("#324151");
    private static readonly Lazy<SKTypeface> Body = new(() => Typeface(false));
    private static readonly Lazy<SKTypeface> Bold = new(() => Typeface(true));

    private readonly Dictionary<Bitmap, SKBitmap> _pictures = [];
    private readonly List<Page> _pages = [];
    private readonly string _title, _subtitle, _footer;
    private readonly IImage? _portrait;
    private readonly (string Label, string Value)[] _metrics;

    public int PageCount => _pages.Count;
    public string Kind => "构筑方案";

    private sealed record Line(string Text, bool Secondary);
    private sealed record Fragment(string Title, IImage? Icon, List<Line> Lines, int Y);
    private sealed class Page { public List<Fragment> Groups { get; } = []; public int End = StartY; }

    public BuildImageDocument(OverlayDataPack pack, IIconCatalog? icons, HeroPoolProfile hero, BuildLoadout loadout, string? planName = null)
    {
        var totals = BuildWorkshopCalculator.ComputeBuildTotals(pack, hero, loadout);
        var v = BuildWorkshopCalculator.ComputeHeroPanelValues(hero, loadout.Level, totals);
        var equipByKey = pack.Equipment.ToDictionary(e => e.Key, StringComparer.Ordinal);
        var affixById = (pack.WebAffixes ?? []).ToDictionary(a => a.Id, StringComparer.Ordinal);

        _title = string.IsNullOrWhiteSpace(planName) ? hero.Name : $"{hero.Name} · {planName.Trim()}";
        _subtitle = $"{loadout.Level} 级  ·  {hero.PrimaryAttr}  ·  {hero.AttackType}  ·  {totals.TotalGold.ToString("N0", CultureInfo.InvariantCulture)} 金";
        _footer = $"迷乱奇境 Build 分享  ·  客户端 Build {BuildShareCodec.CurrentRevision(pack)}";
        _portrait = icons?.GetIcon(hero.IconKey);
        _metrics =
        [
            ("生命上限", v.Hp.ToString("N0", CultureInfo.InvariantCulture)),
            ("魔法上限", v.Mp.ToString("N0", CultureInfo.InvariantCulture)),
            ("攻击力", v.AttackText),
            ("力量", v.Str.ToString("0.###", CultureInfo.InvariantCulture)),
            ("敏捷", v.Agi.ToString("0.###", CultureInfo.InvariantCulture)),
            ("智力", v.Int.ToString("0.###", CultureInfo.InvariantCulture)),
            ("护甲", BuildWorkshopCalculator.GearNumber(v.Armor)),
            ("攻击速度", v.Speed.ToString(CultureInfo.InvariantCulture)),
            ("移动速度", v.Move.ToString(CultureInfo.InvariantCulture)),
        ];

        var groups = new List<(string Name, IImage? Icon, List<(string Text, bool Secondary)> Rows)>();
        var emptySlots = new List<string>();
        for (int i = 0; i < BuildWorkshopCalculator.MaxBuildSlots; i++)
        {
            string pos = (i + 1).ToString("00", CultureInfo.InvariantCulture);
            var sl = i < loadout.Slots.Length ? loadout.Slots[i] : null;
            if (sl is null || !equipByKey.TryGetValue(sl.ItemKey, out var eq))
            {
                emptySlots.Add(pos);
                continue;
            }
            var calc = BuildWorkshopCalculator.ComputeSlotCalc(sl, affixById);
            var rows = new List<(string Text, bool Secondary)>();
            for (int k = 0; k < sl.Sockets.Length; k++)
            {
                var sock = sl.Sockets[k];
                if (sock is null || !affixById.TryGetValue(sock.AffixId, out var it))
                {
                    rows.Add(($"{k + 1} · 空孔", true));
                    continue;
                }
                var rar = BuildWorkshopCalculator.GetRarity(it, sock.Tier);
                var det = k < calc.SocketDetails.Count ? calc.SocketDetails[k] : null;
                string label = string.IsNullOrEmpty(it.Target) ? it.Name : $"{it.Target} · {it.Name}";
                string amp = det is { Boosted: true } ? $" · +{Math.Round(det.AmpPct):0}% 增幅" : "";
                string preview = BuildWorkshopCalculator.FormatAffixPreview(it, sock.Tier, det?.AmpMult ?? 1.0);
                rows.Add(($"{k + 1} · {label}（{rar.Label}{amp}）{(string.IsNullOrEmpty(preview) ? "" : " — " + preview)}", false));
            }
            groups.Add(($"{pos}　{eq.Name}", icons?.GetIcon(eq.IconKey), rows));
        }

        if (emptySlots.Count > 0)
            groups.Add(($"空装备位　{string.Join(" / ", emptySlots)}", null, [($"已装备 {6 - emptySlots.Count} / 6 格", true)]));

        if (loadout.SouvenirIds is { Length: > 0 } ids)
            groups.Add(($"纪念品　{ids.Length} / 12", null,
                [(string.Join("、", ids.Select(id => pack.Souvenirs?.FirstOrDefault(s => s.Id == id)?.Name ?? "未收录")), false)]));
        if (loadout.TreeMode is not null && totals.BlessingCount > 0 && pack.BlessingsTree is { } tree)
        {
            var routes = loadout.TreeMode == "full" ? "全部满级" : string.Join("、", tree.Tracks
                .Zip(loadout.TreeDepths!).Where(pair => pair.Second != '0').Select(pair => $"{pair.First.Name} {pair.Second} 阶"));
            groups.Add(($"永久升级 · {totals.BlessingCount} 项，共 {totals.BlessingPoints} 点", null, [(routes, false)]));
        }

        using var measure = Paint(22, Light);
        var page = new Page();
        _pages.Add(page);
        foreach (var (name, icon, rawRows) in groups)
        {
            var lines = new List<Line>();
            foreach (var (text, secondary) in rawRows)
            {
                foreach (string wrapped in Wrap(text, ContentWidth - 44, measure))
                    lines.Add(new Line(wrapped, secondary));
            }
            int full = Height(lines.Count);
            if (page.Groups.Count > 0 && full <= MaxY - StartY && page.End + full > MaxY)
            {
                page = new Page();
                _pages.Add(page);
            }
            int pos = 0;
            do
            {
                int fits = (MaxY - page.End - 72) / 32;
                if (fits < Math.Min(2, lines.Count - pos) || page.End + 72 > MaxY)
                {
                    page = new Page();
                    _pages.Add(page);
                    fits = (MaxY - StartY - 72) / 32;
                }
                int count = Math.Min(fits, lines.Count - pos);
                page.Groups.Add(new Fragment(name + (pos > 0 ? "（续）" : ""), icon, lines.GetRange(pos, count), page.End));
                pos += count;
                page.End += Height(count);
            } while (pos < lines.Count);
        }
    }

    private static int Height(int lines) => 72 + lines * 32;

    public byte[] Render(int index, bool webp = false)
    {
        var page = _pages[Math.Clamp(index, 0, _pages.Count - 1)];
        int height = Math.Max(600, page.End + 66);
        using var surface = SKSurface.Create(new SKImageInfo(Width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        var c = surface.Canvas;
        c.Clear(Paper);

        using var border = new SKPaint { Color = Rule, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f };
        using var panelPaint = new SKPaint { Color = Panel, IsAntialias = true };
        using var metricPaint = new SKPaint { Color = MetricBg, IsAntialias = true };
        using var accentPaint = Paint(16, Accent, true);
        using var titlePaint = Paint(34, Ink, true);
        using var subPaint = Paint(20, Light);
        using var headingPaint = Paint(23, Ink, true);
        using var bodyPaint = Paint(21, Light);
        using var secondaryPaint = Paint(20, Muted);
        using var metricLabelPaint = Paint(16, Muted);
        using var metricValPaint = Paint(22, Ink, true);
        using var footPaint = Paint(17, Muted);

        // Header
        c.DrawText("BUILD", Margin, 54, accentPaint);
        float titleWidth = ContentWidth - (_portrait is null ? 0 : 132);
        string heading = _title;
        if (titlePaint.MeasureText(heading) > titleWidth)
        {
            string first = Wrap(heading, titleWidth - titlePaint.MeasureText("…"), titlePaint)[0];
            heading = first + "…";
        }
        c.DrawText(heading, Margin, 96, titlePaint);
        c.DrawText(_subtitle, Margin, 128, subPaint);
        if (_portrait is not null) DrawImage(c, _portrait, new SKRect(Width - Margin - 116, 44, Width - Margin, 110));

        // 3x3 Metrics grid
        int cellW = (ContentWidth - 20) / 3;
        int cellH = 42;
        for (int i = 0; i < _metrics.Length; i++)
        {
            int col = i % 3, row = i / 3;
            float rx = Margin + col * (cellW + 10);
            float ry = 148 + row * (cellH + 6);
            var rect = new SKRect(rx, ry, rx + cellW, ry + cellH);
            c.DrawRoundRect(rect, 6, 6, metricPaint);
            c.DrawRoundRect(rect, 6, 6, border);
            c.DrawText(_metrics[i].Label, rx + 12, ry + 27, metricLabelPaint);
            float vw = metricValPaint.MeasureText(_metrics[i].Value);
            c.DrawText(_metrics[i].Value, rx + cellW - 12 - vw, ry + 28, metricValPaint);
        }

        // Slot cards
        foreach (var f in page.Groups)
        {
            var rect = new SKRect(Margin, f.Y, Width - Margin, f.Y + Height(f.Lines.Count) - 14);
            c.DrawRoundRect(rect, 8, 8, panelPaint);
            c.DrawRoundRect(rect, 8, 8, border);
            int x = Margin + 18;
            if (f.Icon is not null)
            {
                DrawImage(c, f.Icon, new SKRect(x, f.Y + 13, x + 44, f.Y + 45));
                x += 54;
            }
            c.DrawText(f.Title, x, f.Y + 37, headingPaint);
            int y = f.Y + 72;
            foreach (var line in f.Lines)
            {
                c.DrawText(line.Text, Margin + 20, y, line.Secondary ? secondaryPaint : bodyPaint);
                y += 32;
            }
        }

        c.DrawText(_footer, Margin, height - 24, footPaint);
        string paging = PageCount > 1 ? $"第 {index + 1} / {PageCount} 页" : "";
        if (paging.Length > 0) c.DrawText(paging, Width - Margin - footPaint.MeasureText(paging), height - 24, footPaint);

        using var snapshot = surface.Snapshot();
        using var data = webp ? snapshot.Encode(SKEncodedImageFormat.Webp, 90) : snapshot.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private void DrawImage(SKCanvas canvas, IImage image, SKRect bounds)
    {
        if (LocalIconCatalog.BitmapOf(image) is not { } bmp) return;
        if (!_pictures.TryGetValue(bmp, out var sk))
        {
            using var ms = new MemoryStream();
            bmp.Save(ms);
            sk = SKBitmap.Decode(ms.ToArray());
            if (sk is null) return;
            _pictures[bmp] = sk;
        }
        canvas.DrawBitmap(sk, bounds);
    }

    private static SKPaint Paint(float size, SKColor color, bool bold = false) =>
        new() { Color = color, TextSize = size, IsAntialias = true, Typeface = bold ? Bold.Value : Body.Value };

    private static SKTypeface Typeface(bool bold)
    {
        var style = bold ? SKFontStyle.Bold : SKFontStyle.Normal;
        foreach (string f in new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Segoe UI" })
        {
            var tf = SKTypeface.FromFamilyName(f, style);
            if (tf is not null && tf.FamilyName.Contains(f, StringComparison.OrdinalIgnoreCase)) return tf;
            tf?.Dispose();
        }
        return SKTypeface.Default;
    }

    private static List<string> Wrap(string text, float maxWidth, SKPaint paint)
    {
        var lines = new List<string>();
        if (string.IsNullOrEmpty(text)) return lines;
        int start = 0;
        while (start < text.Length)
        {
            int end = start + 1;
            while (end <= text.Length && paint.MeasureText(text[start..end]) <= maxWidth) end++;
            int take = Math.Max(1, end - start - 1);
            lines.Add(text.Substring(start, take));
            start += take;
        }
        return lines;
    }

    public void Dispose()
    {
        foreach (var sk in _pictures.Values) sk.Dispose();
        _pictures.Clear();
    }
}

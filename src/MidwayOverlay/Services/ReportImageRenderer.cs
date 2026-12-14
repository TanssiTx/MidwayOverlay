using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using MidwayOverlay.ViewModels;
using SkiaSharp;

namespace MidwayOverlay.Services;

public enum ReportImageScope { SummaryCard, Team, Player, Rounds }

/// <summary>战报图片单独排版；页眉、物品标题和孔位顺序不依赖窗口滚动位置。</summary>
public sealed class ReportImageDocument : IDisposable
{
    private const int Width = 864, Margin = 44, ContentWidth = Width - 2 * Margin, StartY = 178, MaxY = 1370;
    private static readonly SKColor Paper = SKColor.Parse("#0b1420"), Panel = SKColor.Parse("#142230"),
        Ink = SKColor.Parse("#f3ede0"), Light = SKColor.Parse("#cbd5dc"), Muted = SKColor.Parse("#98aab7"),
        Accent = SKColor.Parse("#f0c48b"), Green = SKColor.Parse("#82d6a8"), Rule = SKColor.Parse("#324151");
    private static readonly Lazy<SKTypeface> Body = new(() => Typeface(false));
    private static readonly Lazy<SKTypeface> Bold = new(() => Typeface(true));
    private readonly List<Page> _pages = [];
    private readonly Dictionary<Bitmap, SKBitmap> _pictures = [];
    private readonly string _title, _metadata, _source;
    private readonly bool _won;
    public int PageCount => _pages.Count;
    public string Kind { get; }

    private sealed record Row(string Left, string Right = "", bool Secondary = false);
    private sealed record Group(string Name, List<Row> Rows, IImage? Image = null, string Tail = "");
    private sealed record Line(string Text, string Right, bool Secondary);
    private sealed record Fragment(string Title, IImage? Image, string Tail, List<Line> Lines, int Y);
    private sealed class Page { public List<Fragment> Groups { get; } = []; public int End = StartY; }

    public ReportImageDocument(ReportRunDisplay run, ReportPlayerCard? player, ReportImageScope scope, bool includeMatchId)
    {
        _won = run.Won;
        Kind = scope switch
        {
            ReportImageScope.SummaryCard => "综合战报",
            ReportImageScope.Player => "英雄配装",
            ReportImageScope.Rounds => "逐关记录",
            _ => "队伍战报"
        };
        _title = scope switch
        {
            ReportImageScope.SummaryCard => player is not null ? $"{player.Name} · {run.Title}" : run.Title,
            ReportImageScope.Player => player?.Name ?? "英雄待确认",
            ReportImageScope.Rounds => "逐关记录",
            _ => run.Title
        };
        _metadata = string.Join("    /    ", new[] {
            scope == ReportImageScope.SummaryCard && player?.Player.Level is { } lv ? $"{lv} 级" : "",
            run.Difficulty, run.Duration == "—" ? "" : run.Duration,
            scope == ReportImageScope.Team ? "队伍总览" : scope == ReportImageScope.SummaryCard ? "" : run.Title,
            scope == ReportImageScope.Rounds ? player?.Name : "" }
            .Where(s => !string.IsNullOrEmpty(s)));
        _source = run.Coverage + "  ·  " + run.Source +
                  (includeMatchId && run.Run.MatchId is { } id ? $"  ·  比赛 {id}" : "");
        var groups = Groups(run, player, scope);
        using var measure = Paint(23, Light);
        var page = new Page();
        _pages.Add(page);
        foreach (var group in groups)
        {
            var lines = new List<Line>();
            foreach (var row in group.Rows)
            {
                var rightWidth = row.Right.Length == 0 ? 0 : measure.MeasureText(row.Right) + 30;
                int i = 0;
                foreach (string line in Wrap(row.Left, ContentWidth - 44 - rightWidth, measure))
                    lines.Add(new(line, i++ == 0 ? row.Right : "", row.Secondary));
            }
            int full = Height(lines.Count);
            if (page.Groups.Count > 0 && full <= MaxY - StartY && page.End + full > MaxY)
            { page = new Page(); _pages.Add(page); }
            int pos = 0;
            do
            {
                int fits = (MaxY - page.End - 74) / 34;
                if (fits < Math.Min(2, lines.Count-pos) || page.End + 74 > MaxY)
                { page = new Page(); _pages.Add(page); fits = (MaxY - StartY - 74) / 34; }
                int count = Math.Min(fits, lines.Count - pos);
                page.Groups.Add(new(group.Name + (pos > 0 ? "（续）" : ""), group.Image, group.Tail,
                    lines.GetRange(pos, count), page.End));
                pos += count; page.End += Height(count);
            } while (pos < lines.Count);
        }
    }

    private static int Height(int lines) => 74 + lines * 34;

    private static List<Group> Groups(ReportRunDisplay run, ReportPlayerCard? p, ReportImageScope scope)
    {
        var groups = new List<Group>();
        if (scope == ReportImageScope.SummaryCard)
        {
            if (p is not null)
            {
                var m = p.Metrics;
                groups.Add(new(p.RosterCaption, [
                    new($"总伤害  {m[0].Value}     /     首领伤害  {m[1].Value}", p.Player.Cogs is { } c ? $"{c} 齿轮" : ""),
                    new($"杀敌  {m[2].Value}     治疗  {m[3].Value}     承受伤害  {m[4].Value}     死亡  {m[5].Value}"),
                    new(p.DamageSplit, Secondary: true),
                ], p.Portrait));
            }
            if (run.Players.Length > 0)
            {
                var teamRows = run.Players.Select(hero =>
                    new Row($"{hero.RosterCaption}   总伤害 {hero.Metrics[0].Value}   /   治疗 {hero.Metrics[3].Value}",
                        hero.Player.Cogs is { } c ? $"{c} 齿轮" : "", Secondary: hero != p)).ToList();
                groups.Add(new("队伍表现", teamRows));
            }
            if (p is not null)
            {
                foreach (var item in p.MainItems)
                {
                    var rows = item.Affixes.Select(aff =>
                        new Row($"{aff.Position}  {aff.Title}（{aff.RankBadge}{(aff.HasBonusPct ? $" · {aff.BonusBadge}" : "")}）",
                            Secondary: false)).ToList();
                    if (rows.Count == 0) rows.Add(new(item.AffixCount, Secondary: true));
                    groups.Add(new(item.Name, rows, item.Icon, item.Location));
                }
                if (p.Souvenirs.Length > 0)
                    groups.Add(new("持有纪念品", [new(string.Join("、", p.Souvenirs.Select(s => s.Name)))]));
            }
        }
        else if (scope == ReportImageScope.Team)
        {
            foreach (var hero in run.Players)
            {
                var m = hero.Metrics;
                groups.Add(new(hero.RosterCaption, [
                    new($"总伤害  {m[0].Value}     /     首领伤害  {m[1].Value}"),
                    new($"杀敌  {m[2].Value}     治疗  {m[3].Value}     承受伤害  {m[4].Value}     死亡  {m[5].Value}"),
                    new("装备   " + string.Join("、",hero.Items.Where(i => !i.Item.IsSouvenir).Select(i=>i.Name)).DefaultText("未取得"), Secondary:true),
                    new("纪念品   " + string.Join("、",hero.Items.Where(i => i.Item.IsSouvenir).Select(i=>i.Name))
                        .DefaultText(run.Detailed ? "结算未列出" : "未取得"), Secondary:true)
                ], hero.Portrait, hero.Player.Cogs is { } cogs ? $"{cogs} 齿轮" : ""));
            }
            if (groups.Count == 0) groups.Add(new("最后观察到的背包", [new(run.LatestInventory)]));
        }
        else if (scope == ReportImageScope.Player && p is not null)
        {
            groups.Add(new("英雄结算", [new($"总伤害  {p.Metrics[0].Value}", p.Player.Cogs is { } c ? $"{c} 齿轮" : ""),
                new(p.DamageSplit, Secondary: true), new(p.LoadoutSummary)], p.Portrait));
            foreach (var item in p.Items)
            {
                var rows = new List<Row>();
                foreach (var aff in item.Affixes)
                {
                    rows.Add(new($"{aff.Position}   {aff.Title}"));
                    rows.Add(new(aff.Detail, Secondary:true));
                }
                if (rows.Count == 0) rows.Add(new(item.AffixCount, Secondary:true));
                groups.Add(new(item.Name, rows, item.Icon, item.Location));
            }
            if (!run.Detailed) groups.Add(new("资料范围", [new("基础战绩未提供逐件强化。",Secondary:true)]));
        }
        else if (scope == ReportImageScope.Rounds && p is not null)
        {
            foreach (var round in p.Rounds)
            {
                var rows = new List<Row> { new($"{p.Name}   {round.PersonalGold} 金", $"全队   {round.TeamGold} 金") };
                if (round.Objective.Length > 0) rows.Add(new(round.Objective, Secondary:true));
                groups.Add(new(round.Title,rows,Tail:round.Stars));
            }
            if (groups.Count == 0) groups.Add(new("逐关记录", [new("此战报未提供逐关明细。")]));
        }
        if (groups.Count == 0) groups.Add(new("暂无详情", [new("此战报尚未取得该部分数据。")]));
        return groups;
    }

    public byte[] Render(int pageIndex, bool webp = false)
    {
        var page = _pages[pageIndex];
        int height = page.End + 61;
        using var surface = SKSurface.Create(new SKImageInfo(Width,height,SKColorType.Bgra8888,SKAlphaType.Opaque))
            ?? throw new IOException("无法创建战报画布。");
        var canvas = surface.Canvas; canvas.Clear(Paper);
        using var brush = new SKPaint { IsAntialias=true };
        using (var gradient = SKShader.CreateLinearGradient(new(0,0), new(Width,160),
                 [SKColor.Parse("#22394a"), SKColor.Parse("#10212c"), SKColor.Parse("#102036")], null,SKShaderTileMode.Clamp))
        { brush.Shader=gradient; canvas.DrawRect(0,0,Width,154,brush); brush.Shader=null; }
        // 页眉纹样是工具箱自身的六边形；不使用游戏结算截图或玩家头像。
        canvas.Save(); canvas.ClipRect(new SKRect(0,0,Width,154)); brush.Style=SKPaintStyle.Stroke;
        for (int k=0;k<3;k++) { brush.Color=new SKColor(230,194,139,(byte)(48-k*9)); brush.StrokeWidth=2;
            using var hex=new SKPath();
            float radius=39+k*20; for(int j=0;j<6;j++) { float a=(float)(Math.PI*j/3-Math.PI/2);
                var pt=new SKPoint(Width-65+MathF.Cos(a)*radius,62+MathF.Sin(a)*radius);
                if(j==0)hex.MoveTo(pt);else hex.LineTo(pt); } hex.Close();canvas.DrawPath(hex,brush); }
        canvas.Restore();brush.Style=SKPaintStyle.Fill;brush.Color=Accent;canvas.DrawRect(Margin,25,27,3,brush);
        using var eyebrow=Paint(18,Accent,true); canvas.DrawText("迷乱奇境   /   " + Kind,Margin+40,32,eyebrow);
        using var title=Paint(46,_won ? Green : Ink,true);canvas.DrawText(_title,Margin,94,title);
        using var sub=Paint(20,Light);canvas.DrawText(_metadata,Margin,133,sub);
        using var gt=Paint(27,Ink,true);using var tail=Paint(19,Accent);using var text=Paint(23,Ink);
        using var secondary=Paint(22,Muted);
        foreach(var g in page.Groups)
        {
            int h=Height(g.Lines.Count)-12;float x=Margin+17;
            brush.Color=Panel;canvas.DrawRoundRect(new SKRect(Margin,g.Y,Width-Margin,g.Y+h),6,6,brush);
            if(LocalIconCatalog.BitmapOf(g.Image) is { } icon)
            {
                if(!_pictures.TryGetValue(icon,out var bmp))
                {
                    using var stream=new MemoryStream();icon.Save(stream);stream.Position=0;
                    bmp=SKBitmap.Decode(stream);if(bmp is not null)_pictures.Add(icon,bmp);
                }
                if (bmp is not null)
                {
                    float scale = Math.Min(64f / bmp.Width, 35f / bmp.Height);
                    float width = bmp.Width * scale, iconHeight = bmp.Height * scale, top = g.Y + 9 + (35 - iconHeight) / 2;
                    canvas.DrawBitmap(bmp, new SKRect(x, top, x + width, top + iconHeight)); x += width + 11;
                }
            }
            float tw=tail.MeasureText(g.Tail);
            // 标题通常是短物品名；未知的长名称需要完整呈现，因此按剩余宽度缩放标题。
            float space=Width-Margin-17-x-(g.Tail.Length>0 ? tw+15 : 0);
            canvas.Save();canvas.Translate(x,g.Y+36);float factor=Math.Min(1,space/Math.Max(1,gt.MeasureText(g.Title)));
            canvas.Scale(factor,factor);canvas.DrawText(g.Title,0,0,gt);canvas.Restore();
            canvas.DrawText(g.Tail,Width-Margin-17-tw,g.Y+34,tail);
            brush.Color=Rule;canvas.DrawRect(Margin+17,g.Y+50,ContentWidth-34,1,brush);
            float baseline=g.Y+78;
            foreach(var l in g.Lines)
            {
                var pen=l.Secondary?secondary:text;canvas.DrawText(l.Text,Margin+20,baseline,pen);
                if(l.Right.Length>0)canvas.DrawText(l.Right,Width-Margin-18-pen.MeasureText(l.Right),baseline,pen);
                baseline+=34;
            }
        }
        using var footer=Paint(17,Muted);canvas.DrawText(_source,Margin,height-25,footer);
        string paging=$"{pageIndex+1} / {_pages.Count}";canvas.DrawText(paging,Width-Margin-footer.MeasureText(paging),height-25,footer);
        using var image=surface.Snapshot();
        using var bytes=webp ? image.Encode(SKEncodedImageFormat.Webp, 90) : image.Encode(SKEncodedImageFormat.Png, 100);
        return bytes?.ToArray() ?? throw new IOException("无法编码战报图片。");
    }

    private static IEnumerable<string> Wrap(string value,float width,SKPaint pen)
    {
        foreach(string paragraph in value.Split('\n'))
        {
            if(paragraph.Length==0) { yield return ""; continue; }
            var starts=StringInfo.ParseCombiningCharacters(paragraph);int start=0;
            while(start<starts.Length)
            {
                int lo=start+1,hi=starts.Length;
                while(lo<hi)
                {
                    int m=(lo+hi+1)/2;int end=m==starts.Length?paragraph.Length:starts[m];
                    if(pen.MeasureText(paragraph[starts[start]..end])<=width)lo=m;else hi=m-1;
                }
                if(lo<starts.Length)
                {
                    // 在物品或数值边界换行，避免把「慧夜对剑」的最后一个字单独留在下一行。
                    for(int cut=lo;cut>start+(lo-start)/2;cut--)
                    {
                        char sep=paragraph[starts[cut]-1];
                        if(char.IsWhiteSpace(sep)||sep is '、' or '；' or '·') {lo=cut;break;}
                    }
                }
                yield return paragraph[starts[start]..(lo==starts.Length?paragraph.Length:starts[lo])].Trim(); start=lo;
            }
        }
    }
    private static SKTypeface Typeface(bool bold)
    {
        var style=bold?SKFontStyle.Bold:SKFontStyle.Normal;
        foreach(var family in new[]{"Microsoft YaHei UI","Microsoft YaHei","Noto Sans CJK SC","PingFang SC"})
        {
            var t=SKTypeface.FromFamilyName(family,style);
            if(t is null)continue;
            using var check=new SKPaint { Typeface=t };
            if(check.ContainsGlyphs("迷乱奇境战报")) return t;
            t.Dispose();
        }
        return SKFontManager.Default.MatchCharacter('战') ?? SKTypeface.Default;
    }
    private static SKPaint Paint(float size,SKColor color,bool strong=false)=>new() {
        IsAntialias=true,Typeface=strong?Bold.Value:Body.Value,TextSize=size,Color=color,SubpixelText=true
    };
    public void Dispose(){foreach(var picture in _pictures.Values)picture.Dispose();_pictures.Clear();}
}

internal static class ReportString
{
    internal static string DefaultText(this string text,string fallback) => text.Length == 0 ? fallback : text;
}

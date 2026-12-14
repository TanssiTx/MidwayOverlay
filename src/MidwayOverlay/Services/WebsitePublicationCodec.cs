using System.Text.Json;
using System.Collections.Immutable;
using System.Text.RegularExpressions;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

internal static partial class WebsitePublicationCodec
{
    internal const string Format="midway-publication-v1", FileFormat="midway-publication-file-v1";
    internal const int BodyLimit=128*1024;
    internal static bool ValidId(string? id) => id is {Length:22} && id.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_');
    [GeneratedRegex(@"[a-z][a-z0-9+.-]*://|www\.|[a-z0-9-]+\.[a-z]{2,}(?:\b|/)|[\w.+-]+@[\w.-]+\.[a-z]{2,}|(?:微信|wechat|vx|qq)\s*[:：号]?\s*[a-z0-9_-]{4,}|[0-9]{9,}",RegexOptions.IgnoreCase)]
    private static partial Regex Contact();
    internal static void CheckText(string? text,int max,bool required=false)
    {
        if(text is null || text.Length>max || required && string.IsNullOrWhiteSpace(text) ||
            text.Any(c=>char.IsControl(c)&&c!='\n') || Contact().IsMatch(text))
            throw new InvalidDataException($"请输入不超过 {max} 字的纯文本，不含链接、账号编号或联系方式。");
    }
    internal static JsonElement ProjectReport(MatchReport report,int slot,ActivityCatalog catalog)
    {
        using var doc=JsonDocument.Parse(PortableSettlementCodec.WritePortableJson(report,catalog,true,slot));
        return doc.RootElement.Clone();
    }
    // 线上方案使用纪念品目标；升级预览仅随本地方案和图鉴链接保存。
    internal static PublicationBuild ProjectBuild(BuildPlan p) => new(p.Revision,p.HeroKey,p.Goals,
        p.Loadout is { } l ? new BuildLoadout(l.Level, l.Slots) : null);
    internal static MatchReport OriginReport(BuildReportOrigin origin)
    {
        if(origin.PublicationId is { } id)return PortableSettlementCodec.ReadPublicReport(origin.Settlement,id);
        if(!PortableSettlementCodec.TryReadPortableJson(origin.Settlement,null,ReportSource.SavedJson,out var r) || r is null)
            throw new InvalidDataException("方案没有有效的来源战报。");
        return r;
    }
    internal static PublicationFile ReadFile(JsonElement root)
    {
        var file=root.Deserialize(OverlayJsonContext.Default.PublicationFile);
        if(file?.Format!=FileFormat || !ValidId(file.PublicationId) || file.Publication is not { Format:Format } p ||
            p.Build is null && p.Report is null) throw new InvalidDataException("网站作品文件无效。");
        CheckText(p.Title,64,true);CheckText(p.Description,360);CheckText(p.Author,32);
        if(p.Build is { } b && !BuildLibraryStore.Valid(new("check",b.Revision,p.Title,b.HeroKey,b.Goals,b.Loadout)))
            throw new InvalidDataException("网站作品中的方案或装备栏无效。");
        if(p.Report is {} report) _=PortableSettlementCodec.ReadPublicReport(report,file.PublicationId);
        return file;
    }
    internal static BuildPlan AsPlan(PublicationFile file,ActivityCatalog catalog)
    {
        var p=file.Publication; var b=p.Build??throw new InvalidDataException("仅含战报，请在战报页打开。");
        BuildReportOrigin? origin=null;
        if(p.Report is { } raw)
        {
            var r=PortableSettlementCodec.ReadPublicReport(raw,file.PublicationId);
            var slot=r.PublicationPlayerSlot!.Value;
            origin=new(slot,ProjectReport(r,slot,catalog),file.PublicationId);
        }
        var goals=b.Goals.Select(g=>g with { Keys=[..g.Keys.Select(k=>catalog.Find(k)?.Key??k)] }).ToImmutableArray();
        return new(Guid.NewGuid().ToString("N"),1,p.Title,b.HeroKey,goals,b.Loadout,origin,p.CatalogRevision);
    }
    internal static byte[] ExportPlan(BuildPlan plan)
    {
        if(plan.Origin is { PublicationId:{ } id } o)
            return JsonSerializer.SerializeToUtf8Bytes(new PublicationFile(FileFormat,id,new(Format,plan.Name,"","",plan.CatalogRevision??"unknown",ProjectBuild(plan),o.Settlement)),
                OverlayJsonContext.Default.PublicationFile);
        return JsonSerializer.SerializeToUtf8Bytes(new BuildPackage("midway-build-package-v1",plan),OverlayJsonContext.Default.BuildPackage);
    }
    internal static byte[] Request(WebsitePublication work,bool submit)
    {
        CheckText(work.Title,64,true);CheckText(work.Author,32);CheckText(work.Description,360);
        static bool Key(string? k)=>k is {Length:>0 and <=128} && char.IsAsciiLetter(k[0]) && k.All(c=>char.IsAsciiLetterOrDigit(c)||c is '_' or '-');
        if(work.Build is {} b && (b.HeroKey is not null && !Key(b.HeroKey) || b.Goals.IsDefaultOrEmpty || b.Goals.Length>512 ||
            b.Goals.Any(g=>!Enum.IsDefined(g.Kind)||g.Keys.IsDefaultOrEmpty||g.Keys.Length>64||g.Keys.Any(k=>!Key(k))||g.Quantity is <1 or >99 ||
                g.MinLevel is <1 or >99 || g.CarrierKey is not null && !Key(g.CarrierKey)) ||
            b.Loadout?.Slots.OfType<BuildSlotConfig>().Any(s=>!Key(s.ItemKey)||s.Sockets.OfType<BuildSocketEntry>().Any(a=>!Key(a.AffixId)))==true))
            throw new InvalidDataException("方案的目标或游戏数据键不符合公开分享格式。");
        using var buffer=new MemoryStream();
        using(var writer=new Utf8JsonWriter(buffer,new JsonWriterOptions{Encoder=System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All)}))
            JsonSerializer.Serialize(writer,new PublicationRequest(submit?"plaza":"link",work),OverlayJsonContext.Default.PublicationRequest);
        if(buffer.Length>BodyLimit)throw new InvalidDataException("公开内容超过 128 KiB。请选择仅 Build，或使用离线文件。");
        return buffer.ToArray();
    }
}

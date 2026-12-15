using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using MidwayOverlay.Services;

namespace MidwayOverlay.ViewModels;

public sealed record ReportMetric(string Label, string Value, string Sub = "")
{
    public bool HasSub => Sub.Length > 0;
}

public sealed record ReportBreakdown(string Title, string Subtitle, string Value, double SharePercent = 0, string ShareText = "")
{
    public IImage? Icon { get; init; }
    public bool HasIcon => Icon is not null;
    public bool HasSubtitle => Subtitle.Length > 0;
    public bool HasShare => ShareText.Length > 0;
    public double BarWidth => Math.Clamp(SharePercent * 2.2, 4, 220);
}

public sealed record ReportTimelineRow(string When, string Title, string Detail);

public sealed record ReportRoundRow(string Title, string Stars, string PersonalGold, string TeamGold, string Objective)
{
    public IImage? Icon { get; init; }
    public bool HasIcon => Icon is not null;
    public bool HasObjective => Objective.Length > 0;
}

public sealed record ReportStatTotal(string Label, string Value, bool Partial = false)
{
    public string Suffix => Partial ? "含未确认档位" : "词条合计";
}

public sealed record ReportCarrierLink(int ItemRecordIndex, string Name, IImage? Icon, int Count)
{
    public bool HasIcon => Icon is not null;
    public string DisplayLabel => Count > 1 ? $"{Name} ×{Count}" : Name;
}

public sealed record ReportEldritchItem(string Name, string SourceKind, string CarrierName, int ItemRecordIndex, IImage? CarrierIcon)
{
    public bool HasIcon => CarrierIcon is not null;
    public bool IsPrimary => SourceKind == "主孔";
}

public sealed record ReportSouvenirPill(string Key, string Name, string Description, IImage? Icon)
{
    public bool HasIcon => Icon is not null;
    public string TooltipText => Description.Length > 0 ? $"{Name}\n{Description}" : Name;
}

public sealed record ReportAffixRow(
    MatchAffix Fact,
    string Title,
    string Rank,
    string Augment,
    string Extra,
    string Position,
    string Carrier,
    string[] Targets,
    string BaseValues)
{
    public int ItemRecordIndex { get; init; }
    public IImage? Icon { get; init; }
    public bool HasIcon => Icon is not null;
    public string CarrierName { get; init; } = "";
    public string RankBadge { get; init; } = "普通";
    public bool IsUncommon { get; init; }
    public bool IsRare { get; init; }
    public bool IsLegendary { get; init; }
    public bool IsAncient { get; init; }
    public bool IsEldritch { get; init; }
    public string EffectiveValues { get; init; } = "";
    public bool HasExtra => Extra.Length > 0;
    public bool HasBaseValues => BaseValues.Length > 0;
    public bool HasEffectiveValues => EffectiveValues.Length > 0;
    public bool HasBonusPct => Fact.BonusPct is > 0;
    public string CarrierPosition => $"{Carrier} · {Position}";
    public string BonusBadge => Fact.BonusPct is > 0 and var b ? $"增幅 +{b}%" : "";
    public string Detail => string.Join(" · ", new[] { Rank, Augment, Extra }.Where(t => t.Length > 0));
}

public enum ReportOverviewCategory { Souvenir, Skill, Other }

public sealed record ReportEffectGroup(string Name, IReadOnlyList<ReportAffixRow> Rows)
{
    public ReportOverviewCategory Category { get; init; } = ReportOverviewCategory.Other;
    public IImage? Icon { get; init; }
    public bool HasIcon => Icon is not null;
    public string CategoryBadge => Category switch
    {
        ReportOverviewCategory.Souvenir => "纪念品",
        ReportOverviewCategory.Skill => "英雄技能",
        _ => "其他强化",
    };
    public string CountLabel => $"{Rows.Count} 次强化";
    public string HeaderSummary => $"{Name}   ·   {CountLabel}";
    public ReportStatTotal[] AggregatedTotals { get; init; } = [];
    public ReportCarrierLink[] CarrierLinks { get; init; } = [];
    public bool HasAggregatedTotals => AggregatedTotals.Length > 0;
    public bool HasCarrierLinks => CarrierLinks.Length > 0;
}

public sealed partial class ReportItemCard : ObservableObject
{
    public required MatchItem Item { get; init; }
    public string ItemKey => Item.Key;
    public bool CanInspectEquipment => !Item.IsSouvenir && !string.IsNullOrEmpty(Item.Key);
    public required string Name { get; init; }
    public required string Location { get; init; }
    public string Description { get; init; } = "";
    public IImage? Icon { get; init; }
    public bool HasIcon => Icon is not null;
    public string Sigil => Name.Length == 0 ? "·" : Name[..1];
    public required ReportAffixRow[] Affixes { get; init; }
    public required string AffixCount { get; init; }
    public bool HasAffixes => Affixes.Length > 0;
    public bool HasDescription => Description.Length > 0;
    public bool InlineDescription => HasDescription && !HasAffixes;
    public bool MoreDescription => HasDescription && HasAffixes;
    [ObservableProperty] private bool _expanded;
    [ObservableProperty] private bool _highlighted;
}

public sealed partial class ReportPlayerCard : ObservableObject
{
    public required MatchPlayer Player { get; init; }
    public bool Detailed { get; init; }
    public required string Name { get; init; }
    public required string? HeroKey { get; init; }
    public IImage? Portrait { get; init; }
    public required ReportMetric[] Metrics { get; init; }
    public required ReportItemCard[] Items { get; init; }
    public required ReportItemCard[] MainItems { get; init; }
    public required ReportSouvenirPill[] Souvenirs { get; init; }
    public required ReportEffectGroup[] Effects { get; init; }
    public required ReportEffectGroup[] SouvenirOverview { get; init; }
    public required ReportEffectGroup[] SkillOverview { get; init; }
    public required ReportEffectGroup[] OtherOverview { get; init; }
    public required ReportEldritchItem[] EldritchItems { get; init; }
    public string EquipmentCdrSummary { get; init; } = "";
    public string TeamDamageShareText { get; init; } = "";
    public required ReportBreakdown[] DamageSources { get; init; }
    public required ReportBreakdown[] HealingSources { get; init; }
    public required ReportBreakdown[] BossSources { get; init; }
    public required string Abilities { get; init; }
    public required string Accolades { get; init; }
    public string[] AccoladeList { get; init; } = [];
    public required string Upgrades { get; init; }
    public required string DamageSplit { get; init; }
    public required string CogsSummary { get; init; }
    public required ReportRoundRow[] Rounds { get; init; }
    public bool HasAccolades => Accolades.Length > 0;
    public bool HasAbilities => Abilities.Length > 0;
    public bool HasEffects => Effects.Length > 0;
    public bool HasSouvenirs => Souvenirs.Length > 0;
    public bool HasSouvenirOverview => SouvenirOverview.Length > 0;
    public bool HasSkillOverview => SkillOverview.Length > 0;
    public bool HasOtherOverview => OtherOverview.Length > 0 || EquipmentCdrSummary.Length > 0;
    public bool HasEquipmentCdr => EquipmentCdrSummary.Length > 0;
    public bool HasEldritch => EldritchItems.Length > 0;
    public string EldritchCountLabel => $"{EldritchItems.Length} 条效果";
    public bool HasPortrait => Portrait is not null;
    public bool HasScepterEffect => Player.HasScepter == true || Items.Any(i => i.Item.Key == "item_ultimate_scepter" || i.Item.ItemId == 108);
    public bool HasShardEffect => Player.HasShard == true || Items.Any(i => i.Item.Key == "item_aghanims_shard" || i.Item.ItemId == 609);
    public string RosterCaption => Player.Level is { } n ? $"{Name} · {n} 级" : Name;
    public string LevelBadge => Player.Level is { } n ? $"Lv.{n}" : "";
    public bool HasLevel => Player.Level.HasValue;
    public string BlessingPointsBadge => Player.BlessingPoints is > 0 and var bp ? $"祝福点数 {bp}" : "";
    public bool HasBlessingPoints => Player.BlessingPoints is > 0;
    public string CogsLabel => Player.Cogs is { } n ? $"{n} 齿轮" : "齿轮未取得";
    public string LoadoutSummary => Detailed
        ? $"{Items.Count(x => !x.Item.IsSouvenir)} 件装备 · {Items.Count(x => x.Item.IsSouvenir)} 件纪念品"
        : (Items.Length > 0 ? $"{Items.Count(x => !x.Item.IsSouvenir)} 件已记录装备" : "装备待确认") + " · 纪念品待补全";
    [ObservableProperty] private bool _isSelected;
}

public sealed class ReportRunDisplay
{
    // 来自 MidwayFullPack.json.gz 的真实装备通用冷却缩减数值
    private static readonly Dictionary<string, (string Name, int Pct)> EquipmentCdrRates = new(StringComparer.OrdinalIgnoreCase)
    {
        ["item_octarine_core"] = ("玲珑心", 20),
        ["item_dc_spell_prism"] = ("法术棱镜", 20),
        ["item_dc_quickening_charm"] = ("加速护符", 12),
        ["item_preserved_skull"] = ("坚韧之颅（光环）", 10),
        ["item_longclaws_amulet"] = ("长爪护符", 8),
    };

    public MatchRun Run { get; }
    public string Title { get; }
    public string Attribution { get; }
    public string Duration { get; }
    public string Difficulty { get; }
    public string RoundsBadge { get; }
    public string Source { get; }
    public string Coverage { get; }
    public string Notice { get; }
    public string Reference { get; }
    public string ReferenceTargets { get; }
    public bool HasReferenceTargets => ReferenceTargets.Length > 0;
    public bool Detailed => Run.Report?.Coverage == ReportCoverage.Detailed;
    public bool HasNotice => Notice.Length > 0;
    public bool HasReport => Run.Report is not null;
    public bool HasPlayers => Players.Length > 0;
    public bool Won => Run.Report?.Won == true;
    public bool IsLost => Run.Report?.Won == false;
    public bool HasDifficulty => Difficulty.Length > 0;
    public bool HasRoundsBadge => RoundsBadge.Length > 0;
    public string StatusLabel => Attribution + " · " + Coverage;
    public string LatestInventory { get; }
    public ReportTimelineRow[] Timeline { get; }
    public ReportPlayerCard[] Players { get; }
    public string Stamp => Run.StartedAt.ToLocalTime().ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
    public string HistoryLabel => Run.MatchId is { } id ? $"比赛 {id}" : Run.Report?.PublicationId is not null ? "网站分享 · 不公开比赛号" : "尚无比赛编号";

    public ReportRunDisplay(MatchRun run, ActivityCatalog catalog, IIconCatalog icons)
    {
        Run = run;
        var report = run.Report;
        Title = report?.Won switch
        {
            true => "获胜",
            false => "未通关",
            _ => run.Phase switch
            {
                RunPhase.Recording => "正在记录",
                RunPhase.Interrupted => "记录中断",
                RunPhase.Ended => "胜负待确认",
                _ => "结果待确认"
            }
        };
        Attribution = run.Phase == RunPhase.Reference ? "参考对局" :
            run.LocalPlayerSlot.HasValue || run.LocalHeroId.HasValue || !string.IsNullOrEmpty(run.HeroKey) ? "本人对局" : "归属待确认";
        Duration = Clock(report?.DurationSeconds);
        Difficulty = report?.AscensionLevel is >= 0 and var a ? $"难度 {a + 1} · " +
            (a switch { 0 => "小丑", 1 => "王牌小丑", 2 => "宫廷小丑", 3 => "花衣小丑", 4 => "木偶王", _ => "疯魔" }) : "";
        RoundsBadge = report?.Rounds is { Length: > 0 } rs ? $"{rs.Length} 关" : "";
        Source = report?.Source switch
        {
            ReportSource.OpenDota => "OpenDota",
            ReportSource.Replay => "本地录像",
            ReportSource.Metadata => "赛后元数据",
            ReportSource.SavedJson => "本地战绩文件",
            _ => "游戏推送"
        };
        Coverage = Detailed ? "活动详报" : report is not null ? "基础战报" : "局中记录";
        Notice = string.Join(" ", new[] { run.Notice, report?.DetailNotice }.Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x!.Contains('_') ? "数据包含无法识别的字段，可重试或导入同场录像。" : x).Distinct());
        Reference = run.ReferencePlan is { } plan ? $"{plan.Name} · 第 {plan.Revision} 版" +
            (run.Timeline.LastOrDefault(x => x.Kind is "plan" or "plan-ended")?.Kind == "plan-ended" ? "（已结束参考）" : "")
            : "本局未记录参考方案";
        ReferenceTargets = run.ReferencePlan is { } reference ? string.Join("\n", reference.Goals.Select((g, index) =>
            $"{index + 1}. {string.Join(" 或 ", g.Keys.Select(k => k switch { "shard" => "阿哈利姆魔晶", "scepter" => "阿哈利姆神杖", _ => Name(catalog, k, "未收录目标") }))}" +
            (g.Quantity > 1 ? $" ×{g.Quantity}" : "") + (g.Kind == BuildGoalKind.Affix && g.MinLevel > 1 ? $" · 至少 {g.MinLevel} 级" : "") +
            (g.CarrierKey is { Length: > 0 } carrier ? $" · 载体：{Name(catalog, carrier, "未收录装备")}" : ""))) : "";
        long teamTotalDamage = report?.Players.Sum(p => p.TotalDamage ?? 0) ?? 0;
        Players = report?.Players.OrderBy(x => x.Slot).Select(p => Player(p, report, teamTotalDamage, catalog, icons)).ToArray() ?? [];
        Timeline = run.Timeline.Reverse().Select(o => new ReportTimelineRow(
            o.GameTimeSeconds is { } time ? Clock(time) : o.ObservedAt.ToLocalTime().ToString("HH:mm:ss"),
            ObservationTitle(o), ObservationDetail(o, catalog))).ToArray();
        var last = run.Timeline.LastOrDefault(x => x.Inventory is not null);
        LatestInventory = last is null ? "未收到有效背包" : InventoryText(last.Inventory!, catalog);
    }

    internal static string Number(long? number) => number?.ToString("N0", CultureInfo.InvariantCulture) ?? "—";
    internal static string Clock(int? seconds) => seconds is { } n
        ? $"{(n < 0 ? "−" : "")}{Math.Abs((long)n) / 60}:{Math.Abs((long)n) % 60:00}" : "—";

    private static string ObservationTitle(RunObservation row) => row.Kind switch
    {
        "start" or "started" => "开始记录",
        "gap" => "本次推送资料不完整",
        "disconnect" => "对局记录中断",
        "resume" or "resumed" => "恢复记录",
        "end" or "ended" => "对局结束",
        "plan" => "参考方案已更新",
        "plan-ended" => "结束本局参考",
        "hero" => "确认参赛英雄",
        "upgrade" or "upgrades" => "升级效果变化",
        "inventory" => "背包变化",
        _ => row.Inventory is not null ? "背包快照" : "游戏状态变化"
    };

    private static string InventoryText(LiveInventorySlot[] slots, ActivityCatalog catalog) => slots.Length == 0
        ? "已确认空背包" : string.Join("、", slots.GroupBy(x => x.Key).Select(g =>
            Name(catalog, g.Key, "未收录物品") + (g.Count() > 1 ? $" ×{g.Count()}" : "")));

    private static string ObservationDetail(RunObservation row, ActivityCatalog catalog) => row.Kind switch
    {
        "plan" when row.ReferencePlan is { } plan => $"{plan.Name} · 第 {plan.Revision} 版",
        "gap" => "缺少有效的比赛号或背包；没有把这次缺失记为清空背包。",
        "disconnect" => "推送中断或离开了这场对局，胜负不能据此判断。",
        _ => row.Inventory is not null ? InventoryText(row.Inventory, catalog)
        : string.Join(" · ", new[] { row.HeroKey is { } h ? Name(catalog, h, "英雄待确认") : "",
            row.HasScepter is {} s ? s ? "神杖效果已启用" : "神杖无启用标记" : "",
            row.HasShard is {} a ? a ? "魔晶效果已启用" : "魔晶无启用标记" : "" }.Where(t => t.Length > 0))
    };

    internal static string Name(ActivityCatalog catalog, string? key, string fallback) => key switch
    {
        "attack" => "普通攻击",
        "regen" => "自然恢复",
        "most_creep_kills" => "最多普通怪击杀",
        "most_captain_elite_kills" => "最多队长或邪异怪击杀",
        "most_healing" => "最高治疗量",
        "most_damage" => "最高伤害",
        "most_boss_damage" => "最高首领伤害",
        "least_deaths" => "最少死亡",
        "event_round_gold" => "最多杂耍表演金钱",
        "most_optional_objectives" => "最多目标",
        "longest_in_room_with_roshan" => "最大胆",
        "item_dark_carnival_affix_eldritch_max_mana" => "邪异·最大魔法值降低",
        _ => catalog.Find(key)?.Name is { Length: > 0 } n ? n : fallback
    };

    private static string FormatCompactNumber(double value)
    {
        double r1 = Math.Round(value, 1, MidpointRounding.AwayFromZero);
        if (Math.Abs(r1 - Math.Round(r1)) < 0.001) return ((long)Math.Round(r1)).ToString(CultureInfo.InvariantCulture);
        return r1.ToString("0.#", CultureInfo.InvariantCulture);
    }

    private static bool IsReductionProperty(ActivityProperty prop) =>
        prop.Key.Equals("AbilityCooldown", StringComparison.OrdinalIgnoreCase) ||
        prop.Key.Equals("AbilityManaCost", StringComparison.OrdinalIgnoreCase) ||
        prop.Label.Contains("降低", StringComparison.Ordinal) ||
        prop.Label.Contains("减少", StringComparison.Ordinal);

    private static string? ResolvePropertyLevelRaw(ActivityProperty p, int level)
    {
        if (level >= 1 && level <= p.Values.Length) return p.Values[level - 1];
        if (level == 5 && p.Values.Length >= 4)
        {
            bool isPct = p.Label.EndsWith("（%）", StringComparison.Ordinal);
            string cleanLabel = isPct ? p.Label[..^3] : p.Label;
            string s3 = p.Values[2] + (isPct ? "%" : "");
            string s4 = p.Values[3] + (isPct ? "%" : "");
            string calc = MidwayMechanicsCalculator.ComputeAncientTierValueText(cleanLabel, s3, s4, true);
            return calc.Length > 0 ? calc.TrimEnd('%') : null;
        }
        return null;
    }

    private static (string BaseText, string EffectiveText) DescribeAffixValues(ActivityDefinition? definition, int? level, int? bonusPct)
    {
        if (level is not > 0 || definition?.Properties is not { Length: > 0 } properties) return ("", "");
        List<string> baseParts = [];
        List<string> boostedParts = [];
        double mult = 1.0 + (bonusPct is > 0 and var bp ? bp / 100.0 : 0.0);

        foreach (var p in properties)
        {
            if (string.IsNullOrWhiteSpace(p.Label)) continue;
            string? raw = ResolvePropertyLevelRaw(p, level.Value);
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string entry = $"{p.Label} {raw}";
            if (entry.Contains('_')) continue;
            baseParts.Add(entry);
            if (mult > 1.0001 && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double num))
            {
                bool pct = p.Label.EndsWith("（%）", StringComparison.Ordinal);
                string cleanLabel = pct ? p.Label[..^3] : p.Label;
                double scaled = num * mult;
                string sign = IsReductionProperty(p) && scaled > 0 ? "-" : scaled > 0 ? "+" : "";
                boostedParts.Add($"{cleanLabel} {sign}{FormatCompactNumber(scaled)}{(pct ? "%" : "")}");
            }
        }

        string baseText = baseParts.Count == 0 ? "图鉴未列本档基础值" : "图鉴基础：" + string.Join("；", baseParts);
        string effectiveText = boostedParts.Count > 0 ? $"增幅后（+{bonusPct}%）：{string.Join("；", boostedParts)}" : "";
        return (baseText, effectiveText);
    }

    private static ReportStatTotal[] BuildAggregatedTotals(IReadOnlyList<ReportAffixRow> rows, ActivityCatalog catalog)
    {
        Dictionary<string, (string Label, bool IsPct, bool IsReduction, double Sum, bool Partial, int Known)> totals = new(StringComparer.Ordinal);
        List<string> order = [];
        bool anyUnconfirmed = false;

        foreach (var row in rows)
        {
            var def = catalog.Find(row.Fact.Key);
            if (def?.Properties is not { Length: > 0 } props)
            {
                continue;
            }
            if (row.Fact.Level is not > 0)
            {
                anyUnconfirmed = true;
                continue;
            }
            double mult = 1.0 + (row.Fact.BonusPct is > 0 and var bp ? bp / 100.0 : 0.0);
            foreach (var prop in props)
            {
                if (string.IsNullOrWhiteSpace(prop.Label) || prop.Label.Contains('_')) continue;
                bool isPct = prop.Label.EndsWith("（%）", StringComparison.Ordinal);
                string cleanLabel = isPct ? prop.Label[..^3] : prop.Label;
                bool isRed = IsReductionProperty(prop);
                string bucketKey = cleanLabel + "|" + (isPct ? "%" : "");
                if (!totals.TryGetValue(bucketKey, out var cur))
                {
                    cur = (cleanLabel, isPct, isRed, 0, false, 0);
                    order.Add(bucketKey);
                }
                string? rawStr = ResolvePropertyLevelRaw(prop, row.Fact.Level.Value);
                if (string.IsNullOrWhiteSpace(rawStr) ||
                    !double.TryParse(rawStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double rawVal))
                {
                    totals[bucketKey] = cur with { Partial = true };
                    anyUnconfirmed = true;
                    continue;
                }
                totals[bucketKey] = cur with { Sum = cur.Sum + rawVal * mult, Known = cur.Known + 1 };
            }
        }

        List<ReportStatTotal> result = [];
        foreach (string key in order)
        {
            var cur = totals[key];
            if (Math.Abs(cur.Sum) < 0.0001 && !cur.Partial) continue;
            string sign = cur.IsReduction && cur.Sum > 0 ? "-" : cur.Sum > 0 ? "+" : "";
            string val = $"{sign}{FormatCompactNumber(cur.Sum)}{(cur.IsPct ? "%" : "")}";
            result.Add(new ReportStatTotal(cur.Label, cur.Known == 0 ? "待确认" : val, cur.Known != 0 && (cur.Partial || anyUnconfirmed)));
        }
        return [.. result];
    }

    private static string BuildEquipmentCdrSummary(IEnumerable<ReportItemCard> mainItems)
    {
        List<(string Name, int Pct)> sources = [];
        foreach (var card in mainItems)
        {
            if (card.Item.Slot is >= 0 and <= 5 && EquipmentCdrRates.TryGetValue(card.Item.Key, out var info))
            {
                sources.Add(info);
            }
        }
        if (sources.Count == 0) return "";
        double remain = 1.0;
        foreach (var (_, pct) in sources) remain *= 1.0 - pct / 100.0;
        double totalPct = (1.0 - remain) * 100.0;
        string parts = string.Join(" · ", sources.Select(s => $"{s.Name} {s.Pct}%"));
        return $"装备通用冷却缩减：{parts}（乘算小计 {FormatCompactNumber(totalPct)}%）";
    }

    private static ReportPlayerCard Player(MatchPlayer p, MatchReport r, long teamTotalDamage, ActivityCatalog cat, IIconCatalog icons)
    {
        bool full = r.Coverage == ReportCoverage.Detailed;
        Dictionary<int, (string Name, IImage? Icon)> itemLookup = [];
        List<ReportEldritchItem> eldritch = [];

        var items = p.Items.OrderBy(x => x.IsSouvenir).ThenBy(x => x.IsSouvenir ? x.RecordIndex : x.Slot)
            .ThenBy(x => x.RecordIndex).Select(it =>
        {
            var def = cat.Find(it.Key) ?? (it.ItemId is { } id ? cat.FindItem(id) : null);
            var n = def?.Name ?? (it.ItemId is { } num ? $"未收录物品（{num}）" : it.IsSouvenir ? "未收录纪念品" : "未收录装备");
            var loc = it.IsSouvenir ? "纪念品" : it.Slot is >= 0 and <= 5 ? $"主栏 {it.Slot + 1}"
                : it.Slot is >= 6 and <= 8 ? $"背包 {it.Slot - 5}" : "其他栏位";
            IImage? icon = icons.GetIcon(def?.IconKey);
            itemLookup[it.RecordIndex] = (n, icon);

            var rows = it.Affixes?.OrderBy(a => a.RecordIndex).Select(a =>
            {
                var affix = cat.Find(a.Key);
                bool isEldritch = affix?.Pool?.Equals("Eldritch", StringComparison.OrdinalIgnoreCase) == true ||
                                  a.Key.StartsWith("item_dark_carnival_affix_eldritch_", StringComparison.Ordinal);
                var rank = isEldritch ? "邪异" : a.Level switch { 1 => "普通", 2 => "罕见", 3 => "稀有", 4 => "传说", 5 => "远古", _ => "" };
                string rankLabel = a.Level is { } level ? (rank.Length > 0 ? $"{rank} · 等级 {level}" : $"原始等级 {level}") : "等级未取得";
                string rankBadge = rank.Length > 0 ? rank : a.Level is { } lv ? $"等级 {lv}" : "未确认";
                var (baseText, effectiveText) = DescribeAffixValues(affix, a.Level, a.BonusPct);
                string extraName = a.EldritchKey is { Length: > 0 } extra
                    ? (extra == "item_dark_carnival_affix_eldritch_max_mana" ? "最大魔法值降低" : Name(cat, extra, "邪异效果"))
                    : "";

                if (isEldritch)
                {
                    eldritch.Add(new ReportEldritchItem(affix?.Name ?? "邪异效果", "主孔", n, it.RecordIndex, icon));
                }
                if (extraName.Length > 0)
                {
                    eldritch.Add(new ReportEldritchItem(extraName, "附属", n, it.RecordIndex, icon));
                }

                return new ReportAffixRow(
                    a,
                    affix?.Name ?? "未收录强化",
                    rankLabel,
                    a.BonusPct is { } bonus ? $"增幅 {bonus}%" : "增幅未取得",
                    extraName.Length > 0 ? (a.EldritchKey == "item_dark_carnival_affix_eldritch_max_mana" ? "附属邪异：最大魔法值降低" : $"附属：{extraName}") : "",
                    a.PhysicalSocketIndex is { } socket ? $"孔位 {socket + 1}" : $"条目 {a.RecordIndex}",
                    $"{n}（{loc}）",
                    affix?.Targets ?? [],
                    baseText)
                {
                    ItemRecordIndex = it.RecordIndex,
                    Icon = icons.GetIcon(affix?.IconKey) ?? (isEldritch ? icons.GetIcon("ui:cog_bad") : null),
                    CarrierName = n,
                    RankBadge = rankBadge,
                    IsUncommon = !isEldritch && a.Level == 2,
                    IsRare = !isEldritch && a.Level == 3,
                    IsLegendary = !isEldritch && a.Level == 4,
                    IsAncient = !isEldritch && a.Level == 5,
                    IsEldritch = isEldritch,
                    EffectiveValues = effectiveText,
                };
            }).ToArray() ?? [];

            return new ReportItemCard
            {
                Item = it,
                Name = n,
                Location = loc,
                Affixes = rows,
                Description = def?.Description ?? "",
                Icon = icon,
                AffixCount = rows.Length > 0 ? $"{rows.Length} 条强化" : full ? "无强化" : "未取得强化详情"
            };
        }).ToArray();

        var mainItems = items.Where(i => !i.Item.IsSouvenir).ToArray();
        var souvenirs = items.Where(i => i.Item.IsSouvenir)
            .Select(i => new ReportSouvenirPill(i.Item.Key, i.Name, i.Description, i.Icon)).ToArray();

        // 同一条实例可作用于多个目标；无具体技能/纪念品目标时按 Web 版拆分为「装备自身强化 / 槽位增幅强化 / 奇遇强化」。
        static string OtherGroupKey(MatchAffix fact)
        {
            string k = fact.Key;
            if (k.StartsWith("item_dark_carnival_affix_event_npc_", StringComparison.OrdinalIgnoreCase)) return "__other_event__";
            if (k.StartsWith("item_dark_carnival_affix_support_", StringComparison.OrdinalIgnoreCase) ||
                k.Contains("universal_amplifier", StringComparison.OrdinalIgnoreCase) ||
                k.Contains("adjacent", StringComparison.OrdinalIgnoreCase)) return "__other_slot__";
            if (k.StartsWith("item_dark_carnival_affix_item_", StringComparison.OrdinalIgnoreCase)) return "__other_item__";
            return "";
        }
        var allAffixTargetPairs = items.SelectMany(i => i.Affixes)
            .SelectMany(a => (a.Targets.Length == 0 ? new[] { OtherGroupKey(a.Fact) } : a.Targets.Distinct()).Select(target => (target, affix: a)))
            .ToArray();

        var effects = allAffixTargetPairs
            .GroupBy(t => t.target, StringComparer.Ordinal)
            .Select(g =>
            {
                bool syntheticOther = g.Key is "" or "__other_item__" or "__other_slot__" or "__other_event__";
                var targetDef = !syntheticOther ? cat.Find(g.Key) : null;
                var category = syntheticOther
                    ? ReportOverviewCategory.Other
                    : targetDef?.Kind == "souvenir" || g.Key.StartsWith("item_dark_carnival_relic_", StringComparison.OrdinalIgnoreCase)
                        ? ReportOverviewCategory.Souvenir
                        : targetDef?.Kind == "ability" || !g.Key.StartsWith("item_", StringComparison.OrdinalIgnoreCase)
                            ? ReportOverviewCategory.Skill
                            : ReportOverviewCategory.Other;
                var groupRows = g.Select(t => t.affix).ToArray();
                var carriers = groupRows
                    .GroupBy(x => x.ItemRecordIndex)
                    .Select(cg =>
                    {
                        var info = itemLookup.GetValueOrDefault(cg.Key);
                        return new ReportCarrierLink(cg.Key, info.Name ?? cg.First().CarrierName, info.Icon, cg.Count());
                    })
                    .ToArray();
                var totals = BuildAggregatedTotals(groupRows, cat);
                IImage? targetIcon = icons.GetIcon(targetDef?.IconKey) ??
                    (groupRows.Select(x => cat.Find(x.Fact.Key)?.IconKey).FirstOrDefault(k => !string.IsNullOrEmpty(k)) is { } fk ? icons.GetIcon(fk) : null);
                string groupName = g.Key switch
                {
                    "__other_item__" => "装备自身强化",
                    "__other_slot__" => "槽位增幅强化",
                    "__other_event__" => "奇遇强化",
                    "" => "其他强化",
                    _ => Name(cat, g.Key, "未收录的作用对象"),
                };
                return new ReportEffectGroup(groupName, groupRows)
                {
                    Category = category,
                    Icon = targetIcon,
                    AggregatedTotals = totals,
                    CarrierLinks = carriers,
                };
            })
            .OrderBy(g => g.Category)
            .ThenByDescending(g => g.Rows.Count)
            .ToArray();

        // 邪异单独在「邪异」小节展示；非邪异归入「其他强化」时保留原 Effects 集合供全量查询兼容。
        var souvenirOverview = effects.Where(e => e.Category == ReportOverviewCategory.Souvenir).ToArray();
        var skillOverview = effects.Where(e => e.Category == ReportOverviewCategory.Skill).ToArray();
        var otherOverview = effects
            .Where(e => e.Category == ReportOverviewCategory.Other && e.Rows.Any(x => !x.IsEldritch))
            .ToArray();

        var heroKey = cat.HeroKey(p.HeroId);
        var heroName = heroKey is null ? $"玩家槽位 {p.Slot}" : cat.HeroName(p.HeroId);

        ReportBreakdown[] Sources(IEnumerable<MatchStatSource> rows, long totalHint)
        {
            var ordered = rows.OrderByDescending(x => x.Value).ToArray();
            long denom = totalHint > 0 ? totalHint : ordered.Sum(x => x.Value);
            return ordered.Select(x =>
            {
                double pct = denom > 0 ? Math.Clamp((double)x.Value / denom * 100.0, 0, 100) : 0;
                return new ReportBreakdown(
                    x.AbilityKey.Length > 0 ? Name(cat, x.AbilityKey, "未收录技能或物品") : Name(cat, x.UnitKey, "未收录的首领"),
                    x.AbilityKey.Length == 0 ? "" : x.IsHero == true ? heroName : Name(cat, x.UnitKey, "所属单位"),
                    Number(x.Value),
                    pct,
                    denom > 0 ? $"{pct:0.0}%" : "") { Icon=icons.GetIcon(cat.Find(x.AbilityKey)?.IconKey ?? cat.Find(x.UnitKey)?.IconKey) };
            }).ToArray();
        }

        var rounds = r.Rounds.OrderBy(x => x.Number).Select(x =>
        {
            var objective = x.Objective is > 0 ? (x.ObjectiveResult == 1 ? "已完成目标" : "本关有可选目标") : "";
            if (!string.IsNullOrWhiteSpace(x.NpcKey)) objective += $" · {Name(cat, x.NpcKey, "后台商人")}";
            IEnumerable<string> RewardNames(MatchReward y)
            {
                bool any = false;
                if (y.Gold is > 0) { any = true; yield return $"+{Number(y.Gold)} 金"; }
                if (y.ItemRewards.Length > 0)
                    foreach (var reward in y.ItemRewards) { any = true; yield return Name(cat, reward.Key, "装备奖励") + (reward.Level is { } l ? $"（{l}级）" : ""); }
                else if (y.ItemKey is { Length: > 0 } i) { any = true; yield return Name(cat, i, "装备奖励"); }
                if (y.AugmentRewards.Length > 0)
                    foreach (var reward in y.AugmentRewards) { any = true; yield return Name(cat, reward.Key, "强化奖励") + (reward.Level is { } l ? $"（{l}级）" : ""); }
                else if (y.AugmentKey is { Length: > 0 } a) { any = true; yield return Name(cat, a, "强化奖励"); }
                if (!any && y.Option is { Length: > 0 } opt)
                    yield return opt == "random_gold" ? "随机金钱" : Name(cat, opt, opt);
            }
            var rewards = x.Rewards.Where(y => y.PlayerSlot == p.Slot).SelectMany(RewardNames);
            return new ReportRoundRow($"{x.Number:00}  {Name(cat, x.EncounterKey, "遭遇")}",
                (x.MaxStars, x.Stars) switch { (0, _) => "不计星", ( > 0, >= 0) => $"{x.Stars}/{x.MaxStars} 星", _ => "星级未知" },
                Number(x.PlayerGold.TryGetValue(p.Slot, out var g) ? g : null), Number(x.TeamGold),
                string.Join(" · ", new[] { objective.Trim(' ', '·'), string.Join("、", rewards) }.Where(t => t.Length > 0))) { Icon=icons.GetIcon(cat.Find(x.EncounterKey)?.IconKey) };
        }).ToArray();

        string upgrade(bool? flag, string name, string key, int itemId)
        {
            bool held = p.Items.Any(i => i.Key == key || i.ItemId == itemId);
            string effect = flag switch { true => "效果已启用", false => "无启用标记", _ => "效果未知" };
            return $"{name}：{(held ? "持有物品，" : "")}{effect}";
        }

        string teamShare = p.TotalDamage is > 0 and var td && teamTotalDamage > 0
            ? $"占全队 {((double)td / teamTotalDamage * 100):0.0}%"
            : "";

        string[] accoladeList = r.Accolades.Where(a => a.PlayerSlot == p.Slot).Select(a => Name(cat, a.Key, "结算奖章")).ToArray();
        return new ReportPlayerCard
        {
            Player = p,
            Detailed = full,
            Name = heroName,
            HeroKey = heroKey,
            Portrait = icons.GetIcon(cat.Find(heroKey)?.IconKey),
            TeamDamageShareText = teamShare,
            Metrics =
            [
                new("总伤害", Number(p.TotalDamage), teamShare),
                new("首领伤害", Number(p.BossDamage)),
                new("杀敌数", Number(p.EnemyKills), p.EliteKills is > 0 and var ek ? $"邪异 {ek}" : ""),
                new("治疗", Number(p.Healing)),
                new("承受伤害", Number(p.DamageTaken)),
                new("死亡", Number(p.Deaths)),
            ],
            DamageSplit = $"本体 {Number(p.HeroDamage)}{Share(p.HeroDamage, p.TotalDamage)}  ·  所属单位 {Number(p.UnitDamage)}{Share(p.UnitDamage, p.TotalDamage)}",
            CogsSummary = $"齿轮 {Number(p.Cogs)}  ·  启用祝福点数 {Number(p.BlessingPoints)}",
            Upgrades = $"{upgrade(p.HasScepter, "神杖", "item_ultimate_scepter", 108)}；{upgrade(p.HasShard, "魔晶", "item_aghanims_shard", 609)}。",
            Accolades = string.Join(" · ", accoladeList),
            AccoladeList = accoladeList,
            Abilities = string.Join("、", p.Abilities.Select(a => Name(cat, a.Key, "未收录技能") + (a.Level is { } l ? $" {l} 级" : ""))),
            Items = items,
            MainItems = mainItems,
            Souvenirs = souvenirs,
            Effects = effects,
            SouvenirOverview = souvenirOverview,
            SkillOverview = skillOverview,
            OtherOverview = otherOverview,
            EldritchItems = [.. eldritch],
            EquipmentCdrSummary = BuildEquipmentCdrSummary(mainItems),
            Rounds = rounds,
            DamageSources = Sources(p.DamageSources, p.TotalDamage ?? 0),
            HealingSources = Sources(p.HealingSources, p.Healing ?? 0),
            BossSources = Sources(p.BossSources, p.BossDamage ?? 0),
        };
    }

    private static string Share(long? part, long? total) => part is { } value && total is > 0
        ? $"（{((double)value / total.Value).ToString("P1", CultureInfo.InvariantCulture).Replace(" ", "", StringComparison.Ordinal)}）" : "";
}

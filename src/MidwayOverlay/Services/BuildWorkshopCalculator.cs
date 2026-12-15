using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

public sealed record SocketCalcDetail(double AmpPct, double AmpMult, bool Boosted, double BaseVal, double EffVal);

public sealed record SlotCalcResult(double TotalStatPct, double TotalActivePct, int ExtraCharges, IReadOnlyList<SocketCalcDetail> SocketDetails)
{
    public static readonly SlotCalcResult Empty = new(0, 0, 0, []);
}

public sealed record GearStatSource(
    int Slot,
    string ItemKey,
    string ItemName,
    string Field,
    double Raw,
    double Mult,
    double Value,
    string Group,
    int Priority,
    string Note,
    string Reason);

public sealed record GearStatEntry(
    string Id,
    string Label,
    bool IsPct,
    IReadOnlyList<GearStatSource> Sources,
    double Sum,
    bool Applied);

public sealed record GearOtherEffect(int Slot, string ItemName, string Title, string Body);

public sealed record BuildOverviewCarrier(int SlotIndex, string Name, string IconKey, int Count);

public sealed record BuildOverviewTotal(string Label, string Value);

public sealed record BuildOverviewRow(
    string Title,
    string RarityKey,
    string RankBadge,
    int BonusPct,
    string Summary,
    bool Boosted,
    int SlotIndex,
    string CarrierName);

public sealed record BuildOverviewGroup(
    string Category,
    string Name,
    string IconKey,
    IReadOnlyList<BuildOverviewRow> Rows,
    IReadOnlyList<BuildOverviewCarrier> CarrierLinks,
    IReadOnlyList<BuildOverviewTotal> Totals);

public sealed record BuildEldritchSummary(string Name, string Summary, int SlotIndex, string CarrierName, string CarrierIcon);

public sealed record BuildTotalsResult(
    int TotalGold,
    IReadOnlyDictionary<string, GearStatEntry> StatTotals,
    IReadOnlyList<GearStatEntry> OrderedStatTotals,
    IReadOnlyList<GearOtherEffect> OtherEffects,
    string EquipmentCdrSummary,
    IReadOnlyList<BuildOverviewGroup> SkillGroups,
    IReadOnlyList<BuildOverviewGroup> SouvenirGroups,
    IReadOnlyList<BuildOverviewGroup> OtherGroups,
    IReadOnlyList<BuildEldritchSummary> EldritchList)
{
    public int BlessingCount { get; init; }
    public int BlessingPoints { get; init; }
}

public sealed record HeroPanelValues(
    double Str, double Agi, double Int,
    int WholeStr, int WholeAgi, int WholeInt,
    double AttackAttr, int AttackMin, int AttackMax, string AttackText,
    double AttackPoints, int Speed, double AttackRate, double Interval,
    double Range, int Hp, int Mp, double HpFlat, double MpFlat,
    double HpRegen, double MpRegen, double HpAmp, double MpAmp,
    double ArmorExact, double Armor, double Physical,
    double? BaseMagic, double? Magic,
    double Status, double Slow, double Evasion,
    double SpellAmp, double Lifesteal, double CreepLife,
    double SpellLifesteal, double CreepSpell,
    double CastRange, double Cooldown, int Move)
{
    public int BaseAttackMin { get; init; }
    public int BaseAttackMax { get; init; }
    public int BonusAttackMin => AttackMin - BaseAttackMin;
    public int BonusAttackMax => AttackMax - BaseAttackMax;
    public double Aoe { get; init; }
    public double ManaCost { get; init; }
    public double DebuffAmp { get; init; }
}

public sealed record HeroStatSourceDisplay(string Text, bool IsCovered);

public sealed record HeroSheetRowResult(
    string Key,
    string Label,
    string StatName,
    string TargetTag,
    string Unit,
    string BaseText,
    string DiffText,
    string TotalText,
    string Tone,
    string Explanation,
    IReadOnlyList<HeroStatSourceDisplay> Sources);

public sealed record HeroSheetGroupResult(string Title, IReadOnlyList<HeroSheetRowResult> Rows);

public sealed record LiveStatDisplay(string Label, string ValueText, string BaseHint, bool IsBoosted);

public sealed record LiveAbilityDisplay(string Heading, string Kind, string Body, string Cooldown, string ManaCost, bool HasBoostedVar);

public static partial class BuildWorkshopCalculator
{
    public const int MaxBuildSlots = 6;
    public const int MaxItemSockets = 8;
    public const int MaxAffixTier = 5;
    public const int MaxHeroLevel = 30;

    // 仅供未传资料包的旧调用使用。编辑、汇总和分享都使用当前图鉴（可能是更新后的本地缓存）。
    private static readonly Lazy<IReadOnlyDictionary<string, WebAffixEntry>> EmbeddedSockets = new(() =>
        (EmbeddedFullPackDataProvider.ReadEmbedded().WebAffixes ?? [])
            .Where(a => a.Category == "item_socket").ToDictionary(a => a.Id, StringComparer.Ordinal));

    private static readonly (string Key, string Label)[] RarityTiers =
    [
        ("common", "普通"),
        ("uncommon", "罕见"),
        ("rare", "稀有"),
        ("legendary", "传说"),
        ("ancient", "远古"),
    ];

    private static readonly HashSet<string> Boots =
    [
        "item_arcane_boots", "item_berserkers_sabatons", "item_boots", "item_boots_of_bearing",
        "item_dc_boots_of_bearing", "item_dc_force_boots", "item_dc_tranquil_boots", "item_gravel_foot",
        "item_guardian_greaves", "item_phase_boots", "item_power_treads", "item_slippers_of_the_abyss",
        "item_treads_of_ermacor", "item_tranquil_boots",
    ];

    private static readonly HashSet<string> SangeFamily =
    [
        "item_sange", "item_sange_and_yasha", "item_kaya_and_sange", "item_dc_trident",
        "item_dc_paladin_sword", "item_dc_minotaur_horn",
    ];

    private static readonly HashSet<string> KayaFamily =
    [
        "item_kaya", "item_kaya_and_sange", "item_yasha_and_kaya", "item_dc_trident", "item_wand_of_the_brine",
    ];

    private static readonly HashSet<string> YashaFamily =
    [
        "item_yasha", "item_manta", "item_sange_and_yasha", "item_yasha_and_kaya", "item_dc_trident",
    ];

    private static readonly HashSet<string> DragonRange =
    [
        "item_dragon_lance", "item_hurricane_pike", "item_harpoon", "item_hydras_breath", "item_dc_ballista",
    ];

    private static readonly HashSet<string> Diminishing =
    [
        "魔法抗性%", "状态抗性%", "减速抗性%", "闪避%", "生命恢复增强%", "冷却时间减少%", "魔法消耗降低%",
    ];

    private sealed record WearerField(string Field, string Label, bool IsPct = false, string? RequiredAttackType = null);
    private sealed record WearerPassive(string Name, string Group, WearerField[] Fields);

    private static readonly Dictionary<string, WearerPassive> WearerPassives = BuildWearerPassives();

    private static Dictionary<string, WearerPassive> BuildWearerPassives()
    {
        var map = new Dictionary<string, WearerPassive>(StringComparer.Ordinal);
        void Add(string items, string name, string group, params WearerField[] fields)
        {
            foreach (string k in items.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                map["item_" + k] = new(name, group, fields);
        }
        Add("assault", "强袭光环", "assault", new("aura_attack_speed", "攻击速度"), new("aura_positive_armor", "护甲"));
        Add("ancient_janggo boots_of_bearing dc_boots_of_bearing", "迅捷光环", "swiftness", new("aura_movement_speed", "移动速度"), new("aura_health_regen", "生命恢复"));
        Add("arcane_boots ring_of_basilius", "王者光环", "basilius", new WearerField("aura_mana_regen", "魔法恢复"));
        Add("guardian_greaves", "卫士光环", "guardian", new("aura_health_regen", "生命恢复"), new("aura_mana_regen", "魔法恢复"));
        Add("headdress", "恢复光环", "headdress", new WearerField("aura_health_regen", "生命恢复"));
        Add("mekansm", "梅肯斯姆光环", "mekansm", new WearerField("aura_health_regen", "生命恢复"));
        Add("pipe", "洞察光环", "insight", new WearerField("magic_resistance_aura", "魔法抗性", true));
        Add("bear_cloak", "毛糙熊皮", "bear", new WearerField("aura_bonus_magic_resist", "魔法抗性", true));
        Add("buckler crimson_guard dc_vermillion_robe", "玄冥光环", "buckler", new WearerField("bonus_aoe_armor", "护甲"));
        Add("dc_arcanists_armor", "盾护", "arcanist", new("bonus_aoe_armor", "护甲"), new("bonus_aoe_mres", "魔法抗性", true));
        WearerField[] offering =
        [
            new("lifesteal_aura", "攻击吸血", true),
            new("damage_aura", "基础攻击力增幅", true),
            new("armor_aura", "护甲"),
            new("mana_regen_aura", "魔法恢复"),
        ];
        Add("vladmir", "弗拉迪米尔光环", "offering", offering);
        Add("ristuls_devotion", "瑞斯图尔光环", "offering", [.. offering, new("spell_lifesteal_aura", "法术吸血", true)]);
        Add("sign_of_the_arachnid", "蛛形光环", "arachnid", new("bonus_move_speed_pct", "移动速度", true), new("attack_speed", "攻击速度"));
        Add("preserved_skull", "祈灵光环", "skull", new("aura_mana_regen", "魔法恢复"), new("cooldown_reduction_pct", "冷却时间减少", true));
        Add("carapace_of_qaldin", "酸性恢复", "qaldin", new("bonus_restore_pct", "生命恢复增强", true), new("bonus_restore_pct", "魔法恢复增强", true));
        Add("dc_force_boots", "以太", "cast:lens", new WearerField("cast_range_bonus", "施法距离"));
        Add("dc_telescope", "预知光环", "telescope", new WearerField("attack_range", "攻击距离", false, "远程"));
        return map;
    }

    public static int GetDefaultSocketCount(string? itemKey, IReadOnlyDictionary<string, EquipmentEntry> equipByKey)
    {
        if (string.IsNullOrWhiteSpace(itemKey) || itemKey.StartsWith("item_recipe_", StringComparison.Ordinal))
            return 0;
        if (!equipByKey.TryGetValue(itemKey, out var entry) || entry.UsesReferencePrice() || entry.Recipe is not { Components.Count: > 0 })
            return 1;
        int count = PinnedShopMatcher.DecomposeLeafComponents(entry, equipByKey).Count;
        return Math.Clamp(count > 0 ? count : 1, 1, MaxItemSockets);
    }

    public static bool IsEquippableInBuild(EquipmentEntry? eq) =>
        eq is not null && (!string.Equals(eq.Kind, "component", StringComparison.Ordinal) || eq.IsLto);

    public static bool IsSupportAffix(string id) => id is "is-4" or "is-5";

    public static int NormalizeTier(WebAffixEntry affix, int tier)
    {
        if (string.Equals(affix.Category, "eldritch", StringComparison.Ordinal)) return 1;
        int eff = Math.Clamp(tier, 1, MaxAffixTier);
        if (affix.Id == "is-3") return eff >= 5 ? 5 : 4;
        if (affix.Id == "is-5" && eff == 1) eff = 2;
        return eff;
    }

    public static bool IsTierAllowed(WebAffixEntry affix, int tier)
    {
        if (tier is < 1 or > MaxAffixTier) return false;
        if (string.Equals(affix.Category, "eldritch", StringComparison.Ordinal)) return tier == 1;
        if (affix.Id == "is-3") return tier is 4 or 5;
        if (affix.Id == "is-5") return tier >= 2;
        return true;
    }

    public static (string Key, string Label) GetRarity(WebAffixEntry? affix, int tier)
    {
        if (affix is not null && string.Equals(affix.Category, "eldritch", StringComparison.Ordinal))
            return ("eldritch", "邪异");
        return RarityTiers[Math.Clamp(tier, 1, MaxAffixTier) - 1];
    }

    public static double GetItemAffixBaseValue(string id, int tier) =>
        SocketValue(EmbeddedSockets.Value, id, tier);

    // 图鉴属性行：[名称，普通，罕见，稀有，传说]，第 5 档（远古）由 3→4 档线性外推。0 是合法档位值，不能与缺失/损坏混用。
    internal static bool TrySocketValue(WebAffixEntry affix, int tier, out double value)
    {
        value = 0;
        if (affix.Category != "item_socket" || affix.Attrs is not [{ Count: 5 } row] || string.IsNullOrWhiteSpace(row[0]))
            return false;
        int clamped = Math.Clamp(tier, 1, MaxAffixTier);
        if (clamped <= 4)
        {
            return double.TryParse(row[clamped], NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && double.IsFinite(value);
        }
        if (!double.TryParse(row[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double v3) ||
            !double.TryParse(row[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double v4) ||
            !double.IsFinite(v3) || !double.IsFinite(v4))
        {
            return false;
        }
        value = v4 + (v4 - v3);
        return double.IsFinite(value);
    }

    internal static string GetAffixRowTierString(IReadOnlyList<string> row, int effTier)
    {
        if (row.Count < 2) return "";
        if (row.Count <= 2) return row[1];
        int t = Math.Clamp(effTier, 1, MaxAffixTier);
        if (t == 5)
        {
            return row.Count >= 5
                ? MidwayMechanicsCalculator.ComputeAncientTierValueText(row[0], row[3], row[4], true)
                : row[^1];
        }
        return t < row.Count && !string.IsNullOrEmpty(row[t])
            ? row[t]
            : row.Count > 4 && !string.IsNullOrEmpty(row[4]) ? row[4] : row[1];
    }

    private static double SocketValue(WebAffixEntry affix, int tier) =>
        TrySocketValue(affix, tier, out double value) ? value :
            throw new InvalidDataException($"图鉴中的{affix.Name}缺少有效的第 {tier} 档数值。");

    private static double SocketValue(IReadOnlyDictionary<string, WebAffixEntry> affixes, string id, int tier) =>
        affixes.TryGetValue(id, out var affix) && affix.Category == "item_socket" ? SocketValue(affix, tier) : 0;

    private static string SocketLabel(WebAffixEntry affix) => affix.Attrs[0][0].TrimEnd('：', ':') + "：";

    private static double SocketDisplayValue(string id, double value) =>
        id == "is-3" ? Math.Round(value, MidpointRounding.AwayFromZero) : value;

    public static bool IsHeroInSouvenirAffixPool(WebAffixEntry affix, HeroPoolProfile hero)
    {
        if (string.Equals(affix.Hero, hero.Name, StringComparison.Ordinal)) return true;
        if (string.IsNullOrEmpty(affix.RefSouvenirId)) return false;
        return (hero.SouvenirPool?.Contains(affix.RefSouvenirId, StringComparer.Ordinal) == true)
            || (hero.FlexSouvenirPool?.Contains(affix.RefSouvenirId, StringComparer.Ordinal) == true);
    }

    public static (HeroPoolProfile Hero, BuildLoadout Loadout) CreateDefaultShowcase(OverlayDataPack pack)
    {
        var hero = pack.Heroes.FirstOrDefault(h => h.Name == "森海飞霞") ?? pack.Heroes[0];
        var item = pack.Equipment.FirstOrDefault(e => e.Key == "item_greater_crit")
                   ?? pack.Equipment.FirstOrDefault(IsEquippableInBuild)
                   ?? pack.Equipment[0];
        ImmutableArray<BuildSocketEntry?> socks =
        [
            new("is-1", 4),
            new("is-1", 4),
            new("is-5", 3),
        ];
        ImmutableArray<BuildSlotConfig?> slots =
        [
            new(item.Key, 3, socks),
            null, null, null, null, null,
        ];
        return (hero, new BuildLoadout(1, slots));
    }

    public static SlotCalcResult ComputeSlotCalc(BuildSlotConfig? slot) => ComputeSlotCalc(slot, EmbeddedSockets.Value);

    public static SlotCalcResult ComputeSlotCalc(BuildSlotConfig? slot, IReadOnlyDictionary<string, WebAffixEntry> affixById)
    {
        if (slot is null || slot.Sockets.IsDefaultOrEmpty)
            return SlotCalcResult.Empty;

        var socks = slot.Sockets;
        var details = new SocketCalcDetail[socks.Length];

        for (int i = 0; i < socks.Length; i++)
        {
            var s = socks[i];
            if (s is null)
            {
                details[i] = new(0, 1, false, 0, 0);
                continue;
            }
            if (IsSupportAffix(s.AffixId))
            {
                double bv = SocketValue(affixById, s.AffixId, s.Tier);
                details[i] = new(0, 1, false, bv, bv);
                continue;
            }

            double ampPct = 0;
            for (int j = 0; j < socks.Length; j++)
            {
                if (j == i || socks[j] is not { } sup) continue;
                if (sup.AffixId == "is-5" || (sup.AffixId == "is-4" && Math.Abs(j - i) == 1))
                    ampPct += SocketValue(affixById, sup.AffixId, sup.Tier);
            }

            double ampMult = 1.0 + ampPct / 100.0;
            double baseVal = SocketValue(affixById, s.AffixId, s.Tier);
            details[i] = new(ampPct, ampMult, ampPct > 0, baseVal, baseVal * ampMult);
        }

        double totalStatPct = 0, totalActivePct = 0;
        int extraCharges = 0;
        for (int i = 0; i < socks.Length; i++)
        {
            if (socks[i] is not { } s) continue;
            if (s.AffixId == "is-1") totalStatPct += details[i].EffVal;
            else if (s.AffixId == "is-2") totalActivePct += details[i].EffVal;
            else if (s.AffixId == "is-3") extraCharges += (int)SocketDisplayValue(s.AffixId, details[i].EffVal);
        }

        return new(totalStatPct, totalActivePct, extraCharges, details);
    }

    public static string FormatSmartNumber(double num, string rawOriginal)
    {
        if (!double.IsFinite(num)) return rawOriginal;
        string s = rawOriginal.Trim();
        if (IntNumberRegex().IsMatch(s))
            return ((long)Math.Round(num, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture);

        double rounded1 = Math.Round(num * 10.0, MidpointRounding.AwayFromZero) / 10.0;
        if (Math.Abs(rounded1 - Math.Round(rounded1)) < 1e-6)
            return ((long)Math.Round(rounded1)).ToString(CultureInfo.InvariantCulture);

        double rounded2 = Math.Round(num * 100.0, MidpointRounding.AwayFromZero) / 100.0;
        return rounded2.ToString("0.##", CultureInfo.InvariantCulture);
    }

    public static string ScaleNumberString(string? rawVal, double mult)
    {
        string str = (rawVal ?? "").Trim();
        if (str.Length == 0) return "";
        string[] parts = WhitespaceRegex().Split(str);
        for (int i = 0; i < parts.Length; i++)
        {
            var m = NumberTokenRegex().Match(parts[i]);
            if (!m.Success) continue;
            if (!double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double baseNum) || !double.IsFinite(baseNum))
                continue;
            parts[i] = m.Groups[1].Value + FormatSmartNumber(baseNum * mult, m.Groups[2].Value) + m.Groups[3].Value;
        }
        return string.Join(" / ", parts);
    }

    public static string FormatAffixPreview(WebAffixEntry affix, int tier, double ampMult = 1.0)
    {
        int effTier = NormalizeTier(affix, tier);
        if (affix.Category == "item_socket")
        {
            double bv = SocketValue(affix, effTier);
            double ev = IsSupportAffix(affix.Id) ? bv : bv * ampMult;
            string unit = affix.Id == "is-3" ? "" : "%";
            return $"{SocketLabel(affix)} +{GearNumber(SocketDisplayValue(affix.Id, ev))}{unit}";
        }
        if (affix.Attrs is null || affix.Attrs.Count == 0) return affix.Description;
        var parts = new List<string>();
        foreach (var row in affix.Attrs.Take(2))
        {
            if (row.Count < 2) continue;
            string rawV = GetAffixRowTierString(row, effTier);
            string scV = ampMult > 1.0001 ? ScaleNumberString(rawV, ampMult) : rawV;
            parts.Add($"{row[0]} {scV}".Trim());
        }
        return string.Join("，", parts);
    }

    public static (string Text, bool HasBoostedVar) ResolveTooltipTemplate(string? templateBody, EquipmentEntry eq, SlotCalcResult? calc)
    {
        if (string.IsNullOrEmpty(templateBody)) return ("", false);
        var values = eq.RawValues;
        if (values is null || values.Count == 0) return (templateBody, false);

        double statPct = calc?.TotalStatPct ?? 0;
        double activePct = calc?.TotalActivePct ?? 0;
        bool boostedAny = false;

        string replaced = TemplateVarRegex().Replace(templateBody, m =>
        {
            string key = m.Groups[1].Value.ToLowerInvariant();
            if (!values.TryGetValue(key, out var meta) || string.IsNullOrEmpty(meta.Value))
                return m.Value;
            double mult = 1.0 + (meta.ScaleStat ? statPct / 100.0 : 0.0) + (meta.ScaleActive ? activePct / 100.0 : 0.0);
            bool boosted = mult > 1.0001;
            int start = Math.Max(0, m.Index - 6);
            string before = templateBody[start..m.Index];
            string baseStr = meta.Value;
            if ((before.EndsWith("减速", StringComparison.Ordinal) || before.EndsWith("降低", StringComparison.Ordinal) || before.EndsWith("减少", StringComparison.Ordinal))
                && baseStr.StartsWith('-'))
            {
                baseStr = baseStr[1..];
            }
            string disp = ScaleNumberString(baseStr, mult);
            if (boosted)
            {
                boostedAny = true;
                return $"{disp}⚙";
            }
            return disp;
        });

        return (replaced, boostedAny);
    }

    public static IReadOnlyList<LiveStatDisplay> BuildLiveStats(EquipmentEntry eq, SlotCalcResult? calc)
    {
        if (eq.RawStats is null || eq.RawStats.Count == 0)
            return eq.Stats.Select(s => new LiveStatDisplay(s.Label, s.DisplayValue, "", false)).ToArray();

        double statPct = calc?.TotalStatPct ?? 0;
        double activePct = calc?.TotalActivePct ?? 0;
        var list = new List<LiveStatDisplay>(eq.RawStats.Count);
        foreach (var st in eq.RawStats)
        {
            double mult = 1.0 + (st.ScaleStat ? statPct / 100.0 : 0.0) + (st.ScaleActive ? activePct / 100.0 : 0.0);
            bool boosted = mult > 1.0001;
            string pct = st.IsPct ? "%" : "";
            string baseDisp = $"{st.Prefix}{ScaleNumberString(st.Value, 1)}{pct}";
            string curDisp = $"{st.Prefix}{ScaleNumberString(st.Value, mult)}{pct}";
            string label = HtmlTagRegex().Replace(st.Label, "").Trim();
            list.Add(new LiveStatDisplay(label, curDisp, boosted ? $"基础 {baseDisp} × {mult:0.##}" : "", boosted));
        }
        return list;
    }

    public static IReadOnlyList<LiveAbilityDisplay> BuildLiveAbilities(EquipmentEntry eq, SlotCalcResult? calc)
    {
        var list = new List<LiveAbilityDisplay>(eq.Abilities.Count);
        foreach (var ab in eq.Abilities)
        {
            string source = !string.IsNullOrEmpty(ab.TemplateBody) ? ab.TemplateBody : ab.Body;
            var (text, boosted) = ResolveTooltipTemplate(source, eq, calc);
            if (TemplateVarRegex().IsMatch(text)) (text, boosted) = (ab.Body, false);
            list.Add(new LiveAbilityDisplay(ab.Heading, ab.Kind, text, ab.Cooldown, ab.ManaCost, boosted));
        }
        return list;
    }

    public static BuildTotalsResult ComputeBuildTotals(OverlayDataPack pack, HeroPoolProfile hero, BuildLoadout loadout)
    {
        var equipByKey = pack.Equipment.ToDictionary(e => e.Key, StringComparer.Ordinal);
        var affixById = (pack.WebAffixes ?? []).ToDictionary(a => a.Id, StringComparer.Ordinal);
        string attackType = hero.BaseStats?.AttackType ?? hero.AttackType;

        var statBuckets = new Dictionary<string, MutableGearStatEntry>(StringComparer.Ordinal);
        var statOrder = new List<string>();
        var otherEffects = new List<GearOtherEffect>();
        var overviewMap = new Dictionary<string, MutableOverviewGroup>(StringComparer.Ordinal);
        var eldritchList = new List<BuildEldritchSummary>();
        int totalGold = 0;

        MutableOverviewGroup EnsureGroup(string cat, string name, string iconKey)
        {
            string gk = cat + "||" + name;
            if (!overviewMap.TryGetValue(gk, out var g))
            {
                g = new MutableOverviewGroup(cat, name, iconKey);
                overviewMap[gk] = g;
            }
            return g;
        }

        for (int sIdx = 0; sIdx < Math.Min(MaxBuildSlots, loadout.Slots.Length); sIdx++)
        {
            var slot = loadout.Slots[sIdx];
            if (slot is null || !equipByKey.TryGetValue(slot.ItemKey, out var eq)) continue;

            totalGold += eq.Cost;
            var calc = ComputeSlotCalc(slot, affixById);
            CollectEquipmentStats(statBuckets, statOrder, otherEffects, eq, sIdx, calc, attackType);

            for (int kIdx = 0; kIdx < slot.Sockets.Length; kIdx++)
            {
                if (slot.Sockets[kIdx] is not { } sock) continue;
                if (!affixById.TryGetValue(sock.AffixId, out var it)) continue;

                var det = kIdx < calc.SocketDetails.Count ? calc.SocketDetails[kIdx] : new SocketCalcDetail(0, 1, false, 0, 0);
                var rar = GetRarity(it, sock.Tier);

                if (string.Equals(it.Category, "eldritch", StringComparison.Ordinal))
                {
                    string eff = string.Join("，", (it.Attrs ?? []).Take(2).Where(a => a.Count >= 2).Select(a => $"{a[0]} {a[1]}"));
                    eldritchList.Add(new BuildEldritchSummary(it.Name, eff, sIdx, eq.Name, eq.IconKey));
                    continue;
                }

                string attrSummary = FormatAffixPreview(it, sock.Tier, det.AmpMult);
                string cat, gName;
                if (it.Category == "hero_skill") { cat = "skill"; gName = it.Target ?? it.Name; }
                else if (it.Category == "souvenir_affix") { cat = "souvenir"; gName = it.Target ?? it.Name; }
                else if (it.Category == "item_socket") { cat = "other"; gName = IsSupportAffix(sock.AffixId) ? "槽位增幅强化" : "装备自身强化"; }
                else if (it.Category == "event") { cat = "other"; gName = "奇遇强化"; }
                else { cat = "other"; gName = "物品与奇遇强化"; }

                var g = EnsureGroup(cat, gName, it.IconKey);
                g.Rows.Add(new BuildOverviewRow(it.Name, rar.Key, rar.Label, (int)Math.Round(det.AmpPct), attrSummary, det.Boosted, sIdx, eq.Name));
                if (!g.CarrierMap.TryGetValue(sIdx, out var carrier))
                    g.CarrierMap[sIdx] = new MutableCarrier(sIdx, eq.Name, eq.IconKey, 1);
                else
                    carrier.Count++;

                if (it.Category == "item_socket")
                {
                    string label = SocketLabel(it);
                    bool isPct = it.Id != "is-3";
                    string pKey = $"{label}||{(isPct ? '1' : '0')}||0";
                    if (!g.PropTotals.TryGetValue(pKey, out var pt))
                        g.PropTotals[pKey] = pt = new MutablePropTotal(label, 0, isPct, false);
                    pt.Sum += SocketDisplayValue(it.Id, det.EffVal);
                }
                else if (it.Attrs is not null)
                {
                    foreach (var row in it.Attrs)
                    {
                        if (row.Count < 2) continue;
                        int effTier = NormalizeTier(it, sock.Tier);
                        string rawV = GetAffixRowTierString(row, effTier).Trim();
                        var m = NumberTokenRegex().Match(rawV);
                        if (!m.Success || !double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double num) || !double.IsFinite(num))
                            continue;
                        num *= det.AmpMult;
                        bool isPct = m.Groups[3].Value == "%";
                        bool isNeg = m.Groups[1].Value == "-" || IsNegativeProp(row[0]);
                        string pKey = $"{row[0]}||{(isPct ? '1' : '0')}||{(isNeg ? '1' : '0')}";
                        if (!g.PropTotals.TryGetValue(pKey, out var pt))
                            g.PropTotals[pKey] = pt = new MutablePropTotal(row[0], 0, isPct, isNeg);
                        pt.Sum += num;
                    }
                }
            }
        }

        var (nodeCount, pointCost) = loadout.TreeMode != null && pack.BlessingsTree is { } tree
            ? CollectBlessings(tree, loadout, hero, statBuckets, statOrder, otherEffects)
            : (0, 0);
        var finalizedStats = FinalizeEquipmentStats(statBuckets, statOrder);
        var orderedStats = statOrder.Select(k => finalizedStats[k]).ToArray();
        double cdr = finalizedStats.TryGetValue("冷却时间减少%", out var cdrEntry) ? cdrEntry.Sum : 0;

        IReadOnlyList<BuildOverviewGroup> FinalizeGroups(string cat) =>
            overviewMap.Values
                .Where(g => g.Category == cat)
                .Select(g => new BuildOverviewGroup(
                    g.Category,
                    g.Name,
                    g.IconKey,
                    g.Rows.ToArray(),
                    g.CarrierMap.Values.Select(c => new BuildOverviewCarrier(c.SlotIndex, c.Name, c.IconKey, c.Count)).ToArray(),
                    g.PropTotals.Values.Select(pt => new BuildOverviewTotal(pt.Label, FormatSignedOverviewNum(pt.Sum, pt.IsNeg, pt.IsPct))).ToArray()))
                .OrderByDescending(g => g.Rows.Count)
                .ThenBy(g => g.Name, StringComparer.Ordinal)
                .ToArray();

        return new BuildTotalsResult(
            totalGold,
            finalizedStats,
            orderedStats,
            otherEffects,
            cdr > 0 ? $"通用冷却缩减：{GearNumber(cdr)}%" : "",
            FinalizeGroups("skill"),
            FinalizeGroups("souvenir"),
            FinalizeGroups("other"),
            eldritchList)
        {
            BlessingCount = nodeCount,
            BlessingPoints = pointCost,
        };
    }

    // 同 web/src/gear-stats.js。按线路顺序读取快照，不能按 bl-* 的编号推断解锁顺序。
    private static (int Count, int Points) CollectBlessings(BlessingsTreeData tree, BuildLoadout loadout, HeroPoolProfile hero,
        Dictionary<string, MutableGearStatEntry> table, List<string> order, List<GearOtherEffect> effects)
    {
        int count = 0, points = 0;
        for (var i = 0; i < tree.Tracks.Count; i++)
        {
            var track = tree.Tracks[i];
            int depth = loadout.TreeMode == "full" ? track.Nodes.Count :
                loadout.TreeDepths is { } depths && i < depths.Length ? depths[i] - '0' : 0;
            foreach (var node in track.Nodes.Take(depth))
            {
                count++;
                points += node.Cost;
                void Add(string label, double value, bool pct = false, string? note = null)
                {
                    string id = label + (pct ? "%" : "");
                    if (!table.TryGetValue(id, out var entry))
                    {
                        table[id] = entry = new(id, label, pct);
                        order.Add(id);
                    }
                    string origin = $"{track.Name} 第{node.Col + 1}阶" + (note is null ? "" : $" · {note}");
                    entry.Sources.Add(new(-1, node.ItemId, node.Name, node.ItemId, value, 1, value, "", 0, origin, ""));
                }
                // 旧图鉴没有结构化数值；只有计入面板的节点使用其“+数值”前缀。
                double Amount()
                {
                    if (node.Value is { } value) return value;
                    var prefix = node.Description.AsSpan();
                    int end = prefix.IndexOfAny(' ', '%');
                    if (end > 1 && prefix[0] == '+' &&
                        double.TryParse(prefix[1..end], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var legacy))
                        return legacy;
                    throw new InvalidDataException($"无法读取永久升级“{node.Name}”的属性值。");
                }
                switch (node.ItemId)
                {
                    case "bl-9" or "bl-15": Add("每级生命值", Amount()); break;
                    case "bl-10" or "bl-14": Add("每级魔法值", Amount()); break;
                    case "bl-17" or "bl-18" or "bl-21":
                        if (hero.BaseStats?.Primary == "all")
                        {
                            double split = Amount() / 3;
                            foreach (string attribute in new[] { "力量", "敏捷", "智力" })
                                Add(attribute, split, note: "全才三分之一");
                        }
                        else Add(hero.BaseStats?.Primary switch { "agi" => "敏捷", "int" => "智力", _ => "力量" }, Amount(), note: "主属性");
                        break;
                    case "bl-19" or "bl-23": Add("全属性", Amount()); break;
                    case "bl-41" or "bl-46": Add("直接魔法抗性", Amount(), true); break;
                    case "bl-42" or "bl-45" or "bl-47": Add("移动速度", Amount()); break;
                    case "bl-43": Add("护甲", Amount()); break;
                    case "bl-44": Add("闪避", Amount(), true); break;
                    case "bl-48": Add("移动速度", Amount(), true); break;
                    case "bl-49" or "bl-51" or "bl-54": Add("攻击力", Amount()); break;
                    case "bl-50" or "bl-53": Add("攻击速度", Amount()); break;
                    case "bl-52":
                        bool melee = (hero.BaseStats?.AttackType ?? hero.AttackType) == "近战";
                        Add("攻击距离", melee ? Amount() / 2 : Amount(), note: melee ? "近战折半" : "远程全额");
                        break;
                    case "bl-55": Add("攻击速度", Amount(), true); break;
                    case "bl-56": Add("攻击吸血", Amount(), true); break;
                    case "bl-57" or "bl-59": Add("施法距离", Amount()); break;
                    case "bl-58" or "bl-61" or "bl-63": Add("技能增强", Amount(), true); break;
                    case "bl-60": Add("冷却时间减少", Amount(), true); break;
                    case "bl-62": Add("作用范围", Amount()); break;
                    case "bl-64": Add("法术吸血", Amount(), true); break;
                    default:
                        if (node.Description.Length > 0) effects.Add(new(-1, $"永久升级 · {track.Name}", node.Name, node.Description));
                        break;
                }
            }
        }
        return (count, points);
    }

    private static string EquipmentGroup(EquipmentEntry eq, string label, bool isPct)
    {
        if (label == "移动速度")
        {
            if (isPct && YashaFamily.Contains(eq.Key)) return "夜叉系移速";
            if (!isPct && Boots.Contains(eq.Key)) return "鞋类移速";
            return eq.Key;
        }
        if (label is "状态抗性" or "减速抗性" or "生命恢复增强" && SangeFamily.Contains(eq.Key)) return "散华系";
        if (label is "技能增强" or "魔法恢复增强" or "施法速度加成" or "魔法消耗降低" && KayaFamily.Contains(eq.Key)) return "慧光系";
        if (label == "攻击距离") return DragonRange.Contains(eq.Key) ? "魔龙枪系" : eq.Key;
        if (label == "施法距离" && (DagonRegex().IsMatch(eq.Key) || eq.Key is "item_aether_lens" or "item_dc_devils_will")) return "cast:lens";
        if (label == "作用范围") return "裂隙之石系";
        if (label is "冷却时间减少" or "施法距离" or "技能增强" or "负面状态持续时间") return eq.Key;
        return "";
    }

    private static void CollectEquipmentStats(
        Dictionary<string, MutableGearStatEntry> table,
        List<string> order,
        List<GearOtherEffect> otherEffects,
        EquipmentEntry eq,
        int slot,
        SlotCalcResult calc,
        string attackType)
    {
        WearerPassives.TryGetValue(eq.Key, out var passive);
        var rankMatch = TrailingRankRegex().Match(eq.Key);
        int rank = rankMatch.Success && int.TryParse(rankMatch.Groups[1].Value, out int parsedRank) ? parsedRank : 1;

        void Add(string label, bool isPct, string field, string rawValue, string prefix, bool scaleStat, bool scaleActive,
            string group = "", int priority = 0, string note = "", string reason = "")
        {
            string[] parts = WhitespaceRegex().Split(rawValue.Trim());
            string chosen = parts.Length == 1 ? parts[0] : (rank - 1 >= 0 && rank - 1 < parts.Length ? parts[rank - 1] : parts[0]);
            if (!double.TryParse(chosen, NumberStyles.Float, CultureInfo.InvariantCulture, out double raw) || !double.IsFinite(raw))
                return;
            if (prefix == "-") raw = -raw;
            double mult = 1.0 + (scaleStat ? calc.TotalStatPct / 100.0 : 0.0) + (scaleActive ? calc.TotalActivePct / 100.0 : 0.0);
            string id = label + (isPct ? "%" : "");
            if (!table.TryGetValue(id, out var entry))
            {
                entry = new MutableGearStatEntry(id, label, isPct);
                table[id] = entry;
                order.Add(id);
            }
            string finalNote = parts.Length > 1
                ? string.Join(" · ", new[] { note, $"第 {rank} 档" }.Where(s => !string.IsNullOrEmpty(s)))
                : note;
            entry.Sources.Add(new MutableGearStatSource(slot, eq.Key, eq.Name, field, raw, mult, raw * mult, group, priority, finalNote, reason));
        }

        foreach (var st in eq.RawStats ?? [])
        {
            string label = HtmlTagRegex().Replace(st.Label, "").Trim();
            string note = "", reason = "";
            var atkMatch = AttackTypeLabelRegex().Match(label);
            if (atkMatch.Success)
            {
                string req = atkMatch.Groups[1].Value;
                note = "仅" + req;
                label = label.Replace(atkMatch.Value, "", StringComparison.Ordinal);
                if (req != attackType) reason = "当前为" + attackType + "英雄";
            }
            if (st.Key == "hp_regen_amp") label = "生命恢复增强";
            else if (label == "吸血") label = "攻击吸血";
            else if (label == "技能吸血") label = "法术吸血";
            else if (st.Key == "manacost_reduction") label = "魔法消耗降低";

            if (st.Key == "bonus_secondary_stat" || (eq.Key == "item_treads_of_ermacor" && st.Key == "bonus_all_stats"))
                label = "未选的两项属性";
            if (label is "所选属性" or "未选的两项属性")
                reason = "需确定切换状态";
            if (eq.Key == "item_tranquil_boots" && label is "移动速度" or "生命恢复")
                note = "未破损时";

            Add(label, st.IsPct, st.Key, st.Value, st.Prefix, st.ScaleStat, st.ScaleActive,
                EquipmentGroup(eq, label, st.IsPct), 0, note, reason);
        }

        if (passive is not null && eq.RawValues is not null)
        {
            int priority = eq.Key is "item_crimson_guard" or "item_dc_vermillion_robe" or "item_ristuls_devotion" ? 1 : 0;
            foreach (var f in passive.Fields)
            {
                if (!eq.RawValues.TryGetValue(f.Field, out var meta)) continue;
                string note = f.RequiredAttackType is not null ? $"{passive.Name} · 仅{f.RequiredAttackType}" : passive.Name;
                string reason = f.RequiredAttackType is not null && attackType != f.RequiredAttackType ? $"当前为{attackType}英雄" : "";
                Add(f.Label, f.IsPct, f.Field, meta.Value, "+", meta.ScaleStat, meta.ScaleActive, passive.Group, priority, note, reason);
            }
        }

        if (eq.Key == "item_stonework_pendant")
            Add("魔力转为额外生命", true, "stonework", "100", "+", false, false, "stonework", 0, "最大魔法与每秒魔法恢复等额计入生命");

        string? extraText = eq.Key switch
        {
            "item_assault" => "强袭光环还会降低附近敌人的护甲，未从持有者护甲扣减。",
            "item_carapace_of_qaldin" => "酸性恢复还会反弹受到的部分伤害；反弹不等于减伤。",
            "item_stonework_pendant" => "施法改为消耗生命，消耗量取决于实际施放的技能。",
            _ => null,
        };
        if (extraText is not null) otherEffects.Add(new(slot, eq.Name, "其他作用", extraText));

        foreach (var ab in eq.Abilities)
        {
            string title = ab.Heading ?? "";
            string key = title.Split('：').LastOrDefault() ?? "";
            if (passive is not null && key == passive.Name) continue;
            if (eq.Key == "item_stonework_pendant" || key is "吸血" or "技能吸血" or "月夜之视" or "宁静" || string.IsNullOrWhiteSpace(ab.Body))
                continue;
            string srcBody = !string.IsNullOrEmpty(ab.TemplateBody) ? ab.TemplateBody : ab.Body;
            var (resolved, _) = ResolveTooltipTemplate(srcBody, eq, calc);
            string clean = resolved.Replace("⚙", "", StringComparison.Ordinal).Trim();
            if (clean.Length > 0) otherEffects.Add(new(slot, eq.Name, string.IsNullOrEmpty(key) ? "装备效果" : key, clean));
        }
    }

    private static Dictionary<string, GearStatEntry> FinalizeEquipmentStats(
        Dictionary<string, MutableGearStatEntry> table,
        List<string> order)
    {
        var result = new Dictionary<string, GearStatEntry>(StringComparer.Ordinal);
        foreach (string id in order)
        {
            var entry = table[id];
            var winners = new Dictionary<string, MutableGearStatSource>(StringComparer.Ordinal);
            bool hasAssaultOrOffering = entry.Sources.Any(x => x.Group is "assault" or "offering");

            foreach (var s in entry.Sources)
            {
                if (s.ItemKey == "item_buckler" && s.Field == "bonus_aoe_armor" && hasAssaultOrOffering)
                    s.Reason = "由强袭或祭品光环覆盖";
                if (!string.IsNullOrEmpty(s.Reason) || string.IsNullOrEmpty(s.Group)) continue;
                if (!winners.TryGetValue(s.Group, out var w) || s.Priority > w.Priority || (s.Priority == w.Priority && s.Value > w.Value))
                    winners[s.Group] = s;
            }

            foreach (var s in entry.Sources)
            {
                if (!string.IsNullOrEmpty(s.Reason) || string.IsNullOrEmpty(s.Group)) continue;
                if (winners.TryGetValue(s.Group, out var w) && !ReferenceEquals(w, s))
                {
                    bool antiqueFamily = s.Group is "散华系" or "慧光系" or "夜叉系移速" or "魔龙枪系"
                        && s.ItemKey != w.ItemKey
                        && (IsSpecialFamilyItem(s.ItemKey) || IsSpecialFamilyItem(w.ItemKey));
                    string rule = s.Priority < w.Priority ? "上位光环优先" : antiqueFamily ? $"按{s.Group}最高值估算" : "同类只取最高值";
                    s.Reason = $"{rule}，由槽 {w.Slot + 1} {w.ItemName} 覆盖";
                }
            }

            var activeValues = entry.Sources.Where(s => string.IsNullOrEmpty(s.Reason)).Select(s => s.Value).ToArray();
            bool applied = activeValues.Length > 0;
            double sum = Diminishing.Contains(entry.Id)
                ? RemainingPercent(activeValues.Where(v => v >= 0)) - RemainingPercent(activeValues.Where(v => v < 0).Select(Math.Abs))
                : activeValues.Sum();

            result[id] = new GearStatEntry(
                entry.Id,
                entry.Label,
                entry.IsPct,
                entry.Sources.Select(s => new GearStatSource(s.Slot, s.ItemKey, s.ItemName, s.Field, s.Raw, s.Mult, s.Value, s.Group, s.Priority, s.Note, s.Reason)).ToArray(),
                sum,
                applied);
        }
        return result;
    }

    private static bool IsSpecialFamilyItem(string key) =>
        key.StartsWith("item_dc_", StringComparison.Ordinal) || key is "item_wand_of_the_brine" or "item_hydras_breath";

    private static double ClampPercent(double n) => Math.Clamp(n, 0.0, 100.0);

    private static double RemainingPercent(IEnumerable<double> values)
    {
        double product = 1.0;
        foreach (double n in values) product *= 1.0 - ClampPercent(n) / 100.0;
        return 100.0 * (1.0 - product);
    }

    public static HeroPanelValues ComputeHeroPanelValues(HeroPoolProfile hero, int level, BuildTotalsResult? totals)
    {
        level = Math.Clamp(level, 1, MaxHeroLevel);
        var s = hero.BaseStats ?? new HeroBaseStats(20, 2, 20, 2, 20, 2, 200, 75, 0.25, 0, 25, 30, 100, 1.7, 150, 0, 25, 300, "str", hero.AttackType);
        double Bonus(string label) => totals is not null && totals.StatTotals.TryGetValue(label, out var e) ? e.Sum : 0.0;

        double allBonus = Bonus("全属性");
        double str = Math.Round(s.Str + (level - 1) * s.StrGain + allBonus + Bonus("力量"), 3, MidpointRounding.AwayFromZero);
        double agi = Math.Round(s.Agi + (level - 1) * s.AgiGain + allBonus + Bonus("敏捷"), 3, MidpointRounding.AwayFromZero);
        double intel = Math.Round(s.Int + (level - 1) * s.IntGain + allBonus + Bonus("智力"), 3, MidpointRounding.AwayFromZero);
        int wStr = (int)Math.Floor(str);
        int wAgi = (int)Math.Floor(agi);
        int wInt = (int)Math.Floor(intel);

        double attackAttr = s.Primary switch
        {
            "all" => (wStr + wAgi + wInt) * 0.45,
            "agi" => wAgi,
            "int" => wInt,
            _ => wStr,
        };
        double attackAura = 1.0 + Bonus("基础攻击力增幅%") / 100.0;
        int attackMin = (int)Math.Floor((s.AttackMin + attackAttr) * attackAura + Bonus("攻击力"));
        int attackMax = (int)Math.Floor((s.AttackMax + attackAttr) * attackAura + Bonus("攻击力"));
        double attackPoints = Math.Min(700.0, Math.Max(s.AttackSpeed - 80.0,
            (s.AttackSpeed + wAgi + Bonus("攻击速度")) * (1 + Bonus("攻击速度%") / 100)));
        double armorExact = s.Armor + wAgi / 6.0 + Bonus("护甲");
        double? baseMagic = s.MagicResistance is { } mr ? ClampPercent(mr + wInt * 0.125 + Bonus("直接魔法抗性%")) : null;
        double hpAmp = Bonus("生命恢复增强%");
        double mpAmp = Bonus("魔法恢复增强%");
        int mp = (int)Math.Floor(s.Mp + wInt * 12 + Bonus("魔法值") + Bonus("每级魔法值") * level);
        double mpFlat = s.MpRegen + wInt * 0.05 + Bonus("魔法恢复");
        double mpRegen = mpFlat * (1.0 + mpAmp / 100.0);
        double conversion = Bonus("魔力转为额外生命%") / 100.0;
        double hpFlat = s.HpRegen + wStr * 0.1 + Bonus("生命恢复") + mpRegen * conversion;
        int hp = (int)Math.Floor(s.Hp + wStr * 20 + Bonus("生命值") + Bonus("每级生命值") * level + mp * conversion);
        double hpRegen = hpFlat * (1.0 + hpAmp / 100.0);
        double lifesteal = Bonus("攻击吸血%") * (1.0 + hpAmp / 100.0);
        double spellLifesteal = Bonus("法术吸血%") * (1.0 + hpAmp / 100.0);
        double physical = 100.0 * 0.06 * armorExact / (1.0 + 0.06 * Math.Abs(armorExact));
        double? magic = baseMagic is { } bm ? RemainingPercent([bm, Bonus("魔法抗性%")]) : null;
        int move = (int)Math.Min(550, Math.Round((s.Move + Bonus("移动速度")) * (1.0 + Bonus("移动速度%") / 100.0), MidpointRounding.AwayFromZero));

        return new HeroPanelValues(
            str, agi, intel, wStr, wAgi, wInt,
            attackAttr, attackMin, attackMax, $"{attackMin}–{attackMax}",
            attackPoints, (int)Math.Round(attackPoints, MidpointRounding.AwayFromZero),
            attackPoints / (100.0 * s.AttackTime), 100.0 * s.AttackTime / attackPoints,
            s.Range + Bonus("攻击距离"), hp, mp, hpFlat, mpFlat,
            hpRegen, mpRegen, hpAmp, mpAmp,
            armorExact, Math.Round(armorExact, 1, MidpointRounding.AwayFromZero), physical,
            baseMagic, magic,
            Bonus("状态抗性%"), Bonus("减速抗性%"), Bonus("闪避%"),
            Bonus("技能增强%"), lifesteal, lifesteal * 0.6,
            spellLifesteal, spellLifesteal * 0.2,
            Bonus("施法距离"), Bonus("冷却时间减少%"), move)
        {
            BaseAttackMin = (int)Math.Floor(s.AttackMin + attackAttr),
            BaseAttackMax = (int)Math.Floor(s.AttackMax + attackAttr),
            Aoe = Bonus("作用范围"),
            ManaCost = Bonus("魔法消耗降低%"),
            DebuffAmp = Bonus("负面状态持续时间%"),
        };
    }

    private sealed record SheetRowDef(string Key, string Label, string Unit, int Digits, bool SmallerBetter = false);

    private static readonly (string Title, SheetRowDef[] Rows)[] HeroSheetGroups =
    [
        ("攻击", [
            new("attack", "攻击力", "", 0),
            new("baseAttack", "基础攻击力 · 白字", "", 0),
            new("bonusAttack", "额外攻击力 · 绿字", "", 0),
            new("attackPoints", "攻速点数", "点", 1),
            new("attackRate", "实际攻击速度", "次/秒", 2),
            new("interval", "攻击间隔", "秒/次", 2, true),
            new("range", "攻击距离", "", 0),
            new("move", "移动速度", "距离/秒", 0),
            new("spellAmp", "技能增强", "%", 2),
        ]),
        ("防御", [
            new("armorExact", "护甲", "", 2),
            new("physical", "物理抗性", "%", 2),
            new("magic", "魔法抗性", "%", 2),
            new("status", "状态抗性", "%", 2),
            new("slow", "减速抗性", "%", 2),
            new("evasion", "闪避", "%", 2),
        ]),
        ("恢复与吸血", [
            new("hpRegen", "生命恢复", "点/秒", 2),
            new("mpRegen", "魔法恢复", "点/秒", 2),
            new("hpAmp", "生命恢复增强", "%", 2),
            new("mpAmp", "魔法恢复增强", "%", 2),
            new("lifesteal", "攻击吸血 · 英雄", "%", 2),
            new("creepLife", "攻击吸血 · 非英雄", "%", 2),
            new("spellLifesteal", "法术吸血 · 英雄", "%", 2),
            new("creepSpell", "法术吸血 · 非英雄", "%", 2),
        ]),
        ("属性与施法", [
            new("str", "力量", "", 3),
            new("agi", "敏捷", "", 3),
            new("int", "智力", "", 3),
            new("hp", "生命上限", "", 0),
            new("mp", "魔法上限", "", 0),
            new("castRange", "额外施法距离", "", 0),
            new("aoe", "额外作用范围", "", 0),
            new("cooldown", "冷却缩减", "%", 2),
            new("manaCost", "魔法消耗降低", "%", 2),
            new("debuffAmp", "负面状态持续时间", "%", 2),
        ]),
    ];

    public static IReadOnlyList<HeroSheetGroupResult> BuildHeroDetailSheet(HeroPoolProfile hero, int level, BuildTotalsResult totals)
    {
        var naked = ComputeHeroPanelValues(hero, level, null);
        var geared = ComputeHeroPanelValues(hero, level, totals);
        var inputs = SheetInputs(hero, totals);

        var groups = new List<HeroSheetGroupResult>(HeroSheetGroups.Length);
        foreach (var (title, defs) in HeroSheetGroups)
        {
            var rows = new List<HeroSheetRowResult>(defs.Length);
            foreach (var def in defs)
            {
                var (baseText, diffText, totalText, tone) = FormatSheetCells(def, naked, geared);
                string[] parts = def.Label.Split(" · ");
                string statName = parts[0];
                string targetTag = parts.Length > 1 ? parts[1] : "";
                string explain = SheetExplanation(def.Key, hero, level, geared, totals);
                var sources = new List<HeroStatSourceDisplay>();
                if (inputs.TryGetValue(def.Key, out var keys))
                {
                    foreach (string id in keys.Distinct(StringComparer.Ordinal))
                    {
                        if (!totals.StatTotals.TryGetValue(id, out var entry)) continue;
                        foreach (var src in entry.Sources)
                            sources.Add(new HeroStatSourceDisplay(FormatSourceLine(src, entry, true), !string.IsNullOrEmpty(src.Reason)));
                    }
                }
                rows.Add(new HeroSheetRowResult(def.Key, def.Label, statName, targetTag, def.Unit, baseText, diffText, totalText, tone, explain, sources));
            }
            groups.Add(new HeroSheetGroupResult(title, rows));
        }
        return groups;
    }

    public static string FormatSourceLine(GearStatSource s, GearStatEntry entry, bool withLabel = false)
    {
        string unit = entry.IsPct ? "%" : "";
        string note = string.IsNullOrEmpty(s.Note) ? "" : $" · {s.Note}";
        string lbl = withLabel ? $"{entry.Label} " : "";
        string calc = Math.Abs(s.Mult - 1.0) > 1e-6 ? $"{GearNumber(s.Raw)}{unit} × {GearNumber(s.Mult)} = " : "";
        string reason = string.IsNullOrEmpty(s.Reason) ? "" : $"（未计入：{s.Reason}）";
        var source = s.Slot < 0 ? "永久升级" : $"槽 {s.Slot + 1}";
        return $"{source} {s.ItemName}{note} · {lbl}{calc}{SignedGear(s.Value, unit)}{reason}";
    }

    private static double?[] RowNumbers(HeroPanelValues v, string key) => key switch
    {
        "attack" => [v.AttackMin, v.AttackMax],
        "baseAttack" => [v.BaseAttackMin, v.BaseAttackMax],
        "bonusAttack" => v.BonusAttackMin == v.BonusAttackMax
            ? [v.BonusAttackMin] : [v.BonusAttackMin, v.BonusAttackMax],
        "attackPoints" => [v.AttackPoints],
        "attackRate" => [v.AttackRate],
        "interval" => [v.Interval],
        "range" => [v.Range],
        "move" => [v.Move],
        "spellAmp" => [v.SpellAmp],
        "armorExact" => [v.ArmorExact],
        "physical" => [v.Physical],
        "magic" => [v.Magic],
        "status" => [v.Status],
        "slow" => [v.Slow],
        "evasion" => [v.Evasion],
        "hpRegen" => [v.HpRegen],
        "mpRegen" => [v.MpRegen],
        "hpAmp" => [v.HpAmp],
        "mpAmp" => [v.MpAmp],
        "lifesteal" => [v.Lifesteal],
        "creepLife" => [v.CreepLife],
        "spellLifesteal" => [v.SpellLifesteal],
        "creepSpell" => [v.CreepSpell],
        "str" => [v.Str],
        "agi" => [v.Agi],
        "int" => [v.Int],
        "hp" => [v.Hp],
        "mp" => [v.Mp],
        "castRange" => [v.CastRange],
        "aoe" => [v.Aoe],
        "cooldown" => [v.Cooldown],
        "manaCost" => [v.ManaCost],
        "debuffAmp" => [v.DebuffAmp],
        _ => [null],
    };

    private static string SheetFmt(double n, int digits)
    {
        double r = Math.Round(n, digits, MidpointRounding.AwayFromZero);
        if (Math.Abs(r) < 1e-9) r = 0;
        return digits switch
        {
            0 => r.ToString("#,0", CultureInfo.InvariantCulture),
            1 => r.ToString("#,0.#", CultureInfo.InvariantCulture),
            3 => r.ToString("#,0.###", CultureInfo.InvariantCulture),
            _ => r.ToString("#,0.##", CultureInfo.InvariantCulture),
        };
    }

    private static (string Base, string Diff, string Total, string Tone) FormatSheetCells(SheetRowDef def, HeroPanelValues naked, HeroPanelValues equipped)
    {
        var a = RowNumbers(naked, def.Key);
        var b = RowNumbers(equipped, def.Key);
        if (a.Any(x => !x.HasValue) || b.Any(x => !x.HasValue)) return ("—", "—", "—", "");

        // 额外攻击力裸装为单值，装备基础攻击力光环后两个端点可能不同。
        double[] delta = new double[Math.Max(a.Length, b.Length)];
        for (int i = 0; i < delta.Length; i++)
            delta[i] = Math.Round(b[i % b.Length]!.Value - a[i % a.Length]!.Value, def.Digits, MidpointRounding.AwayFromZero);

        bool positive = delta.Any(x => x > 0);
        bool negative = delta.Any(x => x < 0);
        double[] compactDelta = delta.All(x => Math.Abs(x - delta[0]) < 1e-9) ? [delta[0]] : delta;
        string pct = def.Unit == "%" ? "%" : "";

        string Fmt(double x) =>
            (def.Key is "interval" or "attackRate"
                ? Math.Round(x, def.Digits, MidpointRounding.AwayFromZero).ToString($"F{def.Digits}", CultureInfo.InvariantCulture)
                : SheetFmt(x, def.Digits)) + pct;

        string baseStr = string.Join("–", a.Select(x => Fmt(x!.Value)));
        string totalStr = string.Join("–", b.Select(x => Fmt(x!.Value)));
        string diffStr = positive || negative
            ? string.Join(" / ", compactDelta.Select(x => (x > 0 ? "+" : "") + SheetFmt(x, def.Digits)))
            : "—";
        string tone = positive || negative ? ((def.SmallerBetter ? negative : positive) ? "gain" : "loss") : "";
        return (baseStr, diffStr, totalStr, tone);
    }

    private static string SheetExplanation(string key, HeroPoolProfile hero, int level, HeroPanelValues v, BuildTotalsResult totals)
    {
        var s = hero.BaseStats;
        if (s is null) return "";
        double B(string k) => totals.StatTotals.TryGetValue(k, out var e) ? e.Sum : 0;
        string Eff(string k) => GearNumber(B(k));
        string Ret(double n) => GearNumber(100.0 - n);

        if (key is "str" or "agi" or "int")
        {
            double baseVal = key == "str" ? s.Str : key == "agi" ? s.Agi : s.Int;
            double gain = key == "str" ? s.StrGain : key == "agi" ? s.AgiGain : s.IntGain;
            int w = key == "str" ? v.WholeStr : key == "agi" ? v.WholeAgi : v.WholeInt;
            string converted = key == "str"
                ? $"{GearNumber(w * 20)} 生命、{GearNumber(w * 0.1)} 点/秒生命恢复"
                : key == "agi"
                    ? $"{GearNumber(w / 6.0)} 护甲、{w} 点攻速"
                    : $"{GearNumber(w * 12)} 魔法、{GearNumber(w * 0.05)} 点/秒魔法恢复、{GearNumber(w * 0.125)} 个百分点基础魔抗";
            string primaryNote = s.Primary == key
                ? $"作为主属性，另提供 {w} 攻击力。"
                : s.Primary == "all" ? "全才英雄每点再折算 0.45 攻击力。" : "";
            return $"1 级 {GearNumber(baseVal)}，每级 +{GearNumber(gain)}；{level} 级裸装 {GearNumber(baseVal + (level - 1) * gain)}。穿装后 {w} 个完整属性点提供 {converted}。{primaryNote}";
        }

        return key switch
        {
            "attack" => $"固有攻击 {GearNumber(s.AttackMin)}–{GearNumber(s.AttackMax)}，属性提供 {GearNumber(v.AttackAttr)}。这部分受基础攻击力增幅 {Eff("基础攻击力增幅%")}% 影响，再加装备与永久升级的固定攻击力 {Eff("攻击力")}，结果向下取整。",
            "baseAttack" => $"固有攻击 {GearNumber(s.AttackMin)}–{GearNumber(s.AttackMax)} + 属性折算 {GearNumber(v.AttackAttr)}（{(s.Primary == "all" ? "全才三围合计 × 0.45" : "主属性 1:1 折算")}），向下取整。",
            "bonusAttack" => $"总攻击力减去基础攻击力。包括基础攻击力增幅 {Eff("基础攻击力增幅%")}% 带来的增量，以及装备与永久升级的固定攻击力 {Eff("攻击力")}。",
            "attackPoints" => $"（基础 {GearNumber(s.AttackSpeed)} + 敏捷 {v.WholeAgi} + 固定加成 {Eff("攻击速度")}）×（1 + {Eff("攻击速度%")}%），常规上限 700 点。",
            "attackRate" => $"有效攻速 {GearNumber(v.AttackPoints)} ÷ 100 ÷ 基础攻击间隔 {GearNumber(s.AttackTime)} = {v.AttackRate:0.00} 次/秒。",
            "interval" => $"该英雄的基础攻击间隔 {GearNumber(s.AttackTime)} 秒 × 100 ÷ 有效攻速 {GearNumber(v.AttackPoints)} = {v.Interval:0.00} 秒/次。",
            "range" => $"{s.AttackType}攻击：基础距离 {GearNumber(s.Range)} + 装备、光环与升级 {Eff("攻击距离")}。永久升级独立叠加，近战折半。",
            "move" => $"（基础 {GearNumber(s.Move)} + 固定加成 {Eff("移动速度")}）×（1 + {Eff("移动速度%")}%），常规上限 550。",
            "armorExact" => $"固有护甲 {GearNumber(s.Armor)} + {v.WholeAgi} 敏捷 ÷ 6 + 装备、光环与升级 {Eff("护甲")} = {GearNumber(v.ArmorExact)}。",
            "physical" => $"物理抗性 = 0.06 × 护甲 ÷（1 + 0.06 × |护甲|）。以未取整的护甲折算，100 点物理伤害剩 {Ret(v.Physical)} 点，不含格挡。",
            "magic" => v.BaseMagic is null || s.MagicResistance is null
                ? "此版本的英雄快照未收录基础魔抗，无法得出总魔抗。"
                : $"固有 {GearNumber(s.MagicResistance.Value)}% + {v.WholeInt} 智力 × 0.125 + 永久升级 {Eff("直接魔法抗性%")} 个百分点，基础魔抗 {GearNumber(v.BaseMagic.Value)}%。装备与光环再减免剩余伤害的 {Eff("魔法抗性%")}%；100 点魔法伤害剩 {Ret(v.Magic ?? 0)} 点。",
            "status" => $"受状态抗性影响的 5 秒负面状态持续 {GearNumber(5 * (1 - v.Status / 100))} 秒；不等于减速幅度减少。",
            "slow" => $"原本 50% 的移速减缓，作用于此英雄时变为 {GearNumber(50 * (1 - v.Slow / 100))}%。",
            "evasion" => $"各有效来源对余下的命中概率依次生效；不计克敌机先时，普通攻击命中率 {Ret(v.Evasion)}%。",
            "spellAmp" => $"100 点可被技能增强放大的基础伤害，计算目标抗性前为 {GearNumber(100 + v.SpellAmp)} 点；敌方易伤不在这里叠加。",
            "hp" => $"基础 {GearNumber(s.Hp)} + {v.WholeStr} 力量 × 20 + 固定生命 {Eff("生命值")} + 每级 {Eff("每级生命值")} × {level}{(B("魔力转为额外生命%") > 0 ? $" + 魔力转化 {GearNumber(v.Mp * B("魔力转为额外生命%") / 100)}" : "")}，取整。",
            "mp" => $"基础 {GearNumber(s.Mp)} + {v.WholeInt} 智力 × 12 + 固定魔法 {Eff("魔法值")} + 每级 {Eff("每级魔法值")} × {level}，取整。",
            "hpRegen" => $"（基础 {GearNumber(s.HpRegen)} + 力量回复 {GearNumber(v.WholeStr * 0.1)} + 装备与光环 {Eff("生命恢复")}{(B("魔力转为额外生命%") > 0 ? $" + 魔力转化 {GearNumber(v.MpRegen)}" : "")}）×（1 + {GearNumber(v.HpAmp)}%）= {GearNumber(v.HpRegen)} 点/秒。",
            "mpRegen" => $"（基础 {GearNumber(s.MpRegen)} + 智力回复 {GearNumber(v.WholeInt * 0.05)} + 装备与光环 {Eff("魔法恢复")}）×（1 + {GearNumber(v.MpAmp)}%）= {GearNumber(v.MpRegen)} 点/秒。",
            "hpAmp" => $"生命恢复及两类吸血均乘以 {GearNumber(1 + v.HpAmp / 100)}。同组散华效果只取最高，不同有效来源按剩余比例叠加。",
            "mpAmp" => $"每秒魔法回复从 {GearNumber(v.MpFlat)} 提升至 {GearNumber(v.MpRegen)}。慧光系的魔法恢复增强只取最高值。",
            "lifesteal" or "creepLife" or "spellLifesteal" or "creepSpell" => FormatLifestealExplain(key, v, Eff),
            "castRange" => $"在技能原有施法距离上增加 {GearNumber(v.CastRange)}；以太透镜与达贡系不重复计入，永久升级独立叠加。",
            "aoe" => $"适用技能的作用半径增加 {GearNumber(v.Aoe)}；裂隙之石系同组取最高值，永久升级独立叠加。",
            "cooldown" => $"各有效来源依次缩短剩余冷却。10 秒 × (1 − {GearNumber(v.Cooldown)}%) = {SheetFmt(10 * (1 - v.Cooldown / 100), 3)} 秒。",
            "manaCost" => $"按剩余魔法消耗依次折减，慧光系只取最高值。原本消耗 100 点魔法的技能变为 {GearNumber(100 - v.ManaCost)} 点。",
            "debuffAmp" => $"施加给敌方的负面状态持续时间延长 {GearNumber(v.DebuffAmp)}%。原本 4 秒的负面状态变为 {GearNumber(4 * (1 + v.DebuffAmp / 100))} 秒。",
            _ => "",
        };
    }

    private static string FormatLifestealExplain(string key, HeroPanelValues v, Func<string, string> eff)
    {
        bool isSpell = key is "spellLifesteal" or "creepSpell";
        bool creep = key is "creepSpell" or "creepLife";
        double val = key switch
        {
            "lifesteal" => v.Lifesteal,
            "creepLife" => v.CreepLife,
            "spellLifesteal" => v.SpellLifesteal,
            _ => v.CreepSpell,
        };
        return $"{(isSpell ? "法术" : "攻击")}吸血 {eff(isSpell ? "法术吸血%" : "攻击吸血%")}% ×（1 + {GearNumber(v.HpAmp)}% 恢复增强）{(creep ? $" × {(isSpell ? "20" : "60")}% 非英雄系数" : "")}：每造成 100 点符合条件的实际伤害，回复 {GearNumber(val)} 点生命。";
    }

    private static Dictionary<string, string[]> SheetInputs(HeroPoolProfile hero, BuildTotalsResult totals)
    {
        string[] shared = ["全属性", "所选属性", "未选的两项属性"];
        string[] str = [.. shared, "力量"];
        string[] agi = [.. shared, "敏捷"];
        string[] intel = [.. shared, "智力"];
        string[] armor = [.. agi, "护甲"];
        string[] speed = [.. agi, "攻击速度", "攻击速度%"];
        List<string> hp = ["生命值", "每级生命值", .. str];
        string[] mp = ["魔法值", "每级魔法值", .. intel];
        string[] mpRegen = [.. intel, "魔法恢复", "魔法恢复增强%"];
        List<string> hpRegen = [.. str, "生命恢复", "生命恢复增强%"];
        if (totals.StatTotals.ContainsKey("魔力转为额外生命%"))
        {
            hp.Add("魔力转为额外生命%"); hp.AddRange(mp);
            hpRegen.Add("魔力转为额外生命%"); hpRegen.AddRange(mpRegen);
        }
        string primary = hero.BaseStats?.Primary ?? "str";
        string[] atkAttrs = primary switch
        {
            "all" => ["力量", "敏捷", "智力"],
            "agi" => ["敏捷"],
            "int" => ["智力"],
            _ => ["力量"],
        };
        return new(StringComparer.Ordinal)
        {
            ["str"] = str, ["agi"] = agi, ["int"] = intel,
            ["hp"] = [.. hp], ["mp"] = mp, ["hpRegen"] = [.. hpRegen], ["mpRegen"] = mpRegen,
            ["attack"] = [.. shared, .. atkAttrs, "攻击力", "基础攻击力增幅%"],
            ["baseAttack"] = [.. shared, .. atkAttrs],
            ["bonusAttack"] = ["攻击力", "基础攻击力增幅%"],
            ["attackPoints"] = speed, ["attackRate"] = speed, ["interval"] = speed,
            ["range"] = ["攻击距离"], ["move"] = ["移动速度", "移动速度%"],
            ["armorExact"] = armor, ["physical"] = armor,
            ["magic"] = [.. intel, "直接魔法抗性%", "魔法抗性%"],
            ["status"] = ["状态抗性%"], ["slow"] = ["减速抗性%"], ["evasion"] = ["闪避%"],
            ["spellAmp"] = ["技能增强%"], ["hpAmp"] = ["生命恢复增强%"], ["mpAmp"] = ["魔法恢复增强%"],
            ["lifesteal"] = ["攻击吸血%", "生命恢复增强%"], ["creepLife"] = ["攻击吸血%", "生命恢复增强%"],
            ["spellLifesteal"] = ["法术吸血%", "生命恢复增强%"], ["creepSpell"] = ["法术吸血%", "生命恢复增强%"],
            ["castRange"] = ["施法距离"], ["aoe"] = ["作用范围"], ["cooldown"] = ["冷却时间减少%"],
            ["manaCost"] = ["魔法消耗降低%"], ["debuffAmp"] = ["负面状态持续时间%"],
        };
    }

    public static string GearNumber(double value)
    {
        double rounded = Math.Round(value, 2, MidpointRounding.AwayFromZero);
        if (Math.Abs(rounded) < 1e-9) rounded = 0;
        return rounded.ToString("0.##", CultureInfo.InvariantCulture);
    }

    public static string SignedGear(double value, string unit = "") =>
        (value > 0 ? "+" : "") + GearNumber(value) + unit;

    private static bool IsNegativeProp(string label) =>
        label.Contains("降低", StringComparison.Ordinal) || label.Contains("减少", StringComparison.Ordinal) || label.Contains("缩减", StringComparison.Ordinal);

    private static string FormatSignedOverviewNum(double sum, bool isNeg, bool isPct)
    {
        string sign = isNeg ? "-" : "+";
        return $"{sign}{GearNumber(Math.Abs(sum))}{(isPct ? "%" : "")}";
    }

    private sealed class MutableGearStatSource(int slot, string itemKey, string itemName, string field,
        double raw, double mult, double value, string group, int priority, string note, string reason)
    {
        public int Slot { get; } = slot;
        public string ItemKey { get; } = itemKey;
        public string ItemName { get; } = itemName;
        public string Field { get; } = field;
        public double Raw { get; } = raw;
        public double Mult { get; } = mult;
        public double Value { get; } = value;
        public string Group { get; } = group;
        public int Priority { get; } = priority;
        public string Note { get; } = note;
        public string Reason { get; set; } = reason;
    }

    private sealed class MutableGearStatEntry(string id, string label, bool isPct)
    {
        public string Id { get; } = id;
        public string Label { get; } = label;
        public bool IsPct { get; } = isPct;
        public List<MutableGearStatSource> Sources { get; } = [];
    }

    private sealed class MutableCarrier(int slotIndex, string name, string iconKey, int count)
    {
        public int SlotIndex { get; } = slotIndex;
        public string Name { get; } = name;
        public string IconKey { get; } = iconKey;
        public int Count { get; set; } = count;
    }

    private sealed class MutablePropTotal(string label, double sum, bool isPct, bool isNeg)
    {
        public string Label { get; } = label;
        public double Sum { get; set; } = sum;
        public bool IsPct { get; } = isPct;
        public bool IsNeg { get; } = isNeg;
    }

    private sealed class MutableOverviewGroup(string category, string name, string iconKey)
    {
        public string Category { get; } = category;
        public string Name { get; } = name;
        public string IconKey { get; } = iconKey;
        public List<BuildOverviewRow> Rows { get; } = [];
        public Dictionary<int, MutableCarrier> CarrierMap { get; } = [];
        public Dictionary<string, MutablePropTotal> PropTotals { get; } = new(StringComparer.Ordinal);
    }

    [GeneratedRegex(@"^-?\d+$")]
    private static partial Regex IntNumberRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"^([+-]?)(\d*\.?\d+)(%?)$")]
    private static partial Regex NumberTokenRegex();

    [GeneratedRegex(@"\{\{([a-zA-Z0-9_]+)\}\}")]
    private static partial Regex TemplateVarRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"（(?:仅)?(近战|远程)(?:英雄)?）")]
    private static partial Regex AttackTypeLabelRegex();

    [GeneratedRegex(@"^item_dagon(?:_[2-5])?$")]
    private static partial Regex DagonRegex();

    [GeneratedRegex(@"_(\d+)$")]
    private static partial Regex TrailingRankRegex();
}

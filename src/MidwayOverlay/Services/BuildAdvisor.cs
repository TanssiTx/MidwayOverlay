using System.Collections.Immutable;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

internal sealed record BuildProgress(int Index, BuildGoal Goal, string Title, string Status, bool Met, bool CanConfirm, int ObservedCount);
internal sealed record SeenAffix(string Key, int? Level);
internal sealed record SeenOffer(
    Guid Id,
    string Key,
    ImmutableArray<SeenAffix> Affixes,
    int? Price,
    bool Sold,
    bool QuickPick = false,
    bool AutoDetected = false,
    ShelfOfferSlotKind SlotKind = ShelfOfferSlotKind.PrimaryTree,
    string AffixHint = "");
internal enum ReasonKind { Target, Affix, Upgrade, Component, Disassemble }
internal sealed record BuildReason(ReasonKind Kind, string Text);
internal sealed record BuildAdvice(IReadOnlyList<BuildProgress> Goals, Dictionary<string, List<BuildReason>> Reasons);

/// <summary>按模板优先级分配实物；候选配方各自试算，只消耗最终选择的那一路。</summary>
internal sealed class BuildAdvisor(OverlayDataPack pack, ActivityCatalog catalog)
{
    internal const string Scepter = "item_ultimate_scepter", Shard = "item_aghanims_shard", EnchantmentScroll = "item_dark_carnival_enchantment_scroll";
    private readonly Dictionary<string, EquipmentEntry> _equipment = pack.Equipment.ToDictionary(e => e.Key, StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _craftableByHero = new(StringComparer.Ordinal);

    public string Label(string key) => key switch
    {
        Scepter => "阿哈利姆神杖",
        Shard => "阿哈利姆魔晶",
        EnchantmentScroll => "附魔卷轴",
        _ => _equipment.TryGetValue(key, out var item) ? item.Name : catalog.Label(key)
    };

    public string Title(BuildGoal goal) => string.Join(" / ", goal.Keys.Select(Label));

    private sealed class Allocation(Dictionary<string, int> stock)
    {
        public Dictionary<string, int> Stock = stock;
        public int Cost, Parts, Used;
        public bool Held, DirectlyAvailable = true;
        public Dictionary<string, int> Missing = new(StringComparer.Ordinal);
    }

    private static Dictionary<string, int> Copy(Dictionary<string, int> stock) => new(stock, StringComparer.Ordinal);
    private static void Add(Dictionary<string, int> counts, string key, int n = 1) => counts[key] = counts.GetValueOrDefault(key) + n;

    private static bool Better(Allocation a, Allocation b) => a.Held != b.Held ? a.Held :
        a.DirectlyAvailable != b.DirectlyAvailable ? a.DirectlyAvailable :
        a.Cost != b.Cost ? a.Cost < b.Cost : a.Used > b.Used;

    private bool CanCraft(EquipmentEntry item, HeroPoolProfile? hero)
    {
        if (hero is null) return true;
        if (!_craftableByHero.TryGetValue(hero.InternalName, out var craftable))
        {
            // 直购池的装备及其商店料件可以取得；池外只沿已知拆解路径、特惠或零卷轴配方走。
            craftable = hero.ShopItems.Concat(hero.Antiques).Concat(hero.LtoAntiques ?? []).ToHashSet(StringComparer.Ordinal);
            var available = craftable.Concat(hero.ExtraAntiques.Select(x => x.Key))
                .Concat(_equipment.Values.Where(i => i.IsLto).Select(i => i.Key)).ToHashSet(StringComparer.Ordinal);
            foreach (var k in hero.ShopItems.Concat(hero.Antiques))
                if (_equipment.TryGetValue(k, out var source) && source.Recipe is { } rr)
                    available.UnionWith(Routes(rr).SelectMany(route => route));
            bool grew;
            do
            {
                grew = false;
                foreach (var e in _equipment.Values)
                    if (e.Recipe is { ScrollCost: 0 } rr && Routes(rr).Any(route => route.All(available.Contains)))
                    { craftable.Add(e.Key); grew |= available.Add(e.Key); }
            } while (grew);
            foreach (var e in hero.ExtraAntiques.Where(x => !x.ViaLabel.Contains("拆解", StringComparison.Ordinal))) craftable.Add(e.Key);
            _craftableByHero.Add(hero.InternalName, craftable);
        }
        return craftable.Contains(item.Key);
    }

    private static IEnumerable<IReadOnlyList<string>> Routes(RecipeSpec recipe) =>
        new[] { recipe.Components }.Concat(recipe.AlternativeRoutes ?? []);

    private bool MayUseRecipe(string key, EquipmentEntry item, HeroPoolProfile? hero, Dictionary<string, int> stock)
    {
        if (CanCraft(item, hero)) return true;
        if (item.Recipe is not { } recipe) return false;
        if (recipe.ScrollCost > 0 && stock.GetValueOrDefault("item_recipe_" + key["item_".Length..]) == 0) return false;
        return Routes(recipe).Any(route => route.GroupBy(k => k).All(g => stock.GetValueOrDefault(g.Key) >= g.Count()));
    }

    private Allocation Price(string key, Dictionary<string, int> stock, HeroPoolProfile? hero, HashSet<string> ancestors, bool top)
    {
        var result = new Allocation(Copy(stock)) { Parts = 1 };
        if (result.Stock.TryGetValue(key, out int n) && n > 0)
        {
            result.Stock[key] = n - 1; result.Held = true; result.Used = 1; return result;
        }
        _equipment.TryGetValue(key, out var item);
        var recipe = item?.Recipe;
        result.Cost = item?.Cost ?? 0;
        Add(result.Missing, key);
        if (item is null || recipe is null || !MayUseRecipe(key, item, hero, stock) || !ancestors.Add(key))
        {
            result.DirectlyAvailable = !top || item is not null && (hero is null || hero.ShopItems.Contains(key)
                || hero.Antiques.Contains(key) || item.IsLto);
            return result;
        }
        Allocation? best = null;
        foreach (var parts in Routes(recipe))
        {
            var trial = new Allocation(Copy(stock));
            foreach (string part in parts)
            {
                var child = Price(part, trial.Stock, hero, ancestors, false);
                trial.Stock = child.Stock; trial.Cost += child.Cost;
                // 没有任何现成材料的中间件保留一行，避免把长配方全部展开。
                if (child.Used == 0) { trial.Parts++; Add(trial.Missing, part); }
                else { trial.Used += child.Used; trial.Parts += child.Parts; foreach (var kv in child.Missing) Add(trial.Missing, kv.Key, kv.Value); }
            }
            if (recipe.ScrollCost > 0)
            {
                string scroll = "item_recipe_" + key["item_".Length..];
                trial.Parts++;
                if (trial.Stock.GetValueOrDefault(scroll) > 0) { trial.Stock[scroll]--; trial.Used++; }
                else { trial.Cost += recipe.ScrollCost; Add(trial.Missing, scroll); }
            }
            if (best is null || Better(trial, best)) best = trial;
        }
        ancestors.Remove(key);
        return best ?? result;
    }

    private void FindNeededParts(string key, HeroPoolProfile? hero, Dictionary<string, int> stock,
        HashSet<string> ancestors, HashSet<string> parts, HashSet<string> disassembly)
    {
        if (!_equipment.TryGetValue(key, out var item) || ancestors.Contains(key)) return;
        if (hero is not null)
            foreach (var x in hero.ExtraAntiques.Where(x => x.Key == key && x.ViaLabel.Contains("拆解", StringComparison.Ordinal)))
                foreach (string parent in x.ParentKeys) disassembly.Add(parent);
        if (item.Recipe is not { } r || !MayUseRecipe(key, item, hero, stock)) return;
        ancestors.Add(key);
        foreach (var route in Routes(r))
        {
            var remaining = stock;
            foreach (string part in route)
            {
                var sub = Price(part, remaining, hero, ancestors, false);
                if (!sub.Held && sub.Cost > 0)
                {
                    parts.Add(part);
                    FindNeededParts(part, hero, remaining, ancestors, parts, disassembly);
                }
                remaining = sub.Stock;
            }
        }
        ancestors.Remove(key);
    }

    internal static bool? UpgradeState(string key, GameLiveSnapshot snap) => !snap.IsConnected ? null : key switch
    {
        Scepter when snap.HasInventoryData && snap.OwnedItemKeys.Contains(Scepter) => true,
        Shard when snap.HasInventoryData && snap.OwnedItemKeys.Contains(Shard) => true,
        Scepter => snap.HasScepter,
        Shard => snap.HasShard,
        _ => null
    };

    private string? RequiredUpgrade(string affixKey) => catalog.Find(affixKey)?.Pool?.ToLowerInvariant() switch
    { "scepter" => Scepter, "shard" => Shard, _ => null };
    private string UpgradeCaption(string key, GameLiveSnapshot snapshot) =>
        Label(key) + (UpgradeState(key, snapshot) switch { true => "（已持有或已解锁）", false => "（尚未解锁）", null => "（解锁待确认）" });

    public BuildAdvice Evaluate(BuildPlan plan, GameLiveSnapshot snap, string? heroKey,
        IReadOnlyDictionary<int, int> manualCounts)
    {
        var rows = new List<BuildProgress>();
        Dictionary<string, List<BuildReason>> reasons = new(StringComparer.Ordinal);
        bool liveBag = snap.IsConnected && snap.HasInventoryData;
        var stock = new Dictionary<string, int>(StringComparer.Ordinal);
        if (liveBag) foreach (var k in snap.OwnedItemKeys) Add(stock, k);
        var hero = pack.Heroes.FirstOrDefault(h => h.InternalName == heroKey);
        void Hint(string k, ReasonKind kind, string text)
        {
            if (!reasons.TryGetValue(k, out var list)) reasons[k] = list = [];
            var reason = new BuildReason(kind, text);
            if (!list.Contains(reason)) list.Add(reason);
        }
        for (int i = 0; i < plan.Goals.Length; i++)
        {
            var g = plan.Goals[i]; string name = Title(g); bool met = false, canConfirm = false; string status;
            int observed = 0;
            if (g.Kind == BuildGoalKind.Equipment)
            {
                int have = 0, used = 0, total = 0, cost = 0;
                Dictionary<string, int> missing = new(StringComparer.Ordinal); bool craftable = true;
                for (int q = 0; q < g.Quantity; q++)
                {
                    Allocation? best = null;
                    foreach (var k in g.Keys)
                    {
                        var a = Price(k, stock, hero, new(StringComparer.Ordinal), true);
                        if (best is null || Better(a, best)) best = a;
                    }
                    if (best is null) continue;
                    if (!best.Held && best.Cost > 0)
                    {
                        foreach (var k in g.Keys)
                        {
                            var parts = new HashSet<string>(StringComparer.Ordinal);
                            var parents = new HashSet<string>(StringComparer.Ordinal);
                            FindNeededParts(k, hero, stock, new(StringComparer.Ordinal), parts, parents);
                            foreach (string part in parts) Hint(part, ReasonKind.Component, "配方分件：" + Label(k));
                            foreach (string parent in parents) Hint(parent, ReasonKind.Disassemble, "需拆解：" + Label(parent) + " → " + Label(k));
                        }
                    }
                    stock = best.Stock;
                    if (best.Held) { have++; continue; }
                    used += best.Used; total += best.Parts; cost += best.Cost; craftable &= best.DirectlyAvailable;
                    foreach (var kv in best.Missing) Add(missing, kv.Key, kv.Value);
                }
                met = liveBag && have >= g.Quantity;
                string held = $"已持有 {have}/{g.Quantity}";
                if (!liveBag) status = "等待背包";
                else if (met) status = held + " · 已达成";
                else if (!craftable) status = held + " · 需其他获取途径";
                else if (cost == 0) status = held + " · 配件齐备，待合成";
                else if (used == 0 && total == 1) status = held;
                else status = $"{held} · 配件 {used}/{total} · 图鉴补差 {cost:N0} 金";
                if (!met)
                {
                    foreach (string k in g.Keys)
                    {
                        Hint(k, ReasonKind.Target, "目标成装：" + name);
                    }
                    if (liveBag && used > 0 && missing.Count > 0)
                        status += "；待补 " + string.Join("、", missing.Select(x =>
                            (x.Key.StartsWith("item_recipe_", StringComparison.Ordinal) ? "卷轴" : Label(x.Key)) +
                            (x.Value > 1 ? $" ×{x.Value}" : "")).Distinct().Take(4));
                }
            }
            else if (g.Kind == BuildGoalKind.Upgrade)
            {
                var flags = g.Keys.Select(k => snap.IsConnected ? UpgradeState(k, snap) : null).ToArray();
                met = flags.Contains(true); status = met ? "已持有或已解锁" : flags.All(f => f == false) ? "尚未解锁" : "解锁状态待确认";
                if (!met) foreach (var k in g.Keys) Hint(k, ReasonKind.Upgrade, "解锁体系：" + Label(k));
            }
            else
            {
                // 只有出现具体纪念品键才算自动观察到；中立栏里的激活器不是纪念品名单。
                if (g.Kind == BuildGoalKind.Souvenir && liveBag)
                    foreach (var k in g.Keys)
                    {
                        int take = Math.Min(g.Quantity - observed, stock.GetValueOrDefault(k));
                        stock[k] = stock.GetValueOrDefault(k) - take; observed += take;
                    }
                var manual = manualCounts.GetValueOrDefault(i);
                int count = Math.Max(observed, manual);
                canConfirm = count < g.Quantity;
                met = count >= g.Quantity;
                status = observed >= g.Quantity ? $"背包已确认 {observed}/{g.Quantity}" :
                    manual > observed && observed > 0 ? $"背包 {observed}；手动确认共 {count}/{g.Quantity}" :
                    manual > observed ? $"手动确认 {count}/{g.Quantity}" :
                    observed > 0 ? $"背包已确认 {observed}/{g.Quantity}，其余待确认" :
                    g.Kind == BuildGoalKind.Affix ? "已装强化待确认" : "纪念品待确认";
                if (!met) foreach (var k in g.Keys)
                {
                    if (g.Kind == BuildGoalKind.Souvenir) Hint(k, ReasonKind.Target, "目标纪念品：" + name);
                    else
                    {
                        Hint(k, ReasonKind.Affix, "目标强化：" + name);
                        if (RequiredUpgrade(k) is { } upgrade && UpgradeState(upgrade, snap) != true)
                            Hint(upgrade, ReasonKind.Upgrade, "强化前置：" + Label(k));
                    }
                }
            }
            rows.Add(new(i, g, name, status, met, canConfirm, observed));
        }
        return new(rows, reasons);
    }

    public string[] OfferReasons(SeenOffer offer, BuildAdvice advice, GameLiveSnapshot snapshot)
    {
        var reasons = new List<BuildReason>();
        // 独立卷轴也必须核对自己的等级与目标条件，不能直接沿用静态搜索标签。
        if (advice.Reasons.TryGetValue(offer.Key, out var basic)) reasons.AddRange(basic.Where(s => s.Kind != ReasonKind.Affix));
        foreach (var aff in offer.Affixes)
        {
            foreach (var row in advice.Goals)
            {
                var goal = row.Goal;
                if (!row.Met && goal.Kind == BuildGoalKind.Affix && goal.Keys.Contains(aff.Key) &&
                    (offer.Key == aff.Key || goal.CarrierKey is null || goal.CarrierKey == offer.Key))
                {
                    if (aff.Level < goal.MinLevel) continue;
                    string level = aff.Level is null ? $"（档位待确认，需 {goal.MinLevel} 级）" : $"（{aff.Level} 级）";
                    var carrier = offer.Key == aff.Key && goal.CarrierKey is not null ? "，计划装到" + Label(goal.CarrierKey) : "";
                    var prefix = aff.Level is null ? "待核对强化：" : "目标强化：";
                    var requirement = RequiredUpgrade(aff.Key) is { } upgrade ? " · " + UpgradeCaption(upgrade, snapshot) : "";
                    reasons.Add(new(ReasonKind.Affix, prefix + Label(aff.Key) + level + carrier + requirement));
                }
                if (goal.Kind == BuildGoalKind.Upgrade)
                {
                    string? system = RequiredUpgrade(aff.Key);
                    if (system is not null && goal.Keys.Contains(system))
                        reasons.Add(new(ReasonKind.Upgrade, UpgradeCaption(system, snapshot) + "体系：" + Label(aff.Key)));
                }
            }
        }
        return reasons.Distinct().OrderBy(r => r.Kind).Select(r => r.Text).ToArray();
    }
}

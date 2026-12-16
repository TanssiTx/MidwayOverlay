using Avalonia.Media;
using MidwayOverlay.Models;
using MidwayOverlay.ViewModels;

namespace MidwayOverlay.Services;

internal enum PinnedMatchKind
{
    None = 0,
    OwnedComplete = 1,
    WholeItemInShop = 2,
    ComponentInShop = 3,
    ReadyToComplete = 4,
    CanAffordNow = 5,
}

internal sealed record PinnedEquipmentStatus(
    string Key,
    string Name,
    PinnedMatchKind Kind,
    bool IsOwnedComplete,
    bool IsWholeInShop,
    string AlertText,
    IReadOnlySet<string> ShelfMatchedDirectParts,
    ShelfPurchase? DirectOffer = null);

internal readonly record struct ShelfPurchase(int? Price, bool IsQuoted, int? Balance)
{
    private int? Shortfall => Price is int p && Balance is int g ? Math.Max(0, p - g) : null;
    public bool CanBuy => Shortfall == 0;
    public string HudStatus => Price is null ? "报价待确认" : Shortfall switch
    {
        null => "余额未知",
        0 => "可直购",
        int gap => $"直购差 {gap:N0} 金",
    };
    public string Describe(bool whole)
    {
        if (Price is not int price) return "报价待确认";
        string advice = Shortfall switch { null => "", 0 => whole ? " · 可直购" : " · 金币可买", int gap => $" · 还差 {gap:N0} 金" };
        return $"{(IsQuoted ? "报价" : "参考价")} {price:N0} 金{advice}";
    }
}

internal sealed record PinnedShopEvaluation(
    IReadOnlyDictionary<string, PinnedEquipmentStatus> ByPinnedKey,
    IReadOnlyDictionary<string, string> CardPinnedHints,
    IReadOnlyList<PinnedAlertBannerItem> Banners);

public sealed record PinnedAlertBannerItem(
    string Key,
    string Name,
    string AlertText,
    bool IsWholeOrOwned,
    IImage? Icon)
{
    public bool HasIcon => Icon is not null;
}

public sealed record OwnedUpgradeChipViewModel(
    string Key,
    string Name,
    string StatusText,
    bool IsReadyOrAffordable,
    IImage? Icon)
{
    public bool HasIcon => Icon is not null;
}

public sealed record LeafDecomposition(int Count, string Summary);

/// <summary>纯托管、零反射的配方基础散件拆解与实时背包/本轮货架/钉住装备匹配器。</summary>
internal static class PinnedShopMatcher
{
    public static LeafDecomposition DecomposeLeafComponents(
        EquipmentEntry entry,
        IReadOnlyDictionary<string, EquipmentEntry> equipByKey)
    {
        if (entry.UsesReferencePrice() || entry.Key.StartsWith("item_recipe_", StringComparison.Ordinal) ||
            entry.Recipe is not { Components.Count: > 0 } recipe)
            return new LeafDecomposition(0, string.Empty);

        List<string> bestLeaves = [];
        foreach (IReadOnlyList<string> route in AllRoutes(recipe))
        {
            List<string> leaves = [];
            HashSet<string> stack = new(StringComparer.Ordinal) { entry.Key };
            foreach (string compKey in route)
                CollectLeaves(compKey, equipByKey, stack, leaves);
            if (bestLeaves.Count == 0 || leaves.Count < bestLeaves.Count)
                bestLeaves = leaves;
        }

        if (bestLeaves.Count == 0)
            return new LeafDecomposition(0, string.Empty);

        string summary = string.Join(" + ", bestLeaves
            .GroupBy(k => equipByKey.TryGetValue(k, out var eq) ? eq.Name : k, StringComparer.Ordinal)
            .Select(g => g.Count() > 1 ? $"{g.Key} ×{g.Count()}" : g.Key));
        return new LeafDecomposition(bestLeaves.Count, summary);
    }

    private static void CollectLeaves(
        string key,
        IReadOnlyDictionary<string, EquipmentEntry> equipByKey,
        HashSet<string> stack,
        List<string> leaves)
    {
        if (key.StartsWith("item_recipe_", StringComparison.Ordinal))
            return;

        if (!equipByKey.TryGetValue(key, out var item))
            return;

        if (item.Recipe is not { Components.Count: > 0 } recipe || !stack.Add(key))
        {
            leaves.Add(key);
            return;
        }

        foreach (string child in recipe.Components)
            CollectLeaves(child, equipByKey, stack, leaves);

        stack.Remove(key);
    }

    public static PinnedShopEvaluation EvaluatePinnedEquipment(
        IReadOnlyList<string> pinnedKeys,
        IReadOnlyDictionary<string, EquipmentEntry> equipByKey,
        IReadOnlyDictionary<string, int> ownedCounts,
        int? currentGold,
        IReadOnlySet<string> activeShelfKeys,
        Func<string, EquipmentCardViewModel?> cardLookup,
        Func<string, IImage?> iconLookup,
        IReadOnlyDictionary<string, int?>? shelfQuotes = null)
    {
        Dictionary<string, PinnedEquipmentStatus> byPinned = new(StringComparer.Ordinal);
        Dictionary<string, List<string>> cardReasons = new(StringComparer.Ordinal);
        List<PinnedAlertBannerItem> banners = [];

        void AddCardReason(string itemKey, string text)
        {
            if (!cardReasons.TryGetValue(itemKey, out var list))
                cardReasons[itemKey] = list = [];
            if (!list.Contains(text, StringComparer.Ordinal))
                list.Add(text);
        }

        foreach (string targetKey in pinnedKeys.Distinct(StringComparer.Ordinal))
        {
            if (!equipByKey.TryGetValue(targetKey, out var target))
                continue;

            var card = cardLookup(targetKey);
            bool ownedComplete = ownedCounts.GetValueOrDefault(targetKey) > 0;
            HashSet<string> matchedDirectParts = new(StringComparer.Ordinal);
            List<string> directHits = [];
            List<string> subHits = [];
            HashSet<string> missingPartsForHints = new(StringComparer.Ordinal);

            if (ownedComplete)
            {
                const string alert = "背包已持有成装 ✓";
                byPinned[targetKey] = new(targetKey, target.Name, PinnedMatchKind.OwnedComplete, true, false, alert, matchedDirectParts);
                banners.Add(new(targetKey, target.Name, alert, true, iconLookup(target.IconKey)));
                continue;
            }

            // 扫描该钉住目标的所有合法配方路线，扣除背包已有份数后核对本轮货架
            if (target.Recipe is { Components.Count: > 0 } recipe)
            {
                // 优先检查当前选定/最优路线（与卡片显示一致），再检查其余替代路线
                IEnumerable<IReadOnlyList<string>> routes = card is not null && card.Components.Count > 0
                    ? new[] { card.Components.Where(c => !c.IsScroll).Select(c => c.Key).ToArray() }
                        .Concat(AllRoutes(recipe))
                    : AllRoutes(recipe);

                HashSet<string> seenDirectHitKeys = new(StringComparer.Ordinal);
                HashSet<string> seenSubHitPairs = new(StringComparer.Ordinal);

                foreach (IReadOnlyList<string> route in routes)
                {
                    Dictionary<string, int> remainingStock = new(ownedCounts, StringComparer.Ordinal);
                    List<string> missingDirect = [];
                    foreach (string partKey in route)
                    {
                        int copies = remainingStock.GetValueOrDefault(partKey);
                        if (copies > 0)
                        {
                            remainingStock[partKey] = copies - 1;
                        }
                        else
                        {
                            missingDirect.Add(partKey);
                        }
                    }

                    foreach (string partKey in missingDirect)
                    {
                        missingPartsForHints.Add(partKey);
                        if (activeShelfKeys.Contains(partKey))
                        {
                            matchedDirectParts.Add(partKey);
                            if (seenDirectHitKeys.Add(partKey) && equipByKey.TryGetValue(partKey, out var partEq))
                            {
                                string priceTag = ShelfPrice(partEq, currentGold, shelfQuotes).Describe(whole: false);
                                directHits.Add(priceTag.Length > 0 ? $"{partEq.Name}（{priceTag}）" : partEq.Name);
                            }
                        }
                        else if (equipByKey.TryGetValue(partKey, out var partEq) && partEq.Recipe is { Components.Count: > 0 })
                        {
                            HashSet<string> ancestors = new(StringComparer.Ordinal) { targetKey, partKey };
                            List<string> matchedSubKeys = [];
                            FindMissingShelfSubComponents(partEq, remainingStock, activeShelfKeys, equipByKey, ancestors, matchedSubKeys, missingPartsForHints);
                            if (matchedSubKeys.Count > 0)
                            {
                                matchedDirectParts.Add(partKey);
                                foreach (string subKey in matchedSubKeys)
                                {
                                    if (seenSubHitPairs.Add($"{subKey}->{partKey}") && equipByKey.TryGetValue(subKey, out var subEq))
                                    {
                                        string priceTag = ShelfPrice(subEq, currentGold, shelfQuotes).Describe(whole: false);
                                        string label = priceTag.Length > 0
                                            ? $"{subEq.Name}（合{partEq.Name} · {priceTag}）"
                                            : $"{subEq.Name}（合{partEq.Name}）";
                                        subHits.Add(label);
                                    }
                                }
                            }
                        }
                    }
                }
            }

            bool wholeInShop = activeShelfKeys.Contains(targetKey);
            if (wholeInShop)
            {
                AddCardReason(targetKey, "★ 本轮在售 · 已钉住目标成装");
            }
            foreach (string missKey in missingPartsForHints)
            {
                if (activeShelfKeys.Contains(missKey))
                    AddCardReason(missKey, $"★ 本轮在售 · 钉住所需：{target.Name}");
                else
                    AddCardReason(missKey, $"钉住所需：{target.Name}");
            }

            PinnedMatchKind kind;
            string alertText;
            ShelfPurchase? directOffer = null;
            if (wholeInShop)
            {
                kind = PinnedMatchKind.WholeItemInShop;
                directOffer = ShelfPrice(target, currentGold, shelfQuotes);
                alertText = $"★ 商店刷出整装（{directOffer.Value.Describe(whole: true)}）";
                if (directHits.Count > 0)
                    alertText += $" · 另有散件：{string.Join("、", directHits.Take(2))}";
            }
            else if (directHits.Count > 0 || subHits.Count > 0)
            {
                kind = PinnedMatchKind.ComponentInShop;
                if (directHits.Count > 0 && subHits.Count > 0)
                    alertText = $"◆ 商店有散件：{string.Join("、", directHits.Take(2))}；前置：{string.Join("、", subHits.Take(1))}";
                else if (directHits.Count > 0)
                    alertText = $"◆ 商店有散件：{string.Join("、", directHits.Take(3))}";
                else
                    alertText = $"◆ 商店有前置散件：{string.Join("、", subHits.Take(2))}";
            }
            else if (card is { IsReadyToComplete: true })
            {
                kind = PinnedMatchKind.ReadyToComplete;
                alertText = "配件已齐备，可合成 ✓";
            }
            else if (card is { HasRecipe: true, CanAffordNow: true, RemainingGold: > 0 })
            {
                kind = PinnedMatchKind.CanAffordNow;
                alertText = $"金币已够补齐（还差 {card.RemainingGold:N0} 金）";
            }
            else
            {
                kind = PinnedMatchKind.None;
                alertText = string.Empty;
            }

            byPinned[targetKey] = new(targetKey, target.Name, kind, false, wholeInShop, alertText, matchedDirectParts, directOffer);

            if (kind is PinnedMatchKind.WholeItemInShop or PinnedMatchKind.ComponentInShop or PinnedMatchKind.ReadyToComplete)
            {
                banners.Add(new(targetKey, target.Name, alertText, kind is PinnedMatchKind.WholeItemInShop or PinnedMatchKind.ReadyToComplete, iconLookup(target.IconKey)));
            }
        }

        Dictionary<string, string> cardHints = cardReasons.ToDictionary(
            kv => kv.Key,
            kv => string.Join("；", kv.Value.Take(2)),
            StringComparer.Ordinal);

        // 排序横幅：整装在售 -> 散件在售 -> 配件齐备 -> 背包已持有
        static int Priority(PinnedAlertBannerItem b) =>
            b.AlertText.StartsWith("★", StringComparison.Ordinal) ? 0 :
            b.AlertText.StartsWith("◆", StringComparison.Ordinal) ? 1 :
            b.AlertText.Contains("配件已齐备", StringComparison.Ordinal) ? 2 : 3;
        banners.Sort((a, b) => Priority(a).CompareTo(Priority(b)));

        return new PinnedShopEvaluation(byPinned, cardHints, banners);
    }

    private static void FindMissingShelfSubComponents(
        EquipmentEntry parent,
        IReadOnlyDictionary<string, int> remainingStock,
        IReadOnlySet<string> activeShelfKeys,
        IReadOnlyDictionary<string, EquipmentEntry> equipByKey,
        HashSet<string> ancestors,
        List<string> matchedSubKeys,
        HashSet<string> missingPartsForHints)
    {
        if (parent.Recipe is not { Components.Count: > 0 } recipe)
            return;

        foreach (IReadOnlyList<string> route in AllRoutes(recipe))
        {
            Dictionary<string, int> stockCopy = new(remainingStock, StringComparer.Ordinal);
            foreach (string childKey in route)
            {
                int copies = stockCopy.GetValueOrDefault(childKey);
                if (copies > 0)
                {
                    stockCopy[childKey] = copies - 1;
                    continue;
                }

                missingPartsForHints.Add(childKey);
                if (activeShelfKeys.Contains(childKey))
                {
                    if (!matchedSubKeys.Contains(childKey, StringComparer.Ordinal))
                        matchedSubKeys.Add(childKey);
                }
                else if (equipByKey.TryGetValue(childKey, out var childEq) &&
                         childEq.Recipe is { Components.Count: > 0 } &&
                         ancestors.Add(childKey))
                {
                    FindMissingShelfSubComponents(childEq, stockCopy, activeShelfKeys, equipByKey, ancestors, matchedSubKeys, missingPartsForHints);
                    ancestors.Remove(childKey);
                }
            }
        }
    }

    public static IReadOnlyList<OwnedUpgradeChipViewModel> EvaluateOwnedUpgrades(
        IReadOnlyList<EquipmentCardViewModel> catalog,
        IReadOnlyDictionary<string, int> ownedCounts)
    {
        if (ownedCounts.Count == 0)
            return [];

        return catalog
            .Where(c => c.HasRecipe && c.OwnedComponentCount > 0 && ownedCounts.GetValueOrDefault(c.Key) == 0)
            .OrderByDescending(c => c.IsReadyToComplete ? 1 : 0)
            .ThenByDescending(c => c.CanAffordNow ? 1 : 0)
            .ThenBy(c => c.RemainingGold)
            .ThenByDescending(c => c.OwnedComponentCount)
            .ThenBy(c => c.Name, StringComparer.Ordinal)
            .Take(8)
            .Select(c =>
            {
                string status = c.IsReadyToComplete
                    ? "配件齐备"
                    : c.CanAffordNow
                        ? $"差 {c.RemainingGold:N0} · 够钱"
                        : $"差 {c.RemainingGold:N0} 金";
                return new OwnedUpgradeChipViewModel(c.Key, c.Name, status, c.IsReadyToComplete || c.CanAffordNow, c.Icon);
            })
            .ToArray();
    }

    private static IEnumerable<IReadOnlyList<string>> AllRoutes(RecipeSpec recipe)
    {
        yield return recipe.Components;
        if (recipe.AlternativeRoutes is { Count: > 0 } alts)
        {
            foreach (var alt in alts)
                yield return alt;
        }
    }

    private static ShelfPurchase ShelfPrice(EquipmentEntry item, int? gold, IReadOnlyDictionary<string, int?>? quotes)
    {
        int? quote = quotes?.GetValueOrDefault(item.Key);
        int? cost = quote ?? (item.Cost > 0 && !item.UsesReferencePrice() ? item.Cost : null);
        return new(cost, quote.HasValue, gold);
    }
}

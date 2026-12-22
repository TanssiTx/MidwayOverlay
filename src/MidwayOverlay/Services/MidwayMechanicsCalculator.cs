namespace MidwayOverlay.Services;

public enum ShopCandidateKind
{
    ShopItem = 0,
    DirectAntique = 1,
}

public sealed record ShopWeightCandidate(
    string Key,
    string Name,
    int Cost,
    ShopCandidateKind Kind,
    bool HasOwnedComponent,
    bool IsAlreadyOwned,
    int? ShelfQuote = null);

public sealed record ShopWeightResult(
    string Key,
    double Weight,
    double SharePct,
    string ReasonTag,
    string HintText);

public sealed record ShopRefreshEvaluation(
    int ActIndex,
    int PaidRerollCount,
    int NextPaidRerollCost,
    double TomeHeatDelta,
    bool ShouldTrimCashToProtectShelf,
    string SummaryText,
    IReadOnlyDictionary<string, ShopWeightResult> ByKey);

public enum AugmentBucketKind
{
    RegularSkill = 0,
    InnateSkill = 1,
    ShardOrScepterSkill = 2,
    Souvenir = 3,
}

public sealed record AugmentBucketInput(
    string Id,
    string Name,
    AugmentBucketKind Kind,
    bool IsUnlocked,
    int SocketedCount,
    bool HasFirstUnlockBonus = false);

public sealed record AugmentBucketResult(
    string Id,
    string Name,
    AugmentBucketKind Kind,
    bool IsUnlocked,
    int SocketedCount,
    double BaseWeight,
    double AppliedSocketBonus,
    double EffectiveWeight,
    double ExclusiveSharePct,
    double OverallChancePct,
    bool IsCapped);

public sealed record AugmentPoolEvaluation(
    int RoundNumber,
    double SocketBonusCap,
    bool IsComponentCarrier,
    double ExclusiveChannelPct,
    double GenericChannelPct,
    double TotalWeight,
    IReadOnlyList<AugmentBucketResult> Buckets,
    string SummaryText);

public sealed record AugmentRarityEvaluation(
    bool HasLegendaryChanceBlessing,
    int ComponentPityStreak,
    double ComponentCommonPct,
    double ComponentUncommonPct,
    double ComponentRarePct,
    double ComponentLegendaryBasePct,
    double ComponentPityBonusPct,
    double ComponentLegendaryPct,
    double ScrollCommonPct,
    double ScrollUncommonPct,
    double ScrollRarePct,
    double ScrollLegendaryPct,
    double ScrollTruncatedCommonPct,
    double ScrollTruncatedUncommonPct,
    double ScrollTruncatedRarePct,
    double ScrollTruncatedLegendaryPct,
    string ComponentSummaryText,
    string ScrollSummaryText);

public sealed record RolloverEvaluation(
    int AscensionLevel,
    int RoundNumber,
    int RoundGoldPool,
    int EarnedGold,
    int UnearnedGold,
    int GoldKeepPct,
    int RecoverableGold,
    int LostGold,
    int XpKeepPct,
    string SummaryText);

public sealed record FullAugmentBudgetEvaluation(
    int TotalBudgetGold,
    int BareEquipmentCost,
    int TotalSockets,
    int FreeAffixCount,
    int PaidSocketCount,
    int EstimatedAffixAndToolsCost,
    int ShardAndRerollCost,
    int TotalEstimatedCost,
    int RemainingGold,
    bool IsFeasible,
    string SummaryText);

/// <summary>
/// 迷乱奇境（Steam Build 27585762）进阶机制纯函数计算引擎：
/// 1) 商店下一次刷新 8 重权重与加速刷新成本；
/// 2) 强化分桶权重与关卡段位封顶；
/// 3) 上一关未拿金币与经验跨关结转试算。
/// </summary>
public static class MidwayMechanicsCalculator
{
    public const double ShopUpgradeMultiplier = 12.0;
    public const double AntiqueUpgradeEffectiveness = 0.75;
    public const double AntiqueUpgradeMultiplier = 1.0 + AntiqueUpgradeEffectiveness * (ShopUpgradeMultiplier - 1.0); // 9.25
    public const double AntiqueBaseMultiplier = 0.10;
    public const double UnaffordableFirstMultiplier = 0.04;
    public const double UnaffordableRerollMultiplier = 0.20;
    public const double SeenNotBoughtMultiplier = 0.50;
    public const double SkippedAffordableMultiplier = 0.05;
    public const double LowCostThresholdPct = 20.0;
    public const double LowCostMultiplier = 0.02;

    public const int RerollStepCost = 15;
    public const int RerollQuadraticCost = 5;
    public const double TomeStartHeat = -0.25;
    public const double TomeStepHeat = 0.25;

    public const double AffixRegularWeight = 1.0;
    public const double AffixSouvenirWeight = 1.0;
    public const double AffixInnateWeight = 0.5;
    public const double AffixShardScepterWeight = 1.25;
    public const double AffixShardScepterFirstBonus = 0.60;
    public const double AffixSocketBonusStep = 0.25;
    public const double StandaloneGenericChancePct = 10.0;
    public const double ComponentBaseLegendaryPct = 1.0;
    public const double ComponentBlessedLegendaryPct = 2.0;
    public const double ComponentLegendaryPityStepPct = 0.2;
    public const double ComponentBaseRarePct = 8.0;
    public const double ComponentBaseUncommonPct = 30.0;
    public const double ScrollWeightCommon = 60.0;
    public const double ScrollWeightUncommon = 25.0;
    public const double ScrollWeightRare = 12.5;
    public const double ScrollWeightLegendary = 2.5;
    public const int ScrollTruncatedCommon = 60;
    public const int ScrollTruncatedUncommon = 25;
    public const int ScrollTruncatedRare = 12;
    public const int ScrollTruncatedLegendary = 2;

    public const int ExtraLifeBasePrice = 500;
    public const int ExtraLifePerAscension = 100;
    public const int ExtraLifeMaxPrice = 800;

    public const int AncientMaxAffixLevel = 5;
    public const double StandaloneScrollPriceMultiplier = 2.0;
    public const int UpgradeToolBaseCost = 1500;
    public const int UpgradeToolLtoCost = 1200;
    public const int ExtractToolCost = 500;
    public const int CleanseToolBaseCost = 1000;
    public const int AugmentCostBlessingDiscountPct = 5;
    private static readonly int[] DefaultAffixBaseCosts = [250, 500, 800, 1200];

    public static int GetRerollBaseCost(int actIndex) => Math.Clamp(actIndex, 0, 2) switch
    {
        0 => 50,
        1 => 125,
        _ => 200,
    };

    public static string ShopRoundBand(int priceBand) => priceBand switch { 0 => "1–4", 1 => "5–9", _ => "10–14" };

    public static int CalculateNextRerollCost(int actIndex, int paidRerollCount)
    {
        int n = Math.Max(0, paidRerollCount);
        return GetRerollBaseCost(actIndex) + RerollStepCost * n + RerollQuadraticCost * n * n;
    }

    public static double CalculateTomeHeatDelta(int paidRerollCount) =>
        TomeStartHeat + TomeStepHeat * Math.Max(0, paidRerollCount);

    public static int GetExtraLifePrice(int ascensionLevel) =>
        Math.Min(ExtraLifeMaxPrice, ExtraLifeBasePrice + Math.Clamp(ascensionLevel, 0, 5) * ExtraLifePerAscension);

    public static double GetAugmentSocketCapForRound(int roundNumber) => roundNumber switch
    {
        <= 3 => 0.0,
        <= 5 => 0.25,
        <= 7 => 0.50,
        <= 9 => 0.75,
        <= 11 => 1.00,
        <= 13 => 1.50,
        _ => 2.00,
    };

    public static ShopRefreshEvaluation EvaluateShopWeights(
        IReadOnlyList<ShopWeightCandidate> candidates,
        int? currentGold,
        IReadOnlySet<string> currentShelfKeys,
        IReadOnlySet<string> seenUnboughtKeys,
        IReadOnlySet<string> skippedAffordableKeys,
        int actIndex,
        int paidRerollCount,
        bool isRerollPreview = true)
    {
        int clampedAct = Math.Clamp(actIndex, 0, 2);
        int clampedRerolls = Math.Max(0, paidRerollCount);
        int nextCost = CalculateNextRerollCost(clampedAct, clampedRerolls);
        double tomeHeat = CalculateTomeHeatDelta(clampedRerolls);

        List<(string Key, double Weight, string Reason)> scored = new(candidates.Count);
        double totalWeight = 0.0;
        bool hasAffordableOnShelf = false;

        foreach (ShopWeightCandidate item in candidates)
        {
            if (item.IsAlreadyOwned)
            {
                continue;
            }

            bool onShelf = currentShelfKeys.Contains(item.Key);
            int? price = onShelf && item.ShelfQuote.HasValue ? item.ShelfQuote : item.Cost > 0 ? item.Cost : null;
            if (onShelf && currentGold is { } g && price is int quoted && g >= quoted)
            {
                hasAffordableOnShelf = true;
            }

            double w;
            string reason = "";

            if (item.Kind == ShopCandidateKind.DirectAntique)
            {
                w = item.HasOwnedComponent ? AntiqueUpgradeMultiplier : AntiqueBaseMultiplier;
                reason = item.HasOwnedComponent ? "古董配件定向 ×9.25" : "裸古董 ×0.1";
            }
            else
            {
                w = item.HasOwnedComponent ? ShopUpgradeMultiplier : 1.0;
                if (item.HasOwnedComponent)
                {
                    reason = "配件定向 ×12";
                }
            }

            if (currentGold is { } balance && price is int cost && balance < cost)
            {
                w *= isRerollPreview ? UnaffordableRerollMultiplier : UnaffordableFirstMultiplier;
                reason = reason.Length > 0 ? reason + "·差钱降权" : "差钱降权";
            }
            else if (currentGold is > 0 && price is > 0 && price < currentGold * (LowCostThresholdPct / 100.0))
            {
                w *= LowCostMultiplier;
                reason = reason.Length > 0 ? reason + "·低价过滤" : "低价过滤";
            }

            bool isSeen = seenUnboughtKeys.Contains(item.Key) || onShelf;
            bool isSkippedAffordable = skippedAffordableKeys.Contains(item.Key);
            if (isSeen)
            {
                w *= SeenNotBoughtMultiplier;
                reason += (reason.Length > 0 ? " · " : "") + "已见 ×0.5";
            }

            if (isSkippedAffordable)
            {
                w *= SkippedAffordableMultiplier;
                reason += (reason.Length > 0 ? " · " : "") + "跳过冷宫 ×0.05";
            }

            if (w <= 0)
            {
                continue;
            }

            scored.Add((item.Key, w, reason));
            totalWeight += w;
        }

        Dictionary<string, ShopWeightResult> byKey = new(scored.Count, StringComparer.Ordinal);
        foreach (var (key, weight, reason) in scored)
        {
            double pct = totalWeight > 0 ? weight / totalWeight * 100.0 : 0.0;
            string suffix = reason.Length > 0 ? $"（{reason}）" : "";
            string share = pct is > 0 and < 0.1 ? "<0.1" : $"{pct:0.#}";
            string phase = currentShelfKeys.Contains(key) ? "在售权重" : "下轮权重";
            string hint = $"{phase} {weight:0.#####} · 池内 {share}%{suffix}";
            byKey[key] = new ShopWeightResult(key, weight, pct, reason, hint);
        }

        string heatText = tomeHeat >= 0 ? $"属性书回暖 +{tomeHeat:0.00}" : $"属性书初始降温 {tomeHeat:0.00}";
        string protectTip = hasAffordableOnShelf
            ? " · 跳过买得起的在售装备：模型权重 ×0.025。若刷新前余额已不够买，则只记已见 ×0.5。"
            : "";
        string balanceNote = currentGold.HasValue ? "" : " · 金币未知，只记已见，不判冷宫";
        string summary = $"{ShopRoundBand(clampedAct)} 关价档 · 已付刷 {clampedRerolls} 次 · 下次刷新 {nextCost:N0} 金 · {heatText}{balanceNote}{protectTip}";

        return new ShopRefreshEvaluation(
            clampedAct,
            clampedRerolls,
            nextCost,
            tomeHeat,
            hasAffordableOnShelf,
            summary,
            byKey);
    }

    public static AugmentPoolEvaluation EvaluateAugmentBuckets(
        IReadOnlyList<AugmentBucketInput> inputs,
        int roundNumber,
        bool isComponentCarrier)
    {
        int clampedRound = Math.Clamp(roundNumber, 1, 14);
        double cap = GetAugmentSocketCapForRound(clampedRound);
        double exclusivePct = isComponentCarrier ? 100.0 : 100.0 - StandaloneGenericChancePct;
        double genericPct = 100.0 - exclusivePct;

        List<(AugmentBucketInput Input, double BaseWeight, double Bonus, double Effective, bool Capped)> temp = new(inputs.Count);
        double totalWeight = 0.0;

        foreach (AugmentBucketInput bucket in inputs)
        {
            if (!bucket.IsUnlocked)
            {
                temp.Add((bucket, 0.0, 0.0, 0.0, false));
                continue;
            }

            double baseWeight = bucket.Kind switch
            {
                AugmentBucketKind.InnateSkill => AffixInnateWeight,
                AugmentBucketKind.ShardOrScepterSkill => AffixShardScepterWeight + (bucket.HasFirstUnlockBonus ? AffixShardScepterFirstBonus : 0.0),
                AugmentBucketKind.Souvenir => AffixSouvenirWeight,
                _ => AffixRegularWeight,
            };

            int socketed = Math.Max(0, bucket.SocketedCount);
            double rawBonus = socketed * AffixSocketBonusStep;
            double appliedBonus = Math.Min(rawBonus, cap);
            bool capped = cap > 0 ? rawBonus >= cap && socketed > 0 : socketed > 0;
            double eff = baseWeight + appliedBonus;

            temp.Add((bucket, baseWeight, appliedBonus, eff, capped));
            totalWeight += eff;
        }

        List<AugmentBucketResult> results = new(temp.Count);
        foreach (var (input, baseWeight, bonus, eff, capped) in temp)
        {
            double exclShare = totalWeight > 0 && eff > 0 ? eff / totalWeight * 100.0 : 0.0;
            double overallChance = exclShare * (exclusivePct / 100.0);
            results.Add(new AugmentBucketResult(
                input.Id,
                input.Name,
                input.Kind,
                input.IsUnlocked,
                Math.Max(0, input.SocketedCount),
                baseWeight,
                bonus,
                eff,
                exclShare,
                overallChance,
                capped));
        }

        int activeCount = results.Count(r => r.IsUnlocked);
        string capHint = cap <= 0
            ? "第 1–3 关同桶镶嵌不加权（上限 +0.00）"
            : $"第 {clampedRound} 关单桶镶嵌加权上限 +{cap:0.00}（需 {(int)Math.Round(cap / AffixSocketBonusStep)} 条已镶嵌）";
        string carrierHint = isComponentCarrier
            ? "配件孔 100% 走专属桶（不出通用物品强化）"
            : "独立卷轴槽 90% 走专属桶 · 10% 走通用物品强化";
        string summary = $"{capHint} · {carrierHint} · 当前有效分桶 {activeCount} 个";

        return new AugmentPoolEvaluation(
            clampedRound,
            cap,
            isComponentCarrier,
            exclusivePct,
            genericPct,
            totalWeight,
            results,
            summary);
    }

    public static AugmentRarityEvaluation EvaluateAugmentRarity(
        bool hasLegendaryChanceBlessing,
        int componentPityStreak)
    {
        int streak = Math.Clamp(componentPityStreak, 0, 500);
        double legBase = hasLegendaryChanceBlessing ? ComponentBlessedLegendaryPct : ComponentBaseLegendaryPct;
        double pityBonus = Math.Round(streak * ComponentLegendaryPityStepPct, 4);
        double compLeg = Math.Min(100.0, legBase + pityBonus);
        double compRare = Math.Min(ComponentBaseRarePct, Math.Max(0.0, 100.0 - compLeg));
        double compUncommon = Math.Min(ComponentBaseUncommonPct, Math.Max(0.0, 100.0 - compLeg - compRare));
        double compCommon = Math.Max(0.0, Math.Round(100.0 - compLeg - compRare - compUncommon, 4));

        double scrollTotal = ScrollWeightCommon + ScrollWeightUncommon + ScrollWeightRare + ScrollWeightLegendary;
        double scrollCommon = ScrollWeightCommon / scrollTotal * 100.0;
        double scrollUncommon = ScrollWeightUncommon / scrollTotal * 100.0;
        double scrollRare = ScrollWeightRare / scrollTotal * 100.0;
        double scrollLeg = ScrollWeightLegendary / scrollTotal * 100.0;

        double truncTotal = ScrollTruncatedCommon + ScrollTruncatedUncommon + ScrollTruncatedRare + ScrollTruncatedLegendary;
        double truncCommon = ScrollTruncatedCommon / truncTotal * 100.0;
        double truncUncommon = ScrollTruncatedUncommon / truncTotal * 100.0;
        double truncRare = ScrollTruncatedRare / truncTotal * 100.0;
        double truncLeg = ScrollTruncatedLegendary / truncTotal * 100.0;

        string baseNote = hasLegendaryChanceBlessing ? "护身符翻倍 2.0%" : "基础 1.0%";
        string pityNote = streak > 0 ? $" + 未出 {streak} 次保底 +{pityBonus:0.#}%" : "";
        string compSummary =
            $"散件附带基准：普通 {compCommon:0.#}% · 罕见 {compUncommon:0.#}% · 稀有 {compRare:0.#}% · 传说 {compLeg:0.#}%（{baseNote}{pityNote}；未计护身符运气升档）";
        string scrollSummary =
            $"独立卷轴固定权重（60 / 25 / 12.5 / 2.5）：普通 {scrollCommon:0.#}% · 罕见 {scrollUncommon:0.#}% · 稀有 {scrollRare:0.#}% · 传说 {scrollLeg:0.#}%（若整数截断 60/25/12/2 则传说约 {truncLeg:0.##}%）";

        return new AugmentRarityEvaluation(
            hasLegendaryChanceBlessing,
            streak,
            compCommon,
            compUncommon,
            compRare,
            legBase,
            pityBonus,
            compLeg,
            scrollCommon,
            scrollUncommon,
            scrollRare,
            scrollLeg,
            truncCommon,
            truncUncommon,
            truncRare,
            truncLeg,
            compSummary,
            scrollSummary);
    }

    public static RolloverEvaluation CalculateRollover(
        int ascensionLevel,
        int roundNumber,
        int roundGoldPool,
        int earnedGold)
    {
        int asc = Math.Clamp(ascensionLevel, 0, 5);
        int pool = Math.Max(0, roundGoldPool);
        int earned = Math.Clamp(earnedGold, 0, pool);
        int unearned = Math.Max(0, pool - earned);
        int keepPct = Math.Max(75, 100 - asc * 5);
        int recoverable = (int)Math.Round(unearned * (keepPct / 100.0), MidpointRounding.AwayFromZero);
        int lost = unearned - recoverable;

        string summary = unearned == 0
            ? $"第 {roundNumber} 关金币池 {pool:N0} 金已拿满，无结转差额；未拿经验恒定 100% 结转。"
            : $"第 {roundNumber} 关池 {pool:N0} 金、未拿 {unearned:N0} 金 → 难度 {asc + 1}（{keepPct}%）下关实际可多拿 {recoverable:N0} 金（损耗 {lost:N0} 金）；未拿经验 100% 全额结转。";

        return new RolloverEvaluation(
            asc,
            roundNumber,
            pool,
            earned,
            unearned,
            keepPct,
            recoverable,
            lost,
            100,
            summary);
    }

    /// <summary>
    /// 计算第 5 档「远古」强化数值（严格对应 Build 27585762 客户端外推逻辑）：
    /// 冷却/魔耗/充能恢复类按第 3→4 档剩余比例等比递减并向上取整（封顶 99%）；
    /// 其余常规数值与整数词条按第 3→4 档跨度线性延伸。
    /// </summary>
    public static double CalculateAncientAffixValue(double tier3Value, double tier4Value, bool isCooldownOrManaReduction)
    {
        if (isCooldownOrManaReduction && tier4Value >= 0.0 && tier3Value < 100.0)
        {
            double ratio = Math.Clamp((100.0 - tier4Value) / (100.0 - tier3Value), 0.0, 1.0);
            double extrapolated = 100.0 - (100.0 - tier4Value) * ratio;
            return Math.Min(99.0, Math.Ceiling(extrapolated - 1e-6));
        }

        double linear = tier4Value + (tier4Value - tier3Value);
        if (tier4Value >= 0.0 && linear < 0.0) return 0.0;
        if (tier4Value < 0.0 && linear > 0.0) return 0.0;
        return Math.Round(linear, 4);
    }

    public static bool IsMultiplicativeReductionLabel(string label) =>
        label.Contains("冷却缩减", StringComparison.Ordinal) ||
        label.Contains("魔耗降低", StringComparison.Ordinal) ||
        label.Contains("充能恢复", StringComparison.Ordinal);

    public static string ComputeAncientTierValueText(string label, string t3, string t4, bool hasFourTiers)
    {
        if (!hasFourTiers)
            return "";

        if (!TryParseTierNumber(t3, out double v3, out _, out string suffix3) ||
            !TryParseTierNumber(t4, out double v4, out string prefix, out string suffix4))
        {
            return "";
        }

        bool isPct = suffix3 == "%" && suffix4 == "%";
        string suffix = suffix4.Length > 0 ? suffix4 : suffix3;
        if (IsMultiplicativeReductionLabel(label) && isPct && v3 > 0.0 && v4 > v3 && v4 < 100.0)
        {
            double v5Mult = CalculateAncientAffixValue(v3, v4, true);
            return $"{prefix}{Math.Round(v5Mult).ToString("0", System.Globalization.CultureInfo.InvariantCulture)}%";
        }

        double v5 = CalculateAncientAffixValue(v3, v4, false);
        double rounded = Math.Round(v5, 2, MidpointRounding.AwayFromZero);
        if (Math.Abs(rounded) < 1e-9) rounded = 0.0;
        string signPrefix = rounded > 0.0 ? prefix : "";
        return $"{signPrefix}{rounded.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}{suffix}";
    }

    public static string FormatAncientTierPreview(string label, string t1, string t2, string t3, string t4, bool hasFourTiers)
    {
        if (!hasFourTiers)
        {
            return "";
        }

        string ancient = ComputeAncientTierValueText(label, t3, t4, true);
        if (string.IsNullOrEmpty(ancient))
        {
            return $"传说（4 档）：{t4} · 可用强化升级工具（特惠 1,200 金）升至远古（5 档上限）";
        }

        return $"传说（4 档）：{t4} · 用强化升级工具升至远古（5 档上限）：{ancient}";
    }

    public static int GetComponentAffixSurcharge(int tier, bool hasAugmentCostBlessing = false, int shopDiscountPct = 0)
    {
        int idx = Math.Clamp(tier, 1, 4) - 1;
        double cost = DefaultAffixBaseCosts[idx];
        if (hasAugmentCostBlessing)
        {
            cost *= (100.0 - AugmentCostBlessingDiscountPct) / 100.0;
        }
        if (shopDiscountPct > 0)
        {
            cost *= Math.Clamp(100.0 - shopDiscountPct, 0.0, 100.0) / 100.0;
        }
        return (int)Math.Round(cost, MidpointRounding.AwayFromZero);
    }

    public static int GetStandaloneScrollCost(int tier, bool hasAugmentCostBlessing = false)
    {
        int idx = Math.Clamp(tier, 1, 4) - 1;
        double cost = DefaultAffixBaseCosts[idx] * StandaloneScrollPriceMultiplier;
        if (hasAugmentCostBlessing)
        {
            cost *= (100.0 - AugmentCostBlessingDiscountPct) / 100.0;
        }
        return (int)Math.Round(cost, MidpointRounding.AwayFromZero);
    }

    public static FullAugmentBudgetEvaluation EvaluateFullAugmentFeasibility(
        int bareEquipmentCost,
        int totalSockets,
        int totalBudgetGold = 38000,
        bool hasDittoCopy = true,
        bool hasAugmentCostBlessing = true,
        bool includeShard = true,
        int rerollBudget = 1200,
        int additionalUnlockCost = 0)
    {
        int freeAffixes = hasDittoCopy ? 6 : 5;
        int paidSockets = Math.Max(0, totalSockets - freeAffixes);
        int scrollSockets = Math.Min(2, paidSockets);
        int scrollCost = (scrollSockets >= 1 ? GetStandaloneScrollCost(3, hasAugmentCostBlessing) : 0) +
                         (scrollSockets >= 2 ? GetStandaloneScrollCost(2, hasAugmentCostBlessing) : 0);
        int compSockets = Math.Max(0, paidSockets - scrollSockets);
        int compT4 = Math.Min(1, compSockets);
        int compRest = Math.Max(0, compSockets - compT4);
        double avgMidComp = (GetComponentAffixSurcharge(3, hasAugmentCostBlessing) +
                             GetComponentAffixSurcharge(2, hasAugmentCostBlessing)) / 2.0;
        int compCost = compT4 * GetComponentAffixSurcharge(4, hasAugmentCostBlessing) +
                       (int)Math.Round(compRest * avgMidComp, MidpointRounding.AwayFromZero);

        int affixAndTools = scrollCost + compCost + UpgradeToolLtoCost + ExtractToolCost;
        int shardAndReroll = (includeShard ? 1120 : 0) + Math.Max(0, rerollBudget);
        int unlock = Math.Max(0, additionalUnlockCost);
        int total = Math.Max(0, bareEquipmentCost) + affixAndTools + shardAndReroll + unlock;
        int remaining = totalBudgetGold - total;
        bool feasible = remaining >= 0;

        string unlockText = unlock > 0 ? $" + 神杖 {unlock:N0}" : "";
        string balance = feasible ? $"结余 {remaining:N0}" : $"超支 {-remaining:N0}";
        string summary = $"装备 {bareEquipmentCost:N0} + {totalSockets} 孔强化与工具 {affixAndTools:N0} + 魔晶及刷新 {shardAndReroll:N0}{unlockText} = 约 {total:N0} 金（{balance} 金）";

        return new FullAugmentBudgetEvaluation(
            totalBudgetGold,
            bareEquipmentCost,
            totalSockets,
            freeAffixes,
            paidSockets,
            affixAndTools,
            shardAndReroll,
            total,
            remaining,
            feasible,
            summary);
    }

    private static bool TryParseTierNumber(string raw, out double value, out string prefix, out string suffix)
    {
        value = 0;
        prefix = "";
        suffix = "";
        if (string.IsNullOrWhiteSpace(raw)) return false;

        string trimmed = raw.Trim();
        int start = 0;
        if (trimmed[0] is '+' or '-' or '−')
        {
            if (trimmed[0] == '+')
            {
                prefix = "+";
                start = 1;
            }
            else if (trimmed[0] == '−')
            {
                trimmed = "-" + trimmed[1..];
            }
        }

        int end = trimmed.Length;
        while (end > start && !char.IsDigit(trimmed[end - 1]))
        {
            end--;
        }

        if (end <= start) return false;
        suffix = trimmed[end..];
        string numPart = trimmed[start..end];
        return double.TryParse(numPart, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    private static int CountDecimals(string raw)
    {
        int dot = raw.IndexOf('.');
        if (dot < 0) return 0;
        int count = 0;
        for (int i = dot + 1; i < raw.Length && char.IsDigit(raw[i]); i++)
        {
            count++;
        }
        return count;
    }
}

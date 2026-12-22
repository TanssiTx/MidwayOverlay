namespace MidwayOverlay.Models;

/// <summary>游戏内迷乱奇境商店货架识别到的槽位类型。</summary>
public enum ShelfOfferSlotKind
{
    PrimaryTree = 0,
    Component = 1,
    ExtraRecipe = 2,
    SpecialOffer = 3,
    EnchantmentScroll = 4,
}

/// <summary>商品孔位上识别到的最高非邪异强化品级颜色。</summary>
public enum DetectedAffixRarity
{
    None = 0,
    Common = 1,
    Uncommon = 2,
    Rare = 3,
    Legendary = 4,
}

/// <summary>单张商店扫描结果中识别到的一件商品或附魔卷轴。</summary>
public sealed record DetectedShelfItem(
    string Key,
    ShelfOfferSlotKind SlotKind,
    int? QuotedPrice,
    bool IsSoldOrOwned,
    bool IsCantAfford,
    DetectedAffixRarity AffixRarity,
    bool HasEldritchAffix,
    int ColumnIndex,
    float Confidence)
{
    public string FormatAffixHint()
    {
        string rarityText = AffixRarity switch
        {
            DetectedAffixRarity.Legendary => "传说强化",
            DetectedAffixRarity.Rare => "稀有强化",
            DetectedAffixRarity.Uncommon => "罕见强化",
            DetectedAffixRarity.Common => "普通强化",
            _ => "",
        };
        if (rarityText.Length > 0 && HasEldritchAffix) return rarityText + " · 邪异";
        if (rarityText.Length > 0) return rarityText;
        return HasEldritchAffix ? "含邪异强化" : "";
    }
}

/// <summary>单帧迷乱奇境商店面板的完整结构化识别结果。</summary>
public sealed record ShopShelfScanResult(
    bool IsShopOpen,
    IReadOnlyList<DetectedShelfItem> Items,
    int? RerollCost,
    bool HasFreeReroll,
    bool IsOccludedByDrawer,
    string SummaryMessage)
{
    public static ShopShelfScanResult ShopClosed { get; } =
        new(false, [], null, false, false, "未检测到游戏内迷乱奇境商店界面。");

    public static ShopShelfScanResult Occluded { get; } =
        new(false, [], null, false, true, "主窗口正遮挡游戏商店面板，移至侧边或收起后自动读架。");
}

/// <summary>桌面屏幕像素坐标系中的窗口矩形（用于检测工具箱对游戏商店的遮挡面积）。</summary>
public readonly record struct ShelfScreenRect(int X, int Y, int Width, int Height);

/// <summary>货架自动识别状态迁移结果，供主视图模型同步在售商品、跨回合重置与跳过冷宫记账。</summary>
public sealed record ShopShelfTransition(
    bool ShopOpen,
    ShopShelfScanResult ScanResult,
    bool CommitShelf,
    bool IsPaidReroll,
    bool IsRoundReset,
    int? DetectedActIndex,
    int? InferredPaidRerollCount,
    IReadOnlyList<DetectedShelfItem> SkippedPrimaryItems,
    string StatusText,
    bool AutoTriggered);

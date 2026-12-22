namespace MidwayOverlay.Models;

public sealed record OverlayDataPack(
    int SchemaVersion,
    string PackKind,
    string SourceBuildId,
    IReadOnlyList<HeroPoolProfile> Heroes,
    IReadOnlyList<EquipmentEntry> Equipment,
    IReadOnlyList<BonusRoundEntry> BonusRounds,
    IReadOnlyList<BossEntry> Bosses,
    IReadOnlyList<RoundSlotEntry> RoundTimeline,
    IReadOnlyList<NpcDealEntry> NpcDeals,
    IReadOnlyDictionary<string, string> WebpAssets,
    string? HeroStatsBuildId = null,
    IReadOnlyList<WebAffixEntry>? WebAffixes = null,
    string DataRevision = "",
    string PublishedAt = "",
    IReadOnlyDictionary<string, AssetSourceEntry>? AssetManifest = null,
    IReadOnlyDictionary<string, string>? SvgAssets = null,
    ActivityDefinitions? ActivityDefinitions = null,
    IReadOnlyList<SouvenirGuideEntry>? Souvenirs = null,
    BlessingsTreeData? BlessingsTree = null,
    IReadOnlyList<AchievementEntry>? Achievements = null,
    MechanicsGuideData? Mechanics = null,
    IReadOnlyDictionary<string, MapGuideEntry>? Maps = null,
    IReadOnlyDictionary<string, EnemyUnitEntry>? EnemyUnits = null,
    IReadOnlyList<StageGuideEntry>? Stages = null,
    IReadOnlyList<StageMechanicsCard>? StageMechanicsCards = null,
    IReadOnlyList<RichBossEntry>? AllBosses = null,
    IReadOnlyList<RichBonusRoundEntry>? AllBonusRounds = null,
    IntermissionGuideData? Intermission = null,
    IReadOnlyList<GameUpdateEntry>? GameUpdates = null)
{
    public const int CurrentSchemaVersion = 2;
    public bool UsesLocalArt => PackKind == "full-local-art" || (WebpAssets.Count == 0 && (AssetManifest?.Count ?? 0) > 0);
}

public sealed record HeroBaseStats(
    double Str,
    double StrGain,
    double Agi,
    double AgiGain,
    double Int,
    double IntGain,
    double Hp,
    double Mp,
    double HpRegen,
    double MpRegen,
    double AttackMin,
    double AttackMax,
    double AttackSpeed,
    double AttackTime,
    double Range,
    double Armor,
    double? MagicResistance,
    double Move,
    string Primary,
    string AttackType);

public sealed record RawEquipStat(
    string Key,
    string Label,
    string Prefix,
    string Value,
    bool IsPct,
    bool ScaleStat,
    bool ScaleActive);

public sealed record RawEquipValue(
    string Value,
    bool ScaleStat,
    bool ScaleActive);

public sealed record WebAffixEntry(
    string Id,
    string Category,
    string Name,
    string? Hero,
    string? Target,
    string Description,
    string IconKey,
    string SearchKey,
    IReadOnlyList<IReadOnlyList<string>> Attrs,
    IReadOnlyList<string>? ActivityKeys = null,
    int? RequiredAscension = null,
    string? RefSouvenirId = null,
    bool DropDisabled = false);

public sealed record HeroPoolProfile(
    string Name,
    string InternalName,
    string Slug,
    string IconKey,
    string PrimaryAttr,
    string AttackType,
    string UnlockLabel,
    string SearchKey,
    IReadOnlyList<string> ShopItems,
    IReadOnlyList<string> Antiques,
    IReadOnlyList<CraftableAntiqueRef> ExtraAntiques,
    IReadOnlyList<string>? LtoAntiques = null,
    bool RequiresChapter2 = false,
    HeroBaseStats? BaseStats = null,
    IReadOnlyList<string>? SouvenirPool = null,
    IReadOnlyList<string>? FlexSouvenirPool = null,
    int UnlockCogs = 0,
    IReadOnlyList<HeroBaseAbilityEntry>? BaseAbilities = null);

public sealed record CraftableAntiqueRef(
    string Key,
    string ViaLabel,
    IReadOnlyList<string> ParentKeys);

public sealed record EquipmentEntry(
    string Key,
    string Name,
    string EnglishName,
    string IconKey,
    string Kind,
    int Cost,
    string Behavior,
    bool IsLto,
    bool IsEquippable,
    bool IsAntique,
    string SearchKey,
    IReadOnlyList<StatEntry> Stats,
    IReadOnlyList<AbilitySection> Abilities,
    IReadOnlyList<string> Notes,
    RecipeSpec? Recipe,
    IReadOnlyList<string> BuildsInto,
    IReadOnlyList<RawEquipStat>? RawStats = null,
    IReadOnlyDictionary<string, RawEquipValue>? RawValues = null,
    string? AntiqueAvailability = null,
    string? VariantSubtitle = null)
{
    public bool UsesReferencePrice() => AntiqueAvailability is "disabled" or "unconfirmed";
    public string? AvailabilityLabel() => AntiqueAvailability switch
    {
        "recipe" => "有有效配方",
        "disabled" => "已停用",
        "unconfirmed" => "未发现常规获取途径",
        _ => null
    };
    public string FormatCost() => UsesReferencePrice() ? $"配置标价 {Cost:N0} 金" : $"{Cost:N0} 金";
}

public sealed record StatEntry(
    string Label,
    string DisplayValue);

public sealed record AbilitySection(
    string Heading,
    string Kind,
    string Body,
    string Cooldown,
    string ManaCost,
    string? TemplateBody = null);

public sealed record RecipeSpec(
    int ScrollCost,
    IReadOnlyList<string> Components,
    IReadOnlyList<IReadOnlyList<string>>? AlternativeRoutes = null);

public sealed record BonusRoundEntry(
    string Key,
    string Name,
    string RoundName,
    int Act,
    int DurationSeconds,
    int FirstPlaceGold,
    string Objective,
    string PinSummary,
    IReadOnlyList<MetricPair> Metrics,
    IReadOnlyList<string> Rules,
    IReadOnlyList<BonusSkillEntry> Skills,
    IReadOnlyList<string>? HudBullets = null);

public sealed record MetricPair(
    string Label,
    string Value);

public sealed record BonusSkillEntry(
    string Name,
    string Cooldown,
    string Description,
    string IconKey);

public sealed record BossEntry(
    string Key,
    string Name,
    string BossName,
    string IconKey,
    int Act,
    string RoundName,
    string Faction,
    int CogsReward,
    string UnlockNote,
    IReadOnlyList<string> Mechanics);

public sealed record RoundSlotEntry(
    int Round,
    string Label,
    string Name,
    int Act,
    string Kind,
    bool HasVipWindow,
    bool HasShrine,
    string Summary);

public sealed record NpcDealEntry(
    string Key,
    string Name,
    string WindowText,
    string Benefit,
    string Penalty,
    string IconKey = "",
    string BenefitLabel = "收益",
    string PenaltyLabel = "代价",
    string Category = "npc");

public sealed record GameLiveSnapshot(
    bool IsConnected,
    string? HeroInternalName,
    string? HeroDisplayName,
    int? CurrentGold,
    IReadOnlyList<string> OwnedItemKeys,
    int GameTimeSeconds)
{
    /// <summary>本次推送是否提供了可识别的物品栏。有效的空背包仍是一次同步。</summary>
    public bool HasInventoryData { get; init; } = IsConnected;
    public IReadOnlyList<LiveInventorySlot>? InventorySlots { get; init; }
    public bool HasGameTime { get; init; } = IsConnected;
    public ulong? MatchId { get; init; }
    public int? PlayerSlot { get; init; }
    public int? HeroId { get; init; }
    public bool? IsLocalParticipant { get; init; }
    internal bool IsSpectatorView { get; init; }
    internal bool IsMenu { get; init; }
    public string? GameState { get; init; }
    public string? CustomGameName { get; init; }
    public bool HasMidwayEvidence { get; init; }
    // 客户端也可能给出无法识别的显示文本。它既不能证明是活动局，也不能排除活动局。
    internal static bool HasReadableActivityName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 100 &&
        name.All(c => char.IsLetterOrDigit(c) || " _-./".Contains(c));
    internal bool NamesOtherActivity => !HasMidwayEvidence && HasReadableActivityName(CustomGameName);
    public bool? HasScepter { get; init; }
    public bool? HasShard { get; init; }

    public static GameLiveSnapshot Disconnected { get; } = new(false, null, null, null, [], 0);
}

public enum OverlayAnchorSide
{
    LegacyShop = 0, // 读取旧偏好时映射为 Manual。
    TopLeft = 1,
    Manual = 2,
}

public sealed record PinnedHudGroupPrefs(IReadOnlyList<string> EquipmentKeys, string? BonusKey, int? X, int? Y);

public sealed record UserOverlayPrefs(
    string? SelectedHeroName,
    OverlayAnchorSide AnchorSide,
    bool IsClickThroughLocked,
    IReadOnlyList<string> CraftedAntiqueKeys,
    IReadOnlyList<string> PinnedEquipmentKeys,
    string? PinnedBonusRoundKey,
    int? PinnedHudX,
    int? PinnedHudY,
    OverlayShortcuts? Shortcuts = null,
    OverlayStyleSettings? Style = null,
    OverlayWindowSizes? WindowSizes = null,
    bool AutoLookupReports = false,
    bool IsWideMode = false,
    bool IsTopmost = true,
    IReadOnlyList<PinnedHudGroupPrefs>? HudGroups = null,
    bool AutoCaptureGameCache = false,
    int PrefsVersion = 0, bool VerifyReplaySettlement = false, bool NormalWindow = false, bool AutoCollectPostGame = false,
    IReadOnlyList<string>? CompletedAchievementKeys = null,
    IReadOnlyDictionary<string, int>? BlessingTrackDepths = null,
    bool GuideAutoSync = true,
    bool AutoScanShopShelf = true)
{
    public const int CurrentVersion = 2;

    public static UserOverlayPrefs Default { get; } = new(
        null,
        OverlayAnchorSide.Manual,
        true,
        [],
        [],
        null,
        null,
        null,
        OverlayShortcuts.Default,
        OverlayStyleSettings.Default,
        OverlayWindowSizes.Default,
        PrefsVersion: CurrentVersion);
}

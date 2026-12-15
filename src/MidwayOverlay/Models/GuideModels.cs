namespace MidwayOverlay.Models;

public sealed record AssetSourceEntry(
    string VpkPath,
    int Width,
    int Height,
    string Format,
    string WebHash);

public sealed record GuideLatestManifest(
    int SchemaVersion,
    string DataRevision,
    string ClientBuildId,
    string PublishedAt,
    string BundlePath,
    string Sha256,
    long Bytes);

public sealed record GuideActivePointer(
    int SchemaVersion,
    string DataRevision,
    string ClientBuildId,
    string PublishedAt,
    string File,
    string Sha256);

public sealed record HeroAbilityParamEntry(
    string Label,
    IReadOnlyList<string> Values,
    bool Pct,
    string Change,
    IReadOnlyList<string> BaseValues);

public sealed record HeroBaseAbilityEntry(
    string Key,
    string Name,
    string IconKey,
    string Role,
    string Behavior,
    string DamageType,
    string Charges,
    int Levels,
    IReadOnlyList<string> Cd,
    IReadOnlyList<string> BaseCd,
    bool CdChanged,
    IReadOnlyList<string> Mana,
    IReadOnlyList<string> BaseMana,
    bool ManaChanged,
    bool IsNew,
    bool Changed,
    string? Lv1Souvenir,
    string Description,
    IReadOnlyList<string> Notes,
    IReadOnlyList<HeroAbilityParamEntry> Params);

public sealed record SouvenirGuideEntry(
    string Id,
    string ClientKey,
    string Name,
    string EnglishName,
    string IconKey,
    string? Hero,
    IReadOnlyList<string> MainHeroes,
    IReadOnlyList<string> FlexHeroes,
    string Description,
    IReadOnlyList<IReadOnlyList<string>> Attrs,
    IReadOnlyList<string> LinkedAffixIds,
    string SearchKey);

public sealed record BlessingNodeEntry(
    string Key,
    string ItemId,
    int Seq,
    string Name,
    string ShortName,
    string Description,
    int Cost,
    double Size,
    int Col,
    string IconKey,
    IReadOnlyList<IReadOnlyList<string>> Attrs,
    string SearchKey,
    double? Value = null);

public sealed record BlessingTrackEntry(
    string Id,
    string Name,
    int TotalCost,
    IReadOnlyList<BlessingNodeEntry> Nodes);

public sealed record BlessingsTreeData(
    int BaseLevelCost,
    int CostPerLevel,
    int TotalCost,
    IReadOnlyList<BlessingTrackEntry> Tracks);

public sealed record AchievementEntry(
    string Key,
    int Id,
    string Desc,
    string Group,
    int Target,
    int? Ascension,
    int? ConfigMinAscension,
    bool Chapter2,
    IReadOnlyList<string> ReqItems,
    string DifficultyLabel,
    string CalibrationNote,
    string SearchKey);

public sealed record RarityTierEntry(string Key, string Name, int MinLevel, int MaxLevel);

public sealed record SocketToolSectionEntry(string Heading, string Body);

public sealed record SocketToolEntry(
    string Key,
    string Name,
    string IconKey,
    IReadOnlyList<SocketToolSectionEntry> Sections);

public sealed record EventNpcInfoEntry(
    string Key,
    string Name,
    string Role,
    string Action,
    string Description,
    string DescriptionNote);

public sealed record AscensionTierEntry(
    int Level,
    string Name,
    string BadgeLabel,
    string Description,
    string DescriptionNote);

public sealed record EliteModifierEntry(
    string Key,
    string Name,
    string EnglishName,
    int MinAscension,
    string DifficultyBadge,
    string Scope,
    string Summary,
    IReadOnlyList<MetricPair> Params,
    string SearchKey);

public sealed record MechanicsGuideData(
    int CogsBonusPctPerDifficulty,
    IReadOnlyList<RarityTierEntry> Rarities,
    IReadOnlyList<SocketToolEntry> SocketTools,
    IReadOnlyList<EventNpcInfoEntry> EventNpcs,
    IReadOnlyList<AscensionTierEntry> Ascensions,
    IReadOnlyList<EliteModifierEntry> Elites);

public sealed record MapGuideEntry(string Key, string Name, string Theme, string IconKey);

public sealed record EnemyAbilityParamEntry(string Label, string Value, bool Scales);

public sealed record EnemyAbilityEntry(
    string Key,
    string Name,
    string IconKey,
    string DamageType,
    string DamageScope,
    string Cooldown,
    bool CooldownScales,
    string Description,
    IReadOnlyList<EnemyAbilityParamEntry> Params);

public sealed record EnemyUnitEntry(
    string Key,
    string Name,
    int Hp,
    int DmgMin,
    int DmgMax,
    double Armor,
    int MagicResist,
    int Ms,
    bool IsHero,
    bool IsBoss,
    bool CcImmune,
    string Role,
    IReadOnlyList<EnemyAbilityEntry> Abilities,
    string SearchKey);

public sealed record StageHoldoutData(
    int AliveTarget,
    IReadOnlyList<int> HeavySpawnTimes,
    int AirlockFloodTrash,
    int AirlockFloodGroups);

public sealed record StageMapRef(string MapKey, string Mode);

public sealed record StageGuideEntry(
    string Key,
    string Name,
    int Round,
    string RoundName,
    int Act,
    string Faction,
    int Duration,
    int RequiredAscension,
    string RequiredAscensionLabel,
    int GoldPool,
    int XpPool,
    int EliteHealthFloor,
    int CrateChickenGold,
    bool Archived,
    string Mechanics,
    int ArenaWaves,
    int LinearWaves,
    StageHoldoutData? Holdout,
    IReadOnlyList<StageMapRef> Maps,
    IReadOnlyList<string> FeaturedUnits,
    string SearchKey);

public sealed record StageMechanicsCard(
    string Title,
    string Badge,
    string IconKey,
    IReadOnlyList<string> Pills,
    IReadOnlyList<string> Bullets);

public sealed record BossEntryRouteStep(string Title, string Text);

public sealed record BossEntryRoute(string Badge, string Note, IReadOnlyList<BossEntryRouteStep> Steps);

public sealed record BossMorphGroup(string DamageType, IReadOnlyList<string> AbilityNames);

public sealed record BossMinionRef(string UnitKey, string UnitName, int Count, string Note);

public sealed record RichBossEntry(
    string Key,
    string Name,
    string BossName,
    string UnitKey,
    string IconKey,
    int Act,
    int Round,
    string RoundName,
    string Faction,
    int Duration,
    int GoldPool,
    int XpPool,
    int BossCount,
    bool EliteBoss,
    int EliteHealthPct,
    int CogsReward,
    int MinAscension,
    bool ContinuesPrev,
    bool Archived,
    string MapKey,
    string UnlockNote,
    IReadOnlyList<string> Mechanics,
    BossEntryRoute? EntryRoute,
    int? SkillPhaseNumber,
    IReadOnlyList<EnemyAbilityEntry> PhaseChangedSkills,
    IReadOnlyList<EnemyAbilityEntry> PhaseSharedSkills,
    IReadOnlyList<BossMorphGroup> MorphGroups,
    IReadOnlyList<BossMinionRef> Minions,
    string SearchKey);

public sealed record RichBonusRoundEntry(
    string Key,
    string Name,
    string RoundName,
    int Act,
    int DurationSeconds,
    int SetupDurationSeconds,
    int FirstPlaceGold,
    string Objective,
    string PinSummary,
    string IconKey,
    string MapKey,
    bool Archived,
    IReadOnlyList<MetricPair> Metrics,
    IReadOnlyList<string> Rules,
    IReadOnlyList<BonusSkillEntry> Skills,
    IReadOnlyList<string> HudBullets,
    string SearchKey);

public sealed record OptionalObjectiveTypeEntry(
    string Key,
    string Name,
    string IconKey,
    bool AllowLinear,
    string Description);

public sealed record OptionalObjectivesData(
    int SpawnDelay,
    string RoundWindowsText,
    string GoldFormula,
    IReadOnlyList<OptionalObjectiveTypeEntry> Types);

public sealed record RewardRuleCardEntry(
    string Title,
    IReadOnlyList<MetricPair> Rows,
    string Callout);

public sealed record NpcOptionEntry(string Title, string Description);

public sealed record AirlockNpcEntry(
    string Key,
    string Name,
    string IconKey,
    string Category,
    string CategoryLabel,
    string Role,
    string RoundsText,
    int SpawnChance,
    int MinAscension,
    string MinAscensionLabel,
    bool ReturnVisit,
    int ReturnDelay,
    string Note,
    IReadOnlyList<NpcOptionEntry> Options,
    string SearchKey);

public sealed record VipNpcEntry(
    string Key,
    string Name,
    string IconKey,
    string Tagline,
    IReadOnlyList<NpcOptionEntry> Options,
    string SearchKey);

public sealed record ScheduleEncounterLink(string Name, string TargetView);

public sealed record RoundScheduleRow(
    int Round,
    string Name,
    int Act,
    string Kind,
    int GoldPool,
    int XpPool,
    int FirstPlaceGold,
    int ShopMaxCost,
    int MaxAffixLevel,
    bool Shrine,
    bool ScrollVendor,
    bool OptionalObjective,
    IReadOnlyList<string> FixedNpcs,
    IReadOnlyList<string> ScheduledNpcs,
    IReadOnlyList<ScheduleEncounterLink> Encounters);

public sealed record IntermissionGuideData(
    string AirlockTimerSummary,
    OptionalObjectivesData OptionalObjectives,
    IReadOnlyList<RewardRuleCardEntry> RewardRuleCards,
    IReadOnlyList<AirlockNpcEntry> AirlockNpcs,
    IReadOnlyList<VipNpcEntry> VipNpcs,
    IReadOnlyList<RoundScheduleRow> RoundSchedule);

public sealed record GameUpdateHeroCard(string Name, string IconKey, string Info);

public sealed record GameUpdateTotalDelta(string Label, string Before, string After);

public sealed record GameUpdateChangeItem(
    string Kind,
    string Label,
    string? Before,
    string? After,
    string? Text,
    IReadOnlyList<string> Terms);

public sealed record GameUpdateObjectEntry(
    string Name,
    string Owner,
    string IconKey,
    bool BossDetails,
    IReadOnlyList<GameUpdateChangeItem> Changes);

public sealed record GameUpdateSectionEntry(
    string Id,
    string Title,
    string IntroAdded,
    string IntroChanged,
    string IntroRemoved,
    IReadOnlyList<GameUpdateObjectEntry> Objects);

public sealed record GameUpdateEntry(
    string Date,
    string Build,
    string Title,
    string Intro,
    string Source,
    string Comparison,
    string AffixSummary,
    IReadOnlyList<GameUpdateHeroCard> Heroes,
    IReadOnlyList<GameUpdateTotalDelta> Totals,
    IReadOnlyList<GameUpdateSectionEntry> Sections);

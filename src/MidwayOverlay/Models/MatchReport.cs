namespace MidwayOverlay.Models;

public enum ReportCoverage { Basic, Detailed }
public enum ReportSource { OpenDota, SavedJson, Replay, Metadata }

/// <summary>只保存游戏事实，不保存昵称、账号、聊天或登录凭据。空值表示来源未提供。</summary>
public sealed record MatchReport
{
    public ulong MatchId { get; init; }
    public string? PublicationId { get; init; }
    public int? PublicationPlayerSlot { get; init; }
    public ReportCoverage Coverage { get; init; }
    public ReportSource Source { get; init; }
    public Guid? CaptureRunId { get; init; }
    public bool IsConfirmedMidway { get; init; }
    public DateTimeOffset RetrievedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedAt { get; init; }
    public bool? Won { get; init; }
    public int? DurationSeconds { get; init; }
    public int? AscensionLevel { get; init; }
    public int? MetadataVersion { get; init; }
    public int? EventId { get; init; }
    public int? ProviderPatch { get; init; }
    public int? ReplayBuild { get; init; }
    public int ParserVersion { get; init; } = 1;
    public string? CatalogBuildAtImport { get; init; }
    public int NormalizerVersion { get; init; } = 1;
    public string DetailNotice { get; init; } = "";
    public MatchPlayer[] Players { get; init; } = [];
    public MatchRound[] Rounds { get; init; } = [];
    public MatchAccolade[] Accolades { get; init; } = [];
    // 活动表可按新版字典重新解释，不需要缓存含玩家身份的整个公开响应。
    public byte[]? ActivityTable { get; init; }
}

public sealed record MatchPlayer
{
    public int Slot { get; init; }
    public int HeroId { get; init; }
    public int? Level { get; init; }
    public long? HeroDamage { get; init; }
    public long? UnitDamage { get; init; }
    public long? TotalDamage => HeroDamage + UnitDamage;
    public int? CreepKills { get; init; }
    public int? CaptainKills { get; init; }
    public int? EliteKills { get; init; }
    public int? EnemyKills => CreepKills + CaptainKills + EliteKills;
    public long? BossDamage { get; init; }
    public long? Healing { get; init; }
    public long? DamageTaken { get; init; }
    public int? Deaths { get; init; }
    public int? Cogs { get; init; }
    public int? BlessingPoints { get; init; }
    public bool? HasScepter { get; init; }
    public bool? HasShard { get; init; }
    public MatchItem[] Items { get; init; } = [];
    public MatchAbility[] Abilities { get; init; } = [];
    public MatchStatSource[] DamageSources { get; init; } = [];
    public MatchStatSource[] HealingSources { get; init; } = [];
    public MatchStatSource[] BossSources { get; init; } = [];
}

public sealed record MatchItem
{
    public int RecordIndex { get; init; }
    public string Key { get; init; } = "";
    public int? ItemId { get; init; }
    public int? Level { get; init; }
    public int Slot { get; init; }
    public bool IsSouvenir { get; init; }
    public MatchAffix[]? Affixes { get; init; }
}

public sealed record MatchAffix(int RecordIndex, string Key, int? Level, int? BonusPct,
    string? EldritchKey = null, int? PhysicalSocketIndex = null);
public sealed record MatchAbility(string Key, int? Level);
public sealed record MatchStatSource(string UnitKey, string AbilityKey, bool? IsHero, long Value);
public sealed record MatchAccolade(int PlayerSlot, string Key);
public sealed record MatchRound
{
    public int Number { get; init; }
    public string EncounterKey { get; init; } = "";
    public int? Stars { get; init; }
    public int? MaxStars { get; init; }
    public long? TeamGold { get; init; }
    public Dictionary<int,long> PlayerGold { get; init; } = [];
    public int? Objective { get; init; }
    public int? ObjectiveResult { get; init; }
    public string? NpcKey { get; init; }
    public MatchReward[] Rewards { get; init; } = [];
}
public sealed record MatchReward(int PlayerSlot, string Option, long? Gold, string? ItemKey, string? AugmentKey)
{
    public MatchAbility[] ItemRewards { get; init; } = [];
    public MatchAbility[] AugmentRewards { get; init; } = [];
}

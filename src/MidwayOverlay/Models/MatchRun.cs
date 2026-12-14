namespace MidwayOverlay.Models;

public enum RunPhase { Recording, Interrupted, Ended, Reference }

public sealed record MatchRun
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public ulong? MatchId { get; init; }
    public DateTimeOffset StartedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.UtcNow;
    public RunPhase Phase { get; init; }
    public int? LocalPlayerSlot { get; init; }
    public int? LocalHeroId { get; init; }
    public string? HeroKey { get; init; }
    public BuildPlan? ReferencePlan { get; init; }
    public RunObservation[] Timeline { get; init; } = [];
    public MatchReport? Report { get; init; }
    public string Notice { get; init; } = "";
    public bool CheckedOnInterruption { get; init; }
    public bool CheckedOnEnd { get; init; }
    public Guid? CaptureRunId { get; init; }
}

// 保留物理栏位，不以同名物品相互覆盖；一次快照最多对应一个已观察到的背包。
public sealed record LiveInventorySlot(string Slot, string Key);
public sealed record RunObservation(DateTimeOffset ObservedAt, int? GameTimeSeconds, string Kind,
    LiveInventorySlot[]? Inventory = null, string? HeroKey = null, bool? HasScepter = null, bool? HasShard = null,
    BuildPlan? ReferencePlan = null);

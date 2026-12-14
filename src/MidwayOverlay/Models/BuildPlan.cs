using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MidwayOverlay.Models;

public enum BuildGoalKind { Equipment, Souvenir, Affix, Upgrade }

/// <summary>Keys 中任一目标均可满足本行；CarrierKey 约束实际载体，不是强化的作用对象。</summary>
public sealed record BuildGoal(BuildGoalKind Kind, ImmutableArray<string> Keys,
    int Quantity = 1, int MinLevel = 1, string? CarrierKey = null);

public sealed record BuildSocketEntry(string AffixId, int Tier);

public sealed record BuildSlotConfig(string ItemKey, int MaxSockets, ImmutableArray<BuildSocketEntry?> Sockets);

public sealed record BuildLoadout(int Level, ImmutableArray<BuildSlotConfig?> Slots,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<string>? SouvenirIds = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TreeMode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TreeDepths = null)
{
    public const int MaxSouvenirs = 12;
    internal bool ValidExtras() =>
        (SouvenirIds is not { } ids || !ids.IsDefault && ids.Length <= MaxSouvenirs &&
            ids.All(id => !string.IsNullOrWhiteSpace(id)) && ids.Distinct().Count() == ids.Length) &&
        (TreeMode switch
        {
            null or "full" => TreeDepths is null,
            "custom" => TreeDepths is { Length: 8 } && TreeDepths.All(d => d is >= '0' and <= '8'),
            _ => false
        });
}

public sealed record BuildPlan(string Id, int Revision, string Name, string? HeroKey,
    ImmutableArray<BuildGoal> Goals, BuildLoadout? Loadout = null, BuildReportOrigin? Origin = null,string? CatalogRevision=null);

public sealed record BuildReportOrigin(int PlayerSlot, JsonElement Settlement,string? PublicationId=null);
internal sealed record BuildPackage(string Format, BuildPlan Plan);

public sealed record BuildLibraryState(int Version, ImmutableArray<BuildPlan> Plans,
    BuildPlan? Reference, ulong? MatchId, Dictionary<int, int> ManualCounts);

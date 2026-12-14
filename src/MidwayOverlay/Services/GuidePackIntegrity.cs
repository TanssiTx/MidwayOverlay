using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

internal static class GuidePackIntegrity
{
    internal static bool Verify(OverlayDataPack pack, ActivityCatalog? activity = null)
    {
        if (pack.SchemaVersion != OverlayDataPack.CurrentSchemaVersion) return false;
        if (pack.PackKind is not ("full" or "full-local-art")) return false;
        if (string.IsNullOrWhiteSpace(pack.SourceBuildId) || !ulong.TryParse(pack.SourceBuildId, out _)) return false;
        if (pack.SourceBuildId != pack.HeroStatsBuildId) return false;
        if (string.IsNullOrWhiteSpace(pack.DataRevision)) return false;
        if (pack.ActivityDefinitions is null || pack.ActivityDefinitions.Build != pack.SourceBuildId) return false;
        if (activity is not null && activity.Build != pack.SourceBuildId) return false;
        if (pack.AssetManifest is null || pack.AssetManifest.Count == 0) return false;
        if (pack.Heroes.Count == 0 || pack.Equipment.Count == 0 || pack.BonusRounds.Count == 0 ||
            pack.Bosses.Count == 0 || pack.RoundTimeline.Count == 0) return false;
        if ((pack.Souvenirs?.Count ?? 0) == 0 || (pack.Achievements?.Count ?? 0) == 0 ||
            pack.BlessingsTree is null || pack.BlessingsTree.Tracks.Count == 0 ||
            pack.Mechanics is null || pack.Mechanics.Elites.Count == 0 ||
            (pack.Stages?.Count ?? 0) == 0 || (pack.EnemyUnits?.Count ?? 0) == 0 ||
            pack.Intermission is null || (pack.GameUpdates?.Count ?? 0) == 0)
            return false;

        var equipKeys = pack.Equipment.Select(e => e.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var eq in pack.Equipment)
        {
            if (eq.Recipe is { } r)
            {
                if (!r.Components.All(equipKeys.Contains)) return false;
                if (r.AlternativeRoutes is not null && r.AlternativeRoutes.Any(route => !route.All(equipKeys.Contains))) return false;
            }
            if (!eq.BuildsInto.All(equipKeys.Contains)) return false;
        }
        return true;
    }
}

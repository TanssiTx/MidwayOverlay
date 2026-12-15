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

        // 先校验会参与配装的四档数据，避免下载的残缺表替换可用图鉴。
        if (pack.WebAffixes is null) return false;
        foreach (var id in new[] { "is-1", "is-2", "is-3", "is-4", "is-5" })
        {
            var affix = pack.WebAffixes.FirstOrDefault(a => a.Id == id);
            if (affix is null) return false;
            for (int tier = 1; tier <= 4; tier++)
                if (!BuildWorkshopCalculator.TrySocketValue(affix, tier, out _)) return false;
        }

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

using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

/// <summary>赛后元数据不一定附带阵容。只补英雄编号，不调整槽位及其对应的战绩。</summary>
internal static class MetadataRoster
{
    private const int SourceHeroVersion = 2;

    // 旧版在没有名单时只给实况槽位写了本机英雄。独立采集文件不含本人身份，历史记录还可核对当时的槽位和英雄。
    internal static MatchPlayer[] RemoveLegacyHint(MatchPlayer[] players, int version, int? slot = null, int? hero = null)
    {
        if (version >= SourceHeroVersion || players.Length < 2 || players.Any(p => p.Level.HasValue)) return players;
        var known = players.Where(p => p.HeroId > 0).Take(2).ToArray();
        if (known is not [var hint] || (slot.HasValue && hint.Slot != slot) || (hero.HasValue && hint.HeroId != hero))
            return players;
        return players.Select(p => p.Slot == hint.Slot ? p with { HeroId = 0 } : p).ToArray();
    }

    internal static MatchReport Resolve(MatchReport report, ActivityCatalog catalog)
    {
        if (report.Coverage != ReportCoverage.Detailed || (report.Source != ReportSource.Metadata && report.ActivityTable is null))
            return report;
        if ((report.Source != ReportSource.Metadata || report.NormalizerVersion >= SourceHeroVersion) &&
            report.Players.All(p => p.HeroId > 0))
            return report;

        // 首领列表记录的是目标。伤害与治疗中只认同一槽位唯一的英雄本体，排除召唤物。
        MatchPlayer ResolvePlayer(MatchPlayer player)
        {
            if (player.HeroId != 0) return player;
            var units = player.DamageSources.Concat(player.HealingSources)
                .Where(s => s is { IsHero: true, UnitKey.Length: > 0 })
                .Select(s => s.UnitKey).Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
            return units is [var key] && catalog.HeroIdForKey(key) is { } id ? player with { HeroId = id } : player;
        }

        return report with
        {
            Players = report.Players.Select(ResolvePlayer).ToArray(),
            NormalizerVersion = Math.Max(report.NormalizerVersion, SourceHeroVersion)
        };
    }
}

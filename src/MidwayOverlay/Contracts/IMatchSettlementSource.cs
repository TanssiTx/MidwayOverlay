using MidwayOverlay.Models;

namespace MidwayOverlay.Contracts;

/// <summary>按比赛号获取公开战绩，或从玩家选择的本地文件读取同一份活动结算。</summary>
public interface IMatchSettlementSource
{
    Task<MatchReport> FetchAsync(ulong matchId, CancellationToken cancellationToken);
    Task<MatchReport> ImportAsync(Stream input, string fileName, CancellationToken cancellationToken);
}

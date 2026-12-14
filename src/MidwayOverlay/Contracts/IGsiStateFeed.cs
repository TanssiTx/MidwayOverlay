using MidwayOverlay.Models;

namespace MidwayOverlay.Contracts;

/// <summary>
/// 官方 Dota 2 Game State Integration（127.0.0.1 HTTP POST）状态源接口。
/// 仅作为渐进增强：自动切换英雄、同步当前金钱与高亮背包已有合成配件。
/// </summary>
public interface IGsiStateFeed : IAsyncDisposable
{
    GameLiveSnapshot CurrentSnapshot { get; }

    event EventHandler<GameLiveSnapshot>? SnapshotReceived;

    Task StartAsync(CancellationToken cancellationToken = default);
    Task StopAsync();
}

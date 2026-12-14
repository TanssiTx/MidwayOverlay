using MidwayOverlay.Contracts;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

/// <summary>
/// 未接入本地 GSI HTTP 监听时的默认空实现，同时允许测试代码推送模拟实时快照。
/// </summary>
public sealed class NoOpGsiStateFeed : IGsiStateFeed
{
    public GameLiveSnapshot CurrentSnapshot { get; private set; } = new(
        IsConnected: false,
        HeroInternalName: null,
        HeroDisplayName: null,
        CurrentGold: null,
        OwnedItemKeys: [],
        GameTimeSeconds: 0);

    public event EventHandler<GameLiveSnapshot>? SnapshotReceived;

    public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task StopAsync() => Task.CompletedTask;

    public void PushSnapshot(GameLiveSnapshot snapshot)
    {
        CurrentSnapshot = snapshot;
        SnapshotReceived?.Invoke(this, snapshot);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

using MidwayOverlay.Models;

namespace MidwayOverlay.Contracts;

/// <summary>
/// 提供图鉴、装备合成树、奖励关与 15 回合行程数据。
/// 桌面程序使用内置全量图鉴，无需联网。
/// </summary>
public interface IOverlayDataProvider
{
    OverlayDataPack LoadPack();
}

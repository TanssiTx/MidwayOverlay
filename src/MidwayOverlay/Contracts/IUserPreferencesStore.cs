using MidwayOverlay.Models;

namespace MidwayOverlay.Contracts;

/// <summary>
/// 持久化已打造古董勾选、钉住列表、上次选中英雄与窗口停靠偏好。
/// </summary>
public interface IUserPreferencesStore
{
    UserOverlayPrefs Load();
    void Save(UserOverlayPrefs prefs);
}

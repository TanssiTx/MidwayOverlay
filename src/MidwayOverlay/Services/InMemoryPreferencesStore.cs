using MidwayOverlay.Contracts;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

/// <summary>
/// 自检与隔离测试使用的内存偏好。
/// </summary>
public sealed class InMemoryPreferencesStore : IUserPreferencesStore
{
    private UserOverlayPrefs _prefs = UserOverlayPrefs.Default;

    public UserOverlayPrefs Load() => _prefs;

    public void Save(UserOverlayPrefs prefs) => _prefs = prefs;
}

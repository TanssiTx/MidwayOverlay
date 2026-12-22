using MidwayOverlay.Contracts;

namespace MidwayOverlay.Services;

/// <summary>Headless 测试与非 Windows 预览模式使用的空抓屏实现。</summary>
public sealed class NoOpScreenFrameSource : IScreenFrameSource
{
    public bool IsSupported => false;

    public bool TryGetGameClientBounds(out int x, out int y, out int width, out int height)
    {
        x = y = width = height = 0;
        return false;
    }

    public bool TryCaptureGameFrame(out BgraFrame frame, out string? failureReason)
    {
        frame = default;
        failureReason = "当前环境未启用桌面抓屏。";
        return false;
    }

    public void ReleaseBuffers()
    {
    }

    public void Dispose()
    {
    }
}

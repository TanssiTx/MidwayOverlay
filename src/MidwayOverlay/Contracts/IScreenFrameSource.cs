namespace MidwayOverlay.Contracts;

/// <summary>按顶向下（Top-Down）排列的 32 位 BGRA 帧缓冲区。</summary>
public readonly record struct BgraFrame(byte[] Buffer, int Width, int Height, int StrideBytes, long TimestampTicks);

/// <summary>
/// 仅在工具箱自身进程内执行只读桌面区域采样（严禁进程注入或读取游戏内存）。
/// 识别窗口结束后必须立即释放底层缓冲与句柄。
/// </summary>
public interface IScreenFrameSource : IDisposable
{
    bool IsSupported { get; }

    bool TryGetGameClientBounds(out int x, out int y, out int width, out int height)
    {
        x = y = width = height = 0;
        return false;
    }

    bool TryCaptureGameFrame(out BgraFrame frame, out string? failureReason);

    void ReleaseBuffers();
}

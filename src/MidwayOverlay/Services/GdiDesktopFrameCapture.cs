using System.Diagnostics;
using System.Runtime.InteropServices;
using MidwayOverlay.Contracts;

namespace MidwayOverlay.Services;

/// <summary>
/// 仅在工具箱自身进程内使用 Win32 GDI 对 Dota 2 无边框客户区做只读桌面采样。
/// 严禁调用 OpenProcess / ReadProcessMemory、DXGI Hook 或 SendInput；帧数据只留内存不落盘。
/// </summary>
public sealed unsafe partial class GdiDesktopFrameCapture : IScreenFrameSource
{
    private const uint Srccopy = 0x00CC0020;
    private const int TargetWorkWidth = 1920;
    private const int TargetWorkHeight = 1080;
    private const int MinGameWidth = 640;
    private const int MinGameHeight = 360;

    private readonly object _lock = new();
    private nint _memDc;
    private nint _dib;
    private nint _oldBitmap;
    private nint _bits;
    private int _dibWidth;
    private int _dibHeight;
    private byte[] _downsampledBuffer = [];
    private bool _disposed;

    public bool IsSupported => OperatingSystem.IsWindows();

    public bool TryGetGameClientBounds(out int x, out int y, out int width, out int height)
    {
        x = y = width = height = 0;
        if (!OperatingSystem.IsWindows())
            return false;

        lock (_lock)
        {
            if (_disposed)
                return false;

            return TryResolveClientBounds(out _, out x, out y, out width, out height, out _);
        }
    }

    public bool TryCaptureGameFrame(out BgraFrame frame, out string? failureReason)
    {
        frame = default;
        if (!OperatingSystem.IsWindows())
        {
            failureReason = "桌面抓屏仅支持 Windows。";
            return false;
        }

        lock (_lock)
        {
            if (_disposed)
            {
                failureReason = "抓屏服务已关闭。";
                return false;
            }

            if (!TryResolveClientBounds(out _, out int originX, out int originY, out int clientW, out int clientH, out failureReason))
                return false;

            if (!EnsureDibSurface(clientW, clientH, out failureReason))
                return false;

            nint screenDc = GetDC(0);
            if (screenDc == 0)
            {
                failureReason = "无法获取桌面显示设备上下文。";
                return false;
            }

            try
            {
                if (BitBlt(_memDc, 0, 0, clientW, clientH, screenDc, originX, originY, Srccopy) == 0)
                {
                    failureReason = $"桌面区域采样失败（Windows 错误 {Marshal.GetLastPInvokeError()}）。";
                    return false;
                }
            }
            finally
            {
                _ = ReleaseDC(0, screenDc);
            }

            int scale = Math.Max(1, Math.Min(clientW / TargetWorkWidth, clientH / TargetWorkHeight));
            int outW = clientW / scale;
            int outH = clientH / scale;
            if (outW <= 0 || outH <= 0)
            {
                failureReason = "桌面采样区域尺寸无效。";
                return false;
            }

            int outStride = outW * 4;
            int requiredBytes = outStride * outH;
            if (_downsampledBuffer.Length < requiredBytes)
                _downsampledBuffer = new byte[requiredBytes];

            int maxCenterBrightness = DownsampleAndMeasureCenter(
                (byte*)_bits, clientW, clientH, scale, outW, outH, _downsampledBuffer);

            if (maxCenterBrightness < 4)
            {
                failureReason = "抓屏画面为空，请确认 Dota 2 使用无边框窗口模式且未被最小化。";
                return false;
            }

            frame = new BgraFrame(_downsampledBuffer, outW, outH, outStride, Stopwatch.GetTimestamp());
            failureReason = null;
            return true;
        }
    }

    public void ReleaseBuffers()
    {
        lock (_lock)
        {
            ReleaseGdiResourcesLocked();
            _downsampledBuffer = [];
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            ReleaseGdiResourcesLocked();
            _downsampledBuffer = [];
        }
    }

    private bool EnsureDibSurface(int width, int height, out string? failureReason)
    {
        if (_memDc != 0 && _dib != 0 && _bits != 0 && _dibWidth == width && _dibHeight == height)
        {
            failureReason = null;
            return true;
        }

        ReleaseGdiResourcesLocked();

        nint screenDc = GetDC(0);
        if (screenDc == 0)
        {
            failureReason = "无法初始化抓屏兼容上下文。";
            return false;
        }

        try
        {
            _memDc = CreateCompatibleDC(screenDc);
            if (_memDc == 0)
            {
                failureReason = "无法创建内存兼容 DC。";
                return false;
            }

            BitmapInfoHeader bmi = new()
            {
                biSize = (uint)sizeof(BitmapInfoHeader),
                biWidth = width,
                biHeight = -height, // 顶向下 BGRA 布局，零翻转开销
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0,
            };

            _dib = CreateDIBSection(_memDc, ref bmi, 0, out _bits, 0, 0);
            if (_dib == 0 || _bits == 0)
            {
                ReleaseGdiResourcesLocked();
                failureReason = "无法分配桌面采样 DIB 位图。";
                return false;
            }

            _oldBitmap = SelectObject(_memDc, _dib);
            if (_oldBitmap == 0)
            {
                ReleaseGdiResourcesLocked();
                failureReason = "无法选入桌面采样 DIB 位图。";
                return false;
            }

            _dibWidth = width;
            _dibHeight = height;
            failureReason = null;
            return true;
        }
        finally
        {
            _ = ReleaseDC(0, screenDc);
        }
    }

    private void ReleaseGdiResourcesLocked()
    {
        if (_memDc != 0 && _oldBitmap != 0)
        {
            _ = SelectObject(_memDc, _oldBitmap);
            _oldBitmap = 0;
        }

        if (_dib != 0)
        {
            _ = DeleteObject(_dib);
            _dib = 0;
        }

        if (_memDc != 0)
        {
            _ = DeleteDC(_memDc);
            _memDc = 0;
        }

        _bits = 0;
        _dibWidth = 0;
        _dibHeight = 0;
    }

    private static int DownsampleAndMeasureCenter(
        byte* src,
        int srcW,
        int srcH,
        int scale,
        int outW,
        int outH,
        byte[] dst)
    {
        int srcStride = srcW * 4;
        int outStride = outW * 4;
        int centerMinX = (int)(outW * 0.15);
        int centerMaxX = (int)(outW * 0.85);
        int centerMinY = (int)(outH * 0.15);
        int centerMaxY = (int)(outH * 0.85);
        int maxBrightness = 0;

        fixed (byte* dstPtr = dst)
        {
            if (scale == 1)
            {
                for (int y = 0; y < outH; y++)
                {
                    byte* sRow = src + (long)y * srcStride;
                    byte* dRow = dstPtr + (long)y * outStride;
                    Buffer.MemoryCopy(sRow, dRow, outStride, outStride);
                    if (y >= centerMinY && y <= centerMaxY && (y & 1) == 0)
                    {
                        for (int x = centerMinX; x <= centerMaxX; x += 2)
                        {
                            int idx = x * 4;
                            int m = Math.Max(dRow[idx], Math.Max(dRow[idx + 1], dRow[idx + 2]));
                            if (m > maxBrightness) maxBrightness = m;
                        }
                    }
                }
                return maxBrightness;
            }

            int blockCount = scale * scale;
            for (int oy = 0; oy < outH; oy++)
            {
                int syBase = oy * scale;
                byte* dRow = dstPtr + (long)oy * outStride;
                bool inCenterY = oy >= centerMinY && oy <= centerMaxY;

                for (int ox = 0; ox < outW; ox++)
                {
                    int sxBase = ox * scale;
                    int sumB = 0, sumG = 0, sumR = 0;
                    for (int ky = 0; ky < scale; ky++)
                    {
                        byte* p = src + (long)(syBase + ky) * srcStride + sxBase * 4;
                        for (int kx = 0; kx < scale; kx++, p += 4)
                        {
                            sumB += p[0];
                            sumG += p[1];
                            sumR += p[2];
                        }
                    }

                    byte b = (byte)(sumB / blockCount);
                    byte g = (byte)(sumG / blockCount);
                    byte r = (byte)(sumR / blockCount);
                    int dIdx = ox * 4;
                    dRow[dIdx] = b;
                    dRow[dIdx + 1] = g;
                    dRow[dIdx + 2] = r;
                    dRow[dIdx + 3] = 255;

                    if (inCenterY && ox >= centerMinX && ox <= centerMaxX)
                    {
                        int m = Math.Max(b, Math.Max(g, r));
                        if (m > maxBrightness) maxBrightness = m;
                    }
                }
            }
        }

        return maxBrightness;
    }

    internal static bool IsForegroundEligible(nint dotaHwnd, nint foregroundHwnd, uint foregroundPid, uint currentPid) =>
        dotaHwnd != 0 &&
        foregroundHwnd != 0 &&
        (foregroundHwnd == dotaHwnd || (foregroundPid != 0 && foregroundPid == currentPid));

    private static bool TryResolveClientBounds(
        out nint hwnd,
        out int screenX,
        out int screenY,
        out int width,
        out int height,
        out string? failureReason)
    {
        screenX = screenY = width = height = 0;
        hwnd = FindDotaWindow();
        if (hwnd == 0)
        {
            failureReason = "未检测到运行中的 Dota 2 窗口。";
            return false;
        }

        if (IsIconic(hwnd) != 0)
        {
            failureReason = "Dota 2 窗口处于最小化状态，请切回无边框游戏窗口后重试。";
            return false;
        }

        nint foreground = GetForegroundWindow();
        uint foregroundPid = 0;
        if (foreground != 0 && foreground != hwnd)
            _ = GetWindowThreadProcessId(foreground, out foregroundPid);

        if (!IsForegroundEligible(hwnd, foreground, foregroundPid, (uint)Environment.ProcessId))
        {
            failureReason = "Dota 2 当前不在前台，已暂停桌面区域采样。";
            return false;
        }

        if (GetClientRect(hwnd, out var client) == 0 || client.Right <= client.Left || client.Bottom <= client.Top)
        {
            failureReason = "未能读取 Dota 2 客户区尺寸。";
            return false;
        }

        int clientW = client.Right - client.Left;
        int clientH = client.Bottom - client.Top;
        if (clientW < MinGameWidth || clientH < MinGameHeight)
        {
            failureReason = $"Dota 2 窗口尺寸过小（{clientW}×{clientH}），请先恢复正常游戏窗口。";
            return false;
        }

        Point origin = default;
        if (ClientToScreen(hwnd, ref origin) == 0)
        {
            failureReason = "未能定位 Dota 2 客户区的桌面屏幕坐标。";
            return false;
        }

        screenX = origin.X;
        screenY = origin.Y;
        width = clientW;
        height = clientH;
        failureReason = null;
        return true;
    }

    private static nint FindDotaWindow()
    {
        nint hwnd = 0;
        while ((hwnd = FindWindowExW(0, hwnd, "SDL_app", null)) != 0)
            if (IsDotaWindow(hwnd)) return hwnd;
        return 0;
    }

    private static bool IsDotaWindow(nint hwnd)
    {
        if (hwnd == 0) return false;
        char* buffer = stackalloc char[256];
        int count = GetClassNameW(hwnd, buffer, 256);
        if (!new ReadOnlySpan<char>(buffer, count).Equals("SDL_app", StringComparison.OrdinalIgnoreCase)) return false;
        count = GetWindowTextW(hwnd, buffer, 256);
        return new ReadOnlySpan<char>(buffer, count).Contains("Dota 2", StringComparison.OrdinalIgnoreCase);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowExW(nint parent, nint after, string className, string? windowName);
    [LibraryImport("user32.dll")] private static partial int GetClassNameW(nint hwnd, char* buffer, int size);
    [LibraryImport("user32.dll")] private static partial int GetWindowTextW(nint hwnd, char* buffer, int size);
    [LibraryImport("user32.dll")] private static partial int IsIconic(nint hwnd);
    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint hwnd, out uint lpdwProcessId);
    [LibraryImport("user32.dll")] private static partial int GetClientRect(nint hwnd, out Rect rect);
    [LibraryImport("user32.dll")] private static partial int ClientToScreen(nint hwnd, ref Point point);
    [LibraryImport("user32.dll")] private static partial nint GetDC(nint hwnd);
    [LibraryImport("user32.dll")] private static partial int ReleaseDC(nint hwnd, nint hdc);

    [LibraryImport("gdi32.dll")] private static partial nint CreateCompatibleDC(nint hdc);
    [LibraryImport("gdi32.dll")] private static partial nint CreateDIBSection(nint hdc, ref BitmapInfoHeader pbmi, uint usage, out nint ppvBits, nint hSection, uint offset);
    [LibraryImport("gdi32.dll")] private static partial nint SelectObject(nint hdc, nint h);
    [LibraryImport("gdi32.dll", SetLastError = true)] private static partial int BitBlt(nint hdcDest, int x, int y, int cx, int cy, nint hdcSrc, int x1, int y1, uint rop);
    [LibraryImport("gdi32.dll")] private static partial int DeleteObject(nint ho);
    [LibraryImport("gdi32.dll")] private static partial int DeleteDC(nint hdc);
}

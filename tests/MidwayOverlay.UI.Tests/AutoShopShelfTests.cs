using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.Services.ShopShelf;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.UI.Tests;

public sealed class AutoShopShelfTests
{
    private sealed class HybridTestIconCatalog : IIconCatalog
    {
        private readonly LocalIconCatalog? _local;
        private readonly Dictionary<string, WriteableBitmap> _fallbacks = new(StringComparer.Ordinal);
        private readonly object _gate = new();

        public HybridTestIconCatalog(OverlayDataPack pack)
        {
            string artDir = Path.Combine(FileUserPreferencesStore.AppDirectory, "GameArt");
            if (pack.AssetManifest is { Count: > 0 } && Directory.Exists(artDir))
            {
                try
                {
                    var art = new LocalGameArt(artDir, pack.SourceBuildId, pack.AssetManifest);
                    if (art.Restore() is { Available: > 0 } snapshot)
                    {
                        art.Activate(snapshot);
                        _local = new LocalIconCatalog(art);
                    }
                }
                catch
                {
                    _local = null;
                }
            }
        }

        public bool HasRestoredLocalArt => _local is not null;

        public int RealBitmapHits { get; private set; }

        public IImage? GetIcon(string? iconKey)
        {
            if (string.IsNullOrWhiteSpace(iconKey))
                return null;

            lock (_gate)
            {
                if (_local?.GetIcon(iconKey) is { } img && LocalIconCatalog.BitmapOf(img) is not null)
                {
                    RealBitmapHits++;
                    return img;
                }

                if (_fallbacks.TryGetValue(iconKey, out var cached))
                    return cached;

                var created = CreateDeterministicIconBitmap(iconKey);
                _fallbacks[iconKey] = created;
                return created;
            }
        }

        private static WriteableBitmap CreateDeterministicIconBitmap(string key)
        {
            const int w = 88;
            const int h = 64;
            var wb = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormats.Bgra8888, AlphaFormat.Unpremul);
            uint hash = 2166136261u;
            foreach (char c in key)
            {
                hash ^= c;
                hash *= 16777619u;
            }

            // 每个图标按哈希生成多象限斜纹与强差异 RGB 配色，确保同源 ZNCC 接近 1.0 且跨物品区分度高。
            Span<byte> palette =
            [
                (byte)(60 + (hash & 0x7F)),
                (byte)(60 + ((hash >> 7) & 0x7F)),
                (byte)(60 + ((hash >> 14) & 0x7F)),
                (byte)(50 + ((hash >> 21) & 0x9F)),
                (byte)(50 + ((hash >> 3) & 0x9F)),
                (byte)(50 + ((hash >> 11) & 0x9F)),
                (byte)(70 + ((hash >> 17) & 0x7F)),
                (byte)(70 + ((hash >> 23) & 0x7F)),
                (byte)(70 + ((hash >> 5) & 0x7F)),
                (byte)(55 + ((hash >> 13) & 0x8F)),
                (byte)(55 + ((hash >> 19) & 0x8F)),
                (byte)(55 + ((hash >> 25) & 0x8F)),
            ];

            int splitX = 24 + (int)((hash >> 2) % 40);
            int splitY = 18 + (int)((hash >> 9) % 28);
            bool diagFlip = (hash & 1) == 1;

            using var locked = wb.Lock();
            byte[] buf = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int quad = (y >= splitY ? 2 : 0) + (x >= splitX ? 1 : 0);
                    int pIdx = quad * 3;
                    int stripe = ((diagFlip ? (x - y) : (x + y)) / 7 + (int)((hash >> quad) & 3)) & 1;
                    int delta = stripe == 0 ? 35 : -28;
                    int edge = (x - splitX) * (x - splitX) + (y - splitY) * (y - splitY) < 196 ? 45 : 0;

                    byte r = (byte)Math.Clamp(palette[pIdx] + delta + edge, 25, 245);
                    byte g = (byte)Math.Clamp(palette[pIdx + 1] - delta / 2 + edge / 2, 25, 245);
                    byte b = (byte)Math.Clamp(palette[pIdx + 2] + (quad == 1 ? 30 : -delta), 25, 245);

                    int idx = (y * w + x) * 4;
                    buf[idx] = b;
                    buf[idx + 1] = g;
                    buf[idx + 2] = r;
                    buf[idx + 3] = 255;
                }
            }
            Marshal.Copy(buf, 0, locked.Address, buf.Length);
            return wb;
        }

        public void Dispose()
        {
            _local?.Dispose();
            foreach (var b in _fallbacks.Values) b.Dispose();
            _fallbacks.Clear();
        }
    }

    private sealed class FakeScreenFrameSource : IScreenFrameSource
    {
        public bool Supported { get; set; } = true;
        public bool IsSupported => Supported;
        public BgraFrame? NextFrame { get; set; }
        public bool HasClientBounds { get; set; } = true;
        public (int X, int Y, int W, int H) ClientBounds { get; set; } = (0, 0, 1920, 1080);
        public int CaptureCalls { get; private set; }
        public int ReleaseBufferCalls { get; private set; }
        public int DisposeCalls { get; private set; }

        public bool TryGetGameClientBounds(out int x, out int y, out int width, out int height)
        {
            if (HasClientBounds)
            {
                (x, y, width, height) = ClientBounds;
                return true;
            }
            x = y = width = height = 0;
            return false;
        }

        public bool TryCaptureGameFrame(out BgraFrame frame, out string? failureReason)
        {
            CaptureCalls++;
            if (NextFrame is { } f)
            {
                frame = f;
                failureReason = null;
                return true;
            }
            frame = default;
            failureReason = "未捕获到游戏前台窗口。";
            return false;
        }

        public void ReleaseBuffers() => ReleaseBufferCalls++;
        public void Dispose() => DisposeCalls++;
    }

    private sealed class TestClock : TimeProvider
    {
        private readonly object _lock = new();
        private long _ticks = TimeSpan.FromMinutes(10).Ticks;
        private readonly List<ManualTimer> _timers = [];

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp()
        {
            lock (_lock)
                return _ticks;
        }

        public void Advance(TimeSpan delta)
        {
            long now;
            ManualTimer[] snapshot;
            lock (_lock)
            {
                _ticks += delta.Ticks;
                now = _ticks;
                snapshot = _timers.ToArray();
            }
            foreach (var t in snapshot)
                t.CheckDue(now);
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, callback, state, dueTime, period);
            lock (_lock)
                _timers.Add(timer);
            return timer;
        }

        private sealed class ManualTimer : ITimer
        {
            private readonly TestClock _owner;
            private readonly TimerCallback _callback;
            private readonly object? _state;
            private long _dueTicks = long.MaxValue;
            private TimeSpan _period = Timeout.InfiniteTimeSpan;
            private bool _disposed;

            public ManualTimer(TestClock owner, TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
            {
                _owner = owner;
                _callback = callback;
                _state = state;
                Change(dueTime, period);
            }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (_owner._lock)
                {
                    if (_disposed) return false;
                    _period = period;
                    _dueTicks = dueTime == Timeout.InfiniteTimeSpan ? long.MaxValue : _owner._ticks + dueTime.Ticks;
                    return true;
                }
            }

            public void CheckDue(long nowTicks)
            {
                bool fire = false;
                lock (_owner._lock)
                {
                    if (!_disposed && nowTicks >= _dueTicks)
                    {
                        _dueTicks = _period == Timeout.InfiniteTimeSpan || _period <= TimeSpan.Zero
                            ? long.MaxValue
                            : nowTicks + _period.Ticks;
                        fire = true;
                    }
                }
                if (fire)
                    _callback(_state);
            }

            public void Dispose()
            {
                lock (_owner._lock)
                {
                    _disposed = true;
                    _owner._timers.Remove(this);
                }
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class FramePainter
    {
        public int Width => 1920;
        public int Height => 1080;
        public byte[] Buffer { get; } = new byte[1920 * 1080 * 4];

        public FramePainter() => Clear(18, 22, 28);

        public void Clear(byte r, byte g, byte b)
        {
            for (int i = 0; i < Buffer.Length; i += 4)
            {
                Buffer[i] = b;
                Buffer[i + 1] = g;
                Buffer[i + 2] = r;
                Buffer[i + 3] = 255;
            }
        }

        public BgraFrame ToFrame(long ts = 1) => new(Buffer, Width, Height, Width * 4, ts);

        public (int BodyX, int BodyY, int BodyW, int BodyH) DrawShopShell(int cols)
        {
            int bodyW = cols == 4 ? 1546 : 1244;
            int bodyH = 800;
            int bodyY = (1080 - 72 - bodyH) / 2; // 104
            int bodyX = 1920 / 2 - 4 - bodyW / 2;

            for (int y = bodyY; y < bodyY + bodyH; y++)
            {
                int grain = ((y / 5) & 1) == 0 ? 3 : -2;
                int rowBase = y * Width * 4;
                for (int x = bodyX; x < bodyX + bodyW; x++)
                {
                    int idx = rowBase + x * 4;
                    Buffer[idx] = (byte)(51 + grain);     // B
                    Buffer[idx + 1] = (byte)(34 + grain); // G
                    Buffer[idx + 2] = (byte)(44 + grain); // R (#2C2233)
                    Buffer[idx + 3] = 255;
                }
            }
            return (bodyX, bodyY, bodyW, bodyH);
        }

        public void DrawHeaderSlot(
            int bodyX,
            int bodyY,
            int col,
            Bitmap icon,
            int? price,
            bool cantAfford = false,
            bool ownedDim = false,
            bool boughtGray = false,
            DetectedAffixRarity rarity = DetectedAffixRarity.None,
            bool eldritch = false)
        {
            int colX = bodyX + 20 + col * 302;
            int ix = colX + (290 - 80) / 2 + 20;
            int iy = bodyY + 78;

            // 头部卡片暗底
            FillRect(colX + 8, iy - 6, 274, 132, 34, 27, 42);
            BlitIcon(icon, ix, iy, 80, 58, ownedDim, boughtGray);

            if (ownedDim)
            {
                // 绿色 OWNED 字符像素
                FillRect(colX + 24, iy + 64, 52, 16, 48, 178, 72);
            }
            else if (price is int p)
            {
                DrawPriceWithCoin(colX + 20, iy + 64, 240, p, cantAfford);
            }

            if (rarity != DetectedAffixRarity.None || eldritch)
            {
                DrawRarityBanner(colX + 18, iy + 90, 250, 24, rarity, eldritch);
            }
        }

        public void DrawComponentSlot(
            int bodyX,
            int bodyY,
            int col,
            int rowIndex,
            Bitmap icon,
            int? price,
            bool cantAfford = false,
            bool ownedDim = false,
            DetectedAffixRarity rarity = DetectedAffixRarity.None,
            bool eldritch = false)
        {
            int colX = bodyX + 20 + col * 302;
            int cardX = colX + 15;
            int imgX = cardX + 6;
            int imgY = bodyY + 78 + 58 + 72 + rowIndex * 76;

            FillRect(cardX, imgY - 4, 260, 62, ownedDim ? (byte)16 : (byte)36, ownedDim ? (byte)14 : (byte)29, ownedDim ? (byte)20 : (byte)45);
            BlitIcon(icon, imgX, imgY, 63, 46, ownedDim, boughtGray: false);

            int infoLeft = imgX + 63 + 6;
            if (ownedDim)
            {
                FillRect(infoLeft + 10, imgY + 14, 48, 14, 56, 184, 80);
            }
            else if (price is int p)
            {
                DrawPriceWithCoin(infoLeft, imgY + 14, 176, p, cantAfford);
            }

            if (rarity != DetectedAffixRarity.None || eldritch)
            {
                DrawRarityBanner(infoLeft, imgY + 44, 176, 22, rarity, eldritch);
            }
        }

        public void DrawSpecialItem(
            int bodyX,
            int bodyY,
            int bodyW,
            int slotIndex,
            Bitmap icon,
            bool isSouvenir,
            int? price,
            bool boughtGray = false)
        {
            int specLeft = bodyX + bodyW - 298;
            int topY = bodyY + 28;
            int y = topY + 140 + slotIndex * 74;
            int imgX = isSouvenir ? specLeft + 16 : specLeft + 12;
            int w = isSouvenir ? 40 : 63;
            int h = isSouvenir ? 40 : 46;

            if (boughtGray)
                FillRect(specLeft + 10, y - 4, 264, h + 16, 40, 40, 42);
            else
                FillRect(specLeft + 10, y - 4, 264, h + 16, 36, 29, 46);

            BlitIcon(icon, imgX, y, w, h, ownedDim: false, boughtGray: boughtGray, circular: isSouvenir);
            if (!boughtGray && price is int p)
                DrawPriceWithCoin(specLeft + 80, y + 14, 180, p, cantAfford: false);
        }

        public void DrawScrollOffer(int bodyX, int bodyY, int bodyW, int price, DetectedAffixRarity rarity, bool eldritch = false)
        {
            int specLeft = bodyX + bodyW - 298;
            int topY = bodyY + 28;
            DrawRarityBanner(specLeft + 14, topY + 28, 250, 26, rarity, eldritch);
            DrawPriceWithCoin(specLeft + 14, topY + 62, 240, price, cantAfford: false);
        }

        public void DrawRerollBar(int bodyX, int bodyY, int bodyW, int bodyH, int? rerollCost, bool hasFreeReroll)
        {
            int rerollBoxW = 520;
            int rerollBoxX = bodyX + (bodyW - rerollBoxW) / 2;
            int rerollBoxY = bodyY + bodyH - 30;
            FillRect(rerollBoxX + 120, rerollBoxY + 8, 280, 46, 38, 28, 48);

            if (hasFreeReroll)
            {
                // #7ED957 免费重选横幅像素带
                FillRect(rerollBoxX + 160, rerollBoxY + 20, 140, 16, 126, 217, 87);
            }
            else if (rerollCost is int cost)
            {
                DrawPriceWithCoin(rerollBoxX + 150, rerollBoxY + 14, 220, cost, cantAfford: false);
            }
        }

        public void FillRect(int rx, int ry, int rw, int rh, byte r, byte g, byte b)
        {
            int x0 = Math.Clamp(rx, 0, Width);
            int y0 = Math.Clamp(ry, 0, Height);
            int x1 = Math.Clamp(rx + rw, 0, Width);
            int y1 = Math.Clamp(ry + rh, 0, Height);
            for (int y = y0; y < y1; y++)
            {
                int row = y * Width * 4;
                for (int x = x0; x < x1; x++)
                {
                    int idx = row + x * 4;
                    Buffer[idx] = b;
                    Buffer[idx + 1] = g;
                    Buffer[idx + 2] = r;
                    Buffer[idx + 3] = 255;
                }
            }
        }

        private void BlitIcon(Bitmap bmp, int dx, int dy, int dw, int dh, bool ownedDim, bool boughtGray, bool circular = false)
        {
            int sw = bmp.PixelSize.Width;
            int sh = bmp.PixelSize.Height;
            byte[] src = new byte[sw * sh * 4];
            var handle = GCHandle.Alloc(src, GCHandleType.Pinned);
            try
            {
                using var fb = new PinnedBgraFramebuffer(handle.AddrOfPinnedObject(), new PixelSize(sw, sh), sw * 4);
                bmp.CopyPixels(fb, AlphaFormat.Unpremul);
            }
            finally
            {
                handle.Free();
            }

            float mul = ownedDim ? 0.16f : boughtGray ? 0.42f : 1.0f;
            float cx = dw / 2f;
            float cy = dh / 2f;
            float radSq = Math.Min(cx, cy) * Math.Min(cx, cy);

            for (int y = 0; y < dh; y++)
            {
                int sy = Math.Clamp(y * sh / dh, 0, sh - 1);
                for (int x = 0; x < dw; x++)
                {
                    if (circular)
                    {
                        float ddx = x - cx;
                        float ddy = y - cy;
                        if (ddx * ddx + ddy * ddy > radSq) continue;
                    }
                    int sx = Math.Clamp(x * sw / dw, 0, sw - 1);
                    int sIdx = (sy * sw + sx) * 4;
                    byte b = src[sIdx];
                    byte g = src[sIdx + 1];
                    byte r = src[sIdx + 2];
                    if (boughtGray)
                    {
                        byte lum = (byte)Math.Clamp((r * 0.299f + g * 0.587f + b * 0.114f) * mul, 0, 255);
                        r = g = b = lum;
                    }
                    else
                    {
                        r = (byte)Math.Clamp(r * mul, 0, 255);
                        g = (byte)Math.Clamp(g * mul, 0, 255);
                        b = (byte)Math.Clamp(b * mul, 0, 255);
                    }
                    int dIdx = ((dy + y) * Width + (dx + x)) * 4;
                    Buffer[dIdx] = b;
                    Buffer[dIdx + 1] = g;
                    Buffer[dIdx + 2] = r;
                    Buffer[dIdx + 3] = 255;
                }
            }
        }

        private void DrawPriceWithCoin(int boxX, int boxY, int boxW, int value, bool cantAfford)
        {
            byte r = cantAfford ? (byte)255 : (byte)255;
            byte g = cantAfford ? (byte)74 : (byte)211;
            byte b = cantAfford ? (byte)61 : (byte)78;

            string text = value.ToString();
            const int scale = 2; // 16x24
            const int gap = 4;
            int coinX = boxX + Math.Min(boxW - 22, Math.Max(40, text.Length * (8 * scale + gap) + 12));
            int coinY = boxY + 4;

            // 绘制圆形暖金金币锚点（18x18）
            for (int y = 0; y < 18; y++)
            {
                for (int x = 0; x < 18; x++)
                {
                    float dx = x - 8.5f, dy = y - 8.5f;
                    if (dx * dx + dy * dy <= 72f)
                    {
                        int dIdx = ((coinY + y) * Width + (coinX + x)) * 4;
                        Buffer[dIdx] = 56;      // B
                        Buffer[dIdx + 1] = 185; // G
                        Buffer[dIdx + 2] = 242; // R
                        Buffer[dIdx + 3] = 255;
                    }
                }
            }

            // 在金币左侧绘制数字（右对齐贴近 coinX - 6）
            int endX = coinX - 6;
            for (int i = text.Length - 1; i >= 0; i--)
            {
                int digit = text[i] - '0';
                int gx = endX - 8 * scale;
                DrawGlyph8x12(gx, boxY + 2, digit, scale, r, g, b);
                endX = gx - gap;
            }
        }

        private void DrawGlyph8x12(int x0, int y0, int digit, int scale, byte r, byte g, byte b)
        {
            string[] rows = digit switch
            {
                0 => ["..####..",".##..##.","##....##","##....##","##....##","##....##","##....##","##....##","##....##","##....##",".##..##.","..####.."],
                1 => ["...###..","..####..",".##.##..","....##..","....##..","....##..","....##..","....##..","....##..","....##..","....##..",".######."],
                2 => [".######.","##....##","##....##","......##",".....##.","....##..","...##...","..##....",".##.....","##......","##......","########"],
                3 => [".######.","##....##","......##",".....##.","..####..",".....##.","......##","......##","......##","##....##","##....##",".######."],
                4 => ["....###.","...####.","..##.##.",".##..##.","##...##.","##...##.","########",".....##.",".....##.",".....##.",".....##.",".....##."],
                5 => ["########","##......","##......","##......","######..",".....##.","......##","......##","......##","##....##","##....##",".######."],
                6 => ["..#####.",".##...##","##......","##......","#######.","##....##","##....##","##....##","##....##","##....##",".##..##.","..####.."],
                7 => ["########","......##",".....##.",".....##.","....##..","....##..","...##...","...##...","..##....","..##....","..##....","..##...."],
                8 => [".######.","##....##","##....##","##....##",".######.",".######.","##....##","##....##","##....##","##....##","##....##",".######."],
                _ => ["..####..",".##..##.","##....##","##....##","##....##",".#######","......##","......##",".....##.","....##..",".##..##.","..####.."],
            };

            for (int ty = 0; ty < 12; ty++)
                for (int tx = 0; tx < 8; tx++)
                    if (rows[ty][tx] == '#')
                        FillRect(x0 + tx * scale, y0 + ty * scale, scale, scale, r, g, b);
        }

        private void DrawRarityBanner(int rx, int ry, int rw, int rh, DetectedAffixRarity rarity, bool eldritch)
        {
            (byte r, byte g, byte b) = rarity switch
            {
                DetectedAffixRarity.Legendary => ((byte)230, (byte)195, (byte)75),
                DetectedAffixRarity.Rare => ((byte)155, (byte)95, (byte)210),
                DetectedAffixRarity.Uncommon => ((byte)65, (byte)135, (byte)220),
                DetectedAffixRarity.Common => ((byte)70, (byte)175, (byte)95),
                _ => ((byte)0, (byte)0, (byte)0),
            };
            if (rarity != DetectedAffixRarity.None)
                FillRect(rx + 6, ry + 4, Math.Max(24, rw / 4), Math.Max(8, rh - 8), r, g, b);
            if (eldritch)
                FillRect(rx + rw * 2 / 3, ry + 4, 24, Math.Max(8, rh - 8), 185, 50, 50);
        }
    }

    private sealed class PinnedBgraFramebuffer(nint address, PixelSize size, int rowBytes) : ILockedFramebuffer
    {
        public nint Address => address;
        public PixelSize Size => size;
        public int RowBytes => rowBytes;
        public Vector Dpi => new(96, 96);
        public PixelFormat Format => PixelFormats.Bgra8888;
        public void Dispose() { }
    }

    private static (MainOverlayViewModel Vm, NoOpWindowOverlayService Win, NoOpGsiStateFeed Gsi, OverlayDataPack Pack, FakeScreenFrameSource Screen, TestClock Clock, HybridTestIconCatalog Icons) CreateSut()
    {
        var provider = new EmbeddedFullPackDataProvider();
        var pack = provider.LoadPack();
        var icons = new HybridTestIconCatalog(pack);
        var win = new NoOpWindowOverlayService();
        var gsi = new NoOpGsiStateFeed();
        var prefs = new InMemoryPreferencesStore();
        var screen = new FakeScreenFrameSource();
        var clock = new TestClock();
        var vm = new MainOverlayViewModel(provider, icons, win, gsi, prefs, shelfClock: clock, screenFrameSource: screen, shopShelfClock: clock);
        return (vm, win, gsi, pack, screen, clock, icons);
    }

    private static Bitmap RequireBitmap(HybridTestIconCatalog icons, string? iconKey)
    {
        var bmp = LocalIconCatalog.BitmapOf(icons.GetIcon(iconKey));
        Assert.NotNull(bmp);
        return bmp!;
    }

    private static GameLiveSnapshot AxeSnapshot(int gold, string gameState = "DOTA_GAMERULES_STATE_GAME_IN_PROGRESS", bool isMenu = false, ulong matchId = 88001) =>
        new(true, "npc_dota_hero_axe", "斧王", gold, [], 180)
        {
            MatchId = matchId,
            IsLocalParticipant = true,
            HasMidwayEvidence = true,
            GameState = gameState,
            IsMenu = isMenu,
        };

    [AvaloniaFact]
    public void VisionScannerDetects3And4ColumnShelvesOwnedBoughtCostsRaritiesAndMenuFrames()
    {
        var provider = new EmbeddedFullPackDataProvider();
        var pack = provider.LoadPack();
        using var icons = new HybridTestIconCatalog(pack);
        var matcher = new ShopShelfIconMatcher(pack, icons);
        var scanner = new ShopShelfVisionScanner(matcher);
        var axe = pack.Heroes.First(h => h.InternalName == "npc_dota_hero_axe");

        // 从斧王真实商店池按索引选取 6 件主列装备 + 散件 + 纪念品
        var shopPool = axe.ShopItems
            .Select(k => pack.Equipment.First(e => e.Key == k))
            .Where(e => e.Cost >= 500 && !string.IsNullOrWhiteSpace(e.IconKey))
            .DistinctBy(e => e.Key)
            .Take(6)
            .ToArray();
        Assert.Equal(6, shopPool.Length);
        var bkb = shopPool[0];
        var bladeMail = shopPool[1];
        var vanguard = shopPool[2];
        var heart = shopPool[3];
        var compA = pack.Equipment.First(e => e.Kind == "component" && e.Cost >= 800 && !string.IsNullOrWhiteSpace(e.IconKey));
        var compB = pack.Equipment.First(e => e.Kind == "component" && e.Cost >= 450 && e.Key != compA.Key && !string.IsNullOrWhiteSpace(e.IconKey));
        var lto = pack.Equipment.First(e => e.IsLto && e.Cost >= 500 && !string.IsNullOrWhiteSpace(e.IconKey));
        var souv = pack.Souvenirs!.First(s => !string.IsNullOrWhiteSpace(s.IconKey));

        // 1. 3 列面板：测试正常价格、红字买不起、异常超界价格兜底、免费绿标、.OwnedItem 与 .Bought
        var p3 = new FramePainter();
        var (bx3, by3, bw3, bh3) = p3.DrawShopShell(cols: 3);
        p3.DrawHeaderSlot(bx3, by3, 0, RequireBitmap(icons, bkb.IconKey), bkb.Cost, rarity: DetectedAffixRarity.Legendary, eldritch: true);
        p3.DrawHeaderSlot(bx3, by3, 1, RequireBitmap(icons, bladeMail.IconKey), bladeMail.Cost, cantAfford: true, rarity: DetectedAffixRarity.Rare);
        p3.DrawHeaderSlot(bx3, by3, 2, RequireBitmap(icons, vanguard.IconKey), 99999, rarity: DetectedAffixRarity.Uncommon); // 超界异常价格 -> 回退 null
        p3.DrawComponentSlot(bx3, by3, 0, 0, RequireBitmap(icons, compA.IconKey), compA.Cost, rarity: DetectedAffixRarity.Common);
        p3.DrawComponentSlot(bx3, by3, 1, 0, RequireBitmap(icons, compB.IconKey), null, ownedDim: true); // .OwnedItem
        p3.DrawScrollOffer(bx3, by3, bw3, 950, DetectedAffixRarity.Rare, eldritch: true);
        p3.DrawSpecialItem(bx3, by3, bw3, 0, RequireBitmap(icons, lto.IconKey), isSouvenir: false, price: null, boughtGray: true); // .Bought
        p3.DrawSpecialItem(bx3, by3, bw3, 1, RequireBitmap(icons, souv.IconKey), isSouvenir: true, price: 600);
        p3.DrawRerollBar(bx3, by3, bw3, bh3, rerollCost: null, hasFreeReroll: true);

        var r3 = scanner.ScanFrame(p3.ToFrame(), axe);
        Assert.True(r3.IsShopOpen);
        Assert.True(r3.HasFreeReroll);
        Assert.Null(r3.RerollCost);

        var item0 = Assert.Single(r3.Items, i => i.Key == bkb.Key && i.SlotKind == ShelfOfferSlotKind.PrimaryTree);
        Assert.Equal(bkb.Cost, item0.QuotedPrice);
        Assert.False(item0.IsCantAfford);
        Assert.Equal(DetectedAffixRarity.Legendary, item0.AffixRarity);
        Assert.True(item0.HasEldritchAffix);

        var item1 = Assert.Single(r3.Items, i => i.Key == bladeMail.Key && i.SlotKind == ShelfOfferSlotKind.PrimaryTree);
        Assert.Equal(bladeMail.Cost, item1.QuotedPrice);
        Assert.True(item1.IsCantAfford);
        Assert.Equal(DetectedAffixRarity.Rare, item1.AffixRarity);

        var item2 = Assert.Single(r3.Items, i => i.Key == vanguard.Key && i.SlotKind == ShelfOfferSlotKind.PrimaryTree);
        Assert.Null(item2.QuotedPrice); // 超界价已被过滤

        var compOwned = Assert.Single(r3.Items, i => i.Key == compB.Key && i.SlotKind == ShelfOfferSlotKind.Component);
        Assert.True(compOwned.IsSoldOrOwned);

        var specialBought = Assert.Single(r3.Items, i => i.Key == lto.Key && i.SlotKind == ShelfOfferSlotKind.SpecialOffer);
        Assert.True(specialBought.IsSoldOrOwned);

        Assert.Contains(r3.Items, i => i.Key == souv.Id && i.SlotKind == ShelfOfferSlotKind.SpecialOffer && i.QuotedPrice == 600);
        Assert.Contains(r3.Items, i => i.Key == BuildAdvisor.EnchantmentScroll && i.SlotKind == ShelfOfferSlotKind.EnchantmentScroll && i.QuotedPrice == 950);

        // 2. 4 列 FourShopItems 面板 + 付费重刷 125 金
        var p4 = new FramePainter();
        var (bx4, by4, bw4, bh4) = p4.DrawShopShell(cols: 4);
        p4.DrawHeaderSlot(bx4, by4, 0, RequireBitmap(icons, bkb.IconKey), bkb.Cost);
        p4.DrawHeaderSlot(bx4, by4, 1, RequireBitmap(icons, bladeMail.IconKey), bladeMail.Cost);
        p4.DrawHeaderSlot(bx4, by4, 2, RequireBitmap(icons, vanguard.IconKey), vanguard.Cost);
        p4.DrawHeaderSlot(bx4, by4, 3, RequireBitmap(icons, heart.IconKey), heart.Cost);
        p4.DrawRerollBar(bx4, by4, bw4, bh4, rerollCost: 125, hasFreeReroll: false);

        var r4 = scanner.ScanFrame(p4.ToFrame(), axe);
        Assert.True(r4.IsShopOpen);
        Assert.False(r4.HasFreeReroll);
        Assert.Equal(125, r4.RerollCost);
        Assert.Equal(4, r4.Items.Count(i => i.SlotKind == ShelfOfferSlotKind.PrimaryTree));
        Assert.Contains(r4.Items, i => i.Key == heart.Key);

        // 3. 主菜单 / 非商店战斗帧必须返回 ShopClosed（零误检）
        var menuFrame = new FramePainter();
        menuFrame.FillRect(100, 100, 600, 400, 22, 26, 36);
        Assert.False(scanner.ScanFrame(menuFrame.ToFrame(), axe).IsShopOpen);

        // 若本机已存在与当前 SourceBuildId 匹配的真实 Dota 2 Art 缓存快照，确认真实 WebP 模板已成功参测
        if (icons.HasRestoredLocalArt)
            Assert.True(icons.RealBitmapHits > 0);
    }

    [AvaloniaFact]
    public async Task ControllerHandlesAdaptivePollingDebounceSameShelfUpdateRerollsResetsAndOcclusion()
    {
        var (vm, win, feed, pack, screen, clock, icons) = CreateSut();
        using (vm) using (win) using (icons)
        {
            var axe = pack.Heroes.First(h => h.InternalName == "npc_dota_hero_axe");
            var shopPool = axe.ShopItems
                .Select(k => pack.Equipment.First(e => e.Key == k))
                .Where(e => e.Cost >= 500 && !string.IsNullOrWhiteSpace(e.IconKey))
                .DistinctBy(e => e.Key)
                .Take(6)
                .ToArray();
            Assert.Equal(6, shopPool.Length);
            var bkb = shopPool[0];
            var bladeMail = shopPool[1];
            var vanguard = shopPool[2];
            var heart = shopPool[3];
            var lotus = shopPool[4];
            var shivas = shopPool[5];
            var compA = pack.Equipment.First(e => e.Kind == "component" && e.Cost >= 800 && !string.IsNullOrWhiteSpace(e.IconKey));

            // 1. 菜单期：2000ms 且释放缓冲
            feed.PushSnapshot(AxeSnapshot(6000, isMenu: true));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(ShopShelfScanController.IdlePollInterval, vm.CurrentShopShelfPollIntervalForTest);
            int beforeMenuRel = screen.ReleaseBufferCalls;
            vm.PollShopShelfForTest();
            Assert.True(screen.ReleaseBufferCalls > beforeMenuRel);

            // 2. 进入游戏（关架）：750ms；关架超过 5s 后释放缓冲
            feed.PushSnapshot(AxeSnapshot(6000));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(ShopShelfScanController.ClosedShopPollInterval, vm.CurrentShopShelfPollIntervalForTest);
            screen.NextFrame = new FramePainter().ToFrame();
            vm.PollShopShelfForTest();
            int relAfterClosed = screen.ReleaseBufferCalls;
            clock.Advance(TimeSpan.FromSeconds(5.2));
            Dispatcher.UIThread.RunJobs();
            Assert.True(screen.ReleaseBufferCalls > relAfterClosed);

            // 3. 第 1 关商店开启（50g）：2 帧防抖测试
            var r1f = new FramePainter();
            var (bx, by, bw, bh) = r1f.DrawShopShell(3);
            r1f.DrawHeaderSlot(bx, by, 0, RequireBitmap(icons, bkb.IconKey), bkb.Cost, rarity: DetectedAffixRarity.Legendary, eldritch: true);
            r1f.DrawHeaderSlot(bx, by, 1, RequireBitmap(icons, bladeMail.IconKey), bladeMail.Cost, cantAfford: false);
            r1f.DrawHeaderSlot(bx, by, 2, RequireBitmap(icons, vanguard.IconKey), vanguard.Cost);
            r1f.DrawComponentSlot(bx, by, 0, 0, RequireBitmap(icons, compA.IconKey), compA.Cost);
            r1f.DrawScrollOffer(bx, by, bw, 950, DetectedAffixRarity.Rare);
            r1f.DrawRerollBar(bx, by, bw, bh, rerollCost: 50, hasFreeReroll: false);
            screen.NextFrame = r1f.ToFrame();

            vm.PollShopShelfForTest(); // Frame 1: 防抖暂不落盘
            Dispatcher.UIThread.RunJobs();
            Assert.False(vm.Builds.HasOffers);
            Assert.Equal(ShopShelfScanController.OpenShopPollInterval, vm.CurrentShopShelfPollIntervalForTest);

            vm.PollShopShelfForTest(); // Frame 2: 防抖确认落盘
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.Builds.HasOffers);
            Assert.Equal("本轮自动识别", vm.Builds.ShelfStatus);
            Assert.Contains(vm.Builds.ShelfRows, r => r.Name == "附魔卷轴");
            Assert.Contains(vm.Builds.ShelfRows, r => r.Contents.Contains("传说强化 · 邪异"));
            Assert.DoesNotContain(vm.Builds.ShelfRows, r => r.Name.Contains("item_dark_carnival", StringComparison.Ordinal));
            Assert.Equal(0, vm.ShopActIndex);
            Assert.Equal(0, vm.ShopPaidRerollCount);

            // 4. 同货架买入 bkb（.OwnedItem）-> 更新状态而不递增付刷也不记冷宫
            var r1Bought = new FramePainter();
            var (bxB, byB, bwB, bhB) = r1Bought.DrawShopShell(3);
            r1Bought.DrawHeaderSlot(bxB, byB, 0, RequireBitmap(icons, bkb.IconKey), null, ownedDim: true);
            r1Bought.DrawHeaderSlot(bxB, byB, 1, RequireBitmap(icons, bladeMail.IconKey), bladeMail.Cost);
            r1Bought.DrawHeaderSlot(bxB, byB, 2, RequireBitmap(icons, vanguard.IconKey), vanguard.Cost);
            r1Bought.DrawComponentSlot(bxB, byB, 0, 0, RequireBitmap(icons, compA.IconKey), compA.Cost);
            r1Bought.DrawRerollBar(bxB, byB, bwB, bhB, rerollCost: 50, hasFreeReroll: false);
            screen.NextFrame = r1Bought.ToFrame();
            vm.PollShopShelfForTest();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, vm.ShopPaidRerollCount);
            Assert.Contains(vm.Builds.ShelfRows, r => r.Name == bkb.Name && r.Sold);

            // 5. 局内付费刷新（50 -> 70）：仅未买未售的 PrimaryTree（bladeMail, vanguard）进冷宫（×0.025），已买 bkb 与配件 compA 不进冷宫
            var r1Paid = new FramePainter();
            var (bxP, byP, bwP, bhP) = r1Paid.DrawShopShell(3);
            r1Paid.DrawHeaderSlot(bxP, byP, 0, RequireBitmap(icons, heart.IconKey), heart.Cost);
            r1Paid.DrawHeaderSlot(bxP, byP, 1, RequireBitmap(icons, lotus.IconKey), lotus.Cost);
            r1Paid.DrawHeaderSlot(bxP, byP, 2, RequireBitmap(icons, shivas.IconKey), shivas.Cost);
            r1Paid.DrawRerollBar(bxP, byP, bwP, bhP, rerollCost: 70, hasFreeReroll: false);
            screen.NextFrame = r1Paid.ToFrame();
            vm.PollShopShelfForTest();
            vm.PollShopShelfForTest();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(1, vm.ShopPaidRerollCount);
            var bladeCard = vm.FilteredEquipment.First(c => c.Key == bladeMail.Key);
            var bkbCard = vm.FilteredEquipment.First(c => c.Key == bkb.Key);
            Assert.Contains("跳过冷宫", bladeCard.NextRefreshHint);
            Assert.DoesNotContain("跳过冷宫", bkbCard.NextRefreshHint);
            if (vm.FilteredEquipment.FirstOrDefault(c => c.Key == compA.Key) is { } compCard)
                Assert.DoesNotContain("跳过冷宫", compCard.NextRefreshHint);

            // 6. 免费刷新校验：Prev 有绿字 FreeReroll -> 下架回到 50 时不递增付刷次数
            vm.AdvanceShopNextRoundCommand.Execute(null); // 手动清到新回合起点（0 付刷 + Free）
            var fFree = new FramePainter();
            var (bxf, byf, bwf, bhf) = fFree.DrawShopShell(3);
            fFree.DrawHeaderSlot(bxf, byf, 0, RequireBitmap(icons, bkb.IconKey), bkb.Cost);
            fFree.DrawHeaderSlot(bxf, byf, 1, RequireBitmap(icons, bladeMail.IconKey), bladeMail.Cost);
            fFree.DrawHeaderSlot(bxf, byf, 2, RequireBitmap(icons, vanguard.IconKey), vanguard.Cost);
            fFree.DrawRerollBar(bxf, byf, bwf, bhf, rerollCost: null, hasFreeReroll: true);
            screen.NextFrame = fFree.ToFrame();
            vm.PollShopShelfForTest();
            vm.PollShopShelfForTest();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, vm.ShopPaidRerollCount);

            var fAfterFree = new FramePainter();
            var (bxaf, byaf, bwaf, bhaf) = fAfterFree.DrawShopShell(3);
            fAfterFree.DrawHeaderSlot(bxaf, byaf, 0, RequireBitmap(icons, heart.IconKey), heart.Cost);
            fAfterFree.DrawHeaderSlot(bxaf, byaf, 1, RequireBitmap(icons, lotus.IconKey), lotus.Cost);
            fAfterFree.DrawHeaderSlot(bxaf, byaf, 2, RequireBitmap(icons, shivas.IconKey), shivas.Cost);
            fAfterFree.DrawRerollBar(bxaf, byaf, bwaf, bhaf, rerollCost: 50, hasFreeReroll: false);
            screen.NextFrame = fAfterFree.ToFrame();
            vm.PollShopShelfForTest();
            vm.PollShopShelfForTest();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, vm.ShopPaidRerollCount); // 免费重刷不加付刷次

            // 7. 跨幕重刷价重置：若先切为付费 70 -> 再识别到第 2 幕起点 125，必须自动清空冷宫与付刷次并切至 Act 1
            var fPaidBeforeReset = new FramePainter();
            var (bx70, by70, bw70, bh70) = fPaidBeforeReset.DrawShopShell(3);
            fPaidBeforeReset.DrawHeaderSlot(bx70, by70, 0, RequireBitmap(icons, bkb.IconKey), bkb.Cost);
            fPaidBeforeReset.DrawHeaderSlot(bx70, by70, 1, RequireBitmap(icons, vanguard.IconKey), vanguard.Cost);
            fPaidBeforeReset.DrawHeaderSlot(bx70, by70, 2, RequireBitmap(icons, lotus.IconKey), lotus.Cost);
            fPaidBeforeReset.DrawRerollBar(bx70, by70, bw70, bh70, rerollCost: 70, hasFreeReroll: false);
            screen.NextFrame = fPaidBeforeReset.ToFrame();
            vm.PollShopShelfForTest();
            vm.PollShopShelfForTest();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, vm.ShopPaidRerollCount);

            var fAct2 = new FramePainter();
            var (bx2, by2, bw2, bh2) = fAct2.DrawShopShell(3);
            fAct2.DrawHeaderSlot(bx2, by2, 0, RequireBitmap(icons, heart.IconKey), heart.Cost);
            fAct2.DrawHeaderSlot(bx2, by2, 1, RequireBitmap(icons, shivas.IconKey), shivas.Cost);
            fAct2.DrawHeaderSlot(bx2, by2, 2, RequireBitmap(icons, bladeMail.IconKey), bladeMail.Cost);
            fAct2.DrawRerollBar(bx2, by2, bw2, bh2, rerollCost: 125, hasFreeReroll: false);
            screen.NextFrame = fAct2.ToFrame();
            vm.PollShopShelfForTest();
            vm.PollShopShelfForTest();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, vm.ShopActIndex);
            Assert.Equal(0, vm.ShopPaidRerollCount);

            // 8. 主窗口 >15% 遮挡保护与手动瞬时避让扫描
            bool occluded = true;
            int hideRuns = 0;
            vm.SetShopShelfDrawerHooks(
                () => occluded ? new ShelfScreenRect(450, 150, 900, 680) : null,
                async action =>
                {
                    hideRuns++;
                    occluded = false;
                    try
                    {
                        var task = action();
                        var deadline = Environment.TickCount64 + 5000;
                        while (!task.IsCompleted && Environment.TickCount64 < deadline)
                        {
                            clock.Advance(TimeSpan.FromMilliseconds(40));
                            await Task.Delay(5);
                        }
                        await task.WaitAsync(TimeSpan.FromSeconds(3));
                    }
                    finally
                    {
                        occluded = true;
                    }
                });

            int capturesBeforeOccluded = screen.CaptureCalls;
            vm.PollShopShelfForTest();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(capturesBeforeOccluded, screen.CaptureCalls); // 跳过 GDI 截屏
            Assert.Contains("遮挡", vm.ShopShelfAutoStatusText);

            var fManual = new FramePainter();
            var (bxm, bym, bwm, bhm) = fManual.DrawShopShell(3);
            fManual.DrawHeaderSlot(bxm, bym, 0, RequireBitmap(icons, bkb.IconKey), bkb.Cost);
            fManual.DrawHeaderSlot(bxm, bym, 1, RequireBitmap(icons, lotus.IconKey), lotus.Cost);
            fManual.DrawHeaderSlot(bxm, bym, 2, RequireBitmap(icons, heart.IconKey), heart.Cost);
            fManual.DrawRerollBar(bxm, bym, bwm, bhm, rerollCost: 200, hasFreeReroll: false);
            screen.NextFrame = fManual.ToFrame();

            await vm.ScanShopShelfNowAsync();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, hideRuns);
            Assert.Equal(2, vm.ShopActIndex);
            Assert.Contains("3", vm.ShopShelfAutoStatusText);
        }
    }

    [AvaloniaFact]
    public void HeadlessExpandedShopShelfPanelRendersReadableChineseWithoutClippingOrInternalKeys()
    {
        var (vm, win, feed, pack, screen, _, icons) = CreateSut();
        using (vm) using (win) using (icons)
        {
            var axe = pack.Heroes.First(h => h.InternalName == "npc_dota_hero_axe");
            var pool = axe.ShopItems
                .Select(k => pack.Equipment.First(e => e.Key == k))
                .Where(e => e.Cost >= 500 && !string.IsNullOrWhiteSpace(e.IconKey))
                .DistinctBy(e => e.Key)
                .Take(3)
                .ToArray();
            var bkb = pool[0];
            var bladeMail = pool[1];
            var heart = pool[2];

            feed.PushSnapshot(AxeSnapshot(2400));
            Dispatcher.UIThread.RunJobs();

            var painter = new FramePainter();
            var (bx, by, bw, bh) = painter.DrawShopShell(3);
            painter.DrawHeaderSlot(bx, by, 0, RequireBitmap(icons, bkb.IconKey), bkb.Cost, rarity: DetectedAffixRarity.Legendary, eldritch: true);
            painter.DrawHeaderSlot(bx, by, 1, RequireBitmap(icons, bladeMail.IconKey), 5200, cantAfford: true);
            painter.DrawHeaderSlot(bx, by, 2, RequireBitmap(icons, heart.IconKey), null, ownedDim: true);
            painter.DrawScrollOffer(bx, by, bw, 950, DetectedAffixRarity.Rare);
            painter.DrawRerollBar(bx, by, bw, bh, 50, hasFreeReroll: false);
            screen.NextFrame = painter.ToFrame();

            vm.PollShopShelfForTest();
            vm.PollShopShelfForTest();
            vm.IsShopShelfOpen = true;
            Dispatcher.UIThread.RunJobs();

            var drawer = new OverlayDrawerWindow(vm, win) { Width = 424, Height = 740 };
            string scratchDir = Path.Combine(Path.GetTempPath(), "MidwayOverlayTests", Guid.NewGuid().ToString("N"));
            string pngPath = Path.Combine(scratchDir, "shop_shelf_panel_headless.png");
            try
            {
                drawer.Show();
                Dispatcher.UIThread.RunJobs();
                drawer.UpdateLayout();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
                Dispatcher.UIThread.RunJobs();

                var texts = drawer.GetVisualDescendants().OfType<TextBlock>()
                    .Where(t => t.IsEffectivelyVisible && !string.IsNullOrWhiteSpace(t.Text))
                    .Select(t => t.Text!)
                    .ToArray();

                Assert.Contains(texts, t => t.Contains("本轮货架（自动识别 + 手动微调）"));
                Assert.Contains(texts, t => t.Contains("已识别"));
                Assert.DoesNotContain(texts, t => t.Contains("PrimaryTree", StringComparison.Ordinal) ||
                                                 t.Contains("item_dark_carnival", StringComparison.Ordinal));

                using var frame = drawer.CaptureRenderedFrame();
                Assert.NotNull(frame);
                Directory.CreateDirectory(scratchDir);
                frame!.Save(pngPath);
                Assert.True(File.Exists(pngPath) && new FileInfo(pngPath).Length > 1000);
            }
            finally
            {
                drawer.Close();
                if (Directory.Exists(scratchDir)) Directory.Delete(scratchDir, recursive: true);
            }
        }
    }

    [AvaloniaFact]
    public async Task BackgroundThreadPollAndManualScanWithRealOverlayWindowSessionNeverCrossThreadFault()
    {
        var (vm, win, feed, pack, screen, clock, icons) = CreateSut();
        var session = new OverlayWindowSession(vm, win);
        vm.SetShopShelfDrawerHooks(session.TryGetDrawerScreenBounds, session.RunWithTemporaryDrawerHideAsync);
        using (vm) using (win) using (icons)
        {
            var axe = pack.Heroes.First(h => h.InternalName == "npc_dota_hero_axe");
            var pool = axe.ShopItems
                .Select(k => pack.Equipment.First(e => e.Key == k))
                .Where(e => e.Cost >= 500 && !string.IsNullOrWhiteSpace(e.IconKey))
                .DistinctBy(e => e.Key)
                .Take(3)
                .ToArray();
            var bkb = pool[0];
            var bladeMail = pool[1];
            var heart = pool[2];

            feed.PushSnapshot(AxeSnapshot(6000));
            Dispatcher.UIThread.RunJobs();
            screen.HasClientBounds = true;
            screen.ClientBounds = (0, 0, 1920, 1080);

            var frame50 = new FramePainter();
            var (bx, by, bw, bh) = frame50.DrawShopShell(3);
            frame50.DrawHeaderSlot(bx, by, 0, RequireBitmap(icons, bkb.IconKey), bkb.Cost);
            frame50.DrawHeaderSlot(bx, by, 1, RequireBitmap(icons, bladeMail.IconKey), bladeMail.Cost);
            frame50.DrawHeaderSlot(bx, by, 2, RequireBitmap(icons, heart.IconKey), heart.Cost);
            frame50.DrawRerollBar(bx, by, bw, bh, rerollCost: 50, hasFreeReroll: false);
            screen.NextFrame = frame50.ToFrame();

            try
            {
                // 1. 抽屉遮挡商店中央区域时，从真实 ThreadPool 线程轮询不得跨线程抛异常，且跳过抓屏。
                session.Drawer.Position = new PixelPoint(450, 150);
                session.Drawer.Width = 900;
                session.Drawer.Height = 680;
                session.Drawer.Show();
                Dispatcher.UIThread.RunJobs();

                int capturesBefore = screen.CaptureCalls;
                await Task.Run(() =>
                {
                    Assert.False(Dispatcher.UIThread.CheckAccess());
                    vm.PollShopShelfForTest();
                });
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(capturesBefore, screen.CaptureCalls);
                Assert.Contains("遮挡", vm.ShopShelfAutoStatusText);

                // 2. 抽屉移至左上角不遮挡区域后，后台线程连续两帧完成防抖识别并落盘。
                session.Drawer.Position = new PixelPoint(16, 64);
                session.Drawer.Width = 376;
                session.Drawer.Height = 520;
                Dispatcher.UIThread.RunJobs();

                await Task.Run(() => vm.PollShopShelfForTest());
                await Task.Run(() => vm.PollShopShelfForTest());
                Dispatcher.UIThread.RunJobs();
                Assert.True(vm.Builds.HasOffers);

                // 3. 移回遮挡位置并从后台发起手动扫描：瞬时避让隐藏重采后恢复显示。
                session.Drawer.Position = new PixelPoint(450, 150);
                session.Drawer.Width = 900;
                session.Drawer.Height = 680;
                Dispatcher.UIThread.RunJobs();

                var frame200 = new FramePainter();
                var (bx2, by2, bw2, bh2) = frame200.DrawShopShell(3);
                frame200.DrawHeaderSlot(bx2, by2, 0, RequireBitmap(icons, bkb.IconKey), bkb.Cost);
                frame200.DrawHeaderSlot(bx2, by2, 1, RequireBitmap(icons, bladeMail.IconKey), bladeMail.Cost);
                frame200.DrawHeaderSlot(bx2, by2, 2, RequireBitmap(icons, heart.IconKey), heart.Cost);
                frame200.DrawRerollBar(bx2, by2, bw2, bh2, rerollCost: 200, hasFreeReroll: false);
                screen.NextFrame = frame200.ToFrame();

                var scanTask = Task.Run(() => vm.ScanShopShelfNowAsync());
                var deadline = Environment.TickCount64 + 5000;
                while (!scanTask.IsCompleted && Environment.TickCount64 < deadline)
                {
                    clock.Advance(TimeSpan.FromMilliseconds(40));
                    Dispatcher.UIThread.RunJobs();
                    await Task.Delay(5);
                }
                await scanTask.WaitAsync(TimeSpan.FromSeconds(3));
                Dispatcher.UIThread.RunJobs();

                Assert.Equal(2, vm.ShopActIndex);
                Assert.True(session.Drawer.IsVisible);
            }
            finally
            {
                session.Drawer.Close();
            }
        }
    }

    [AvaloniaFact]
    public async Task TimerCallbackAndManualScanIsolateUnexpectedFaultsAndCheckForegroundEligibility()
    {
        Assert.True(GdiDesktopFrameCapture.IsForegroundEligible(0x100, 0x100, 9999, 1234));
        Assert.True(GdiDesktopFrameCapture.IsForegroundEligible(0x100, 0x200, 1234, 1234));
        Assert.False(GdiDesktopFrameCapture.IsForegroundEligible(0x100, 0x300, 5678, 1234));
        Assert.False(GdiDesktopFrameCapture.IsForegroundEligible(0x100, 0, 0, 1234));
        Assert.False(GdiDesktopFrameCapture.IsForegroundEligible(0, 0x100, 1234, 1234));

        var (vm, win, feed, pack, screen, clock, icons) = CreateSut();
        using (vm) using (win) using (icons)
        {
            var axe = pack.Heroes.First(h => h.InternalName == "npc_dota_hero_axe");
            var pool = axe.ShopItems
                .Select(k => pack.Equipment.First(e => e.Key == k))
                .Where(e => e.Cost >= 500 && !string.IsNullOrWhiteSpace(e.IconKey))
                .DistinctBy(e => e.Key)
                .Take(3)
                .ToArray();

            feed.PushSnapshot(AxeSnapshot(6000));
            Dispatcher.UIThread.RunJobs();

            var frame = new FramePainter();
            var (bx, by, bw, bh) = frame.DrawShopShell(3);
            frame.DrawHeaderSlot(bx, by, 0, RequireBitmap(icons, pool[0].IconKey), pool[0].Cost);
            frame.DrawHeaderSlot(bx, by, 1, RequireBitmap(icons, pool[1].IconKey), pool[1].Cost);
            frame.DrawHeaderSlot(bx, by, 2, RequireBitmap(icons, pool[2].IconKey), pool[2].Cost);
            frame.DrawRerollBar(bx, by, bw, bh, rerollCost: 50, hasFreeReroll: false);
            screen.NextFrame = frame.ToFrame();

            vm.SetShopShelfDrawerHooks(() => throw new InvalidOperationException("simulated fault"), null);
            int relBefore = screen.ReleaseBufferCalls;
            await Task.Run(() => clock.Advance(TimeSpan.FromSeconds(1)));
            Dispatcher.UIThread.RunJobs();
            Assert.True(screen.ReleaseBufferCalls > relBefore);
            Assert.Equal("自动读架采样异常，稍后将自动重试。", vm.ShopShelfAutoStatusText);

            await vm.ScanShopShelfNowAsync();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("本次商店货架扫描遇到异常，请稍后重试。", vm.ShopShelfAutoStatusText);

            vm.SetShopShelfDrawerHooks(() => null, null);
            await Task.Run(() => clock.Advance(TimeSpan.FromSeconds(1)));
            await Task.Run(() => clock.Advance(TimeSpan.FromSeconds(1)));
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.Builds.HasOffers);
        }
    }

    private sealed class SwitchableIconCatalog(IIconCatalog inner) : IIconCatalog
    {
        public bool Ready { get; set; }
        public int GetIconCalls { get; private set; }

        public IImage? GetIcon(string? iconKey)
        {
            GetIconCalls++;
            return Ready ? inner.GetIcon(iconKey) : null;
        }

        public void Dispose() => inner.Dispose();
    }

    [AvaloniaFact]
    public async Task TemporaryHideClosesSafelyEmptyIconsBuildOncePerVersionAndDisposeReleasesFrameSource()
    {
        // 1. 临时避让重采期间主窗口关闭时不得抛 InvalidOperationException("Cannot re-show a closed window")。
        var (vm, win, _, pack, screen, _, icons) = CreateSut();
        var session = new OverlayWindowSession(vm, win);
        using (win) using (icons)
        {
            session.Drawer.Show();
            Dispatcher.UIThread.RunJobs();
            await session.RunWithTemporaryDrawerHideAsync(() =>
            {
                return Dispatcher.UIThread.InvokeAsync(() => session.Drawer.Close()).GetTask();
            });
            Dispatcher.UIThread.RunJobs();
            Assert.False(session.Drawer.IsVisible);

            // 2. MainOverlayViewModel.Dispose 必须释放 IScreenFrameSource（避免 GDI 句柄泄漏）。
            int disposeBefore = screen.DisposeCalls;
            vm.Dispose();
            Assert.Equal(disposeBefore + 1, screen.DisposeCalls);
        }

        // 3. 图标未就绪时单帧扫描只触发 1 次模板构建，素材重载通知后再重建并正常识别。
        var innerIcons = new HybridTestIconCatalog(pack);
        var switchable = new SwitchableIconCatalog(innerIcons);
        using (switchable)
        {
            var matcher = new ShopShelfIconMatcher(pack, switchable);
            using (matcher)
            {
                var scanner = new ShopShelfVisionScanner(matcher);
                var axe = pack.Heroes.First(h => h.InternalName == "npc_dota_hero_axe");
                var pool = axe.ShopItems
                    .Select(k => pack.Equipment.First(e => e.Key == k))
                    .Where(e => e.Cost >= 500 && !string.IsNullOrWhiteSpace(e.IconKey))
                    .DistinctBy(e => e.Key)
                    .Take(3)
                    .ToArray();

                var painter = new FramePainter();
                var (bx, by, bw, bh) = painter.DrawShopShell(3);
                painter.DrawHeaderSlot(bx, by, 0, RequireBitmap(innerIcons, pool[0].IconKey), pool[0].Cost);
                painter.DrawHeaderSlot(bx, by, 1, RequireBitmap(innerIcons, pool[1].IconKey), pool[1].Cost);
                painter.DrawHeaderSlot(bx, by, 2, RequireBitmap(innerIcons, pool[2].IconKey), pool[2].Cost);
                painter.DrawRerollBar(bx, by, bw, bh, 50, hasFreeReroll: false);
                var frame = painter.ToFrame();

                int callsBefore = switchable.GetIconCalls;
                var emptyRes = scanner.ScanFrame(in frame, axe);
                Assert.False(emptyRes.IsShopOpen);
                int expectedSinglePass = pack.Equipment.Count + (pack.Souvenirs?.Count ?? 0);
                int firstPassDelta = switchable.GetIconCalls - callsBefore;
                Assert.InRange(firstPassDelta, 1, expectedSinglePass);

                // 再次扫描同一帧且未调用 InvalidateIconTemplates，不得再次遍历图标目录。
                var secondEmpty = scanner.ScanFrame(in frame, axe);
                Assert.False(secondEmpty.IsShopOpen);
                Assert.Equal(firstPassDelta, switchable.GetIconCalls - callsBefore);

                // 模拟本机图片加载完成 -> 递增版本后重建模板并命中商店。
                switchable.Ready = true;
                scanner.InvalidateIconTemplates();
                var loadedRes = scanner.ScanFrame(in frame, axe);
                Assert.True(loadedRes.IsShopOpen);
                Assert.Contains(loadedRes.Items, i => i.Key == pool[0].Key);
            }
        }
    }
}

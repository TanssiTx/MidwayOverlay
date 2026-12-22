using MidwayOverlay.Contracts;

namespace MidwayOverlay.Services.ShopShelf;

/// <summary>
/// 基于金色金币锚点定位的轻量化纯数字价格识别器（无外部 OCR 依赖，NativeAOT 零反射）。
/// 仅读取金币图标左侧紧邻的金色有效价格或珊瑚红（#FF4A3D）买不起价格，天然排除划线原价与折扣标签。
/// </summary>
public static class ShopShelfDigitReader
{
    private const int GlyphW = 8;
    private const int GlyphH = 12;
    private const int GlyphDim = GlyphW * GlyphH;
    private const float MinDigitConfidence = 0.72f;

    // 8x12 二值字体模板（每数字支持多个常见无衬线 / Radiance 变体），构建为归一化相关性模板组。
    private static readonly float[][][] DigitTemplates = BuildDigitTemplates();

    public static bool HasFreeRerollBanner(in BgraFrame frame, int rx, int ry, int rw, int rh)
    {
        int x0 = Math.Clamp(rx, 0, frame.Width - 1);
        int y0 = Math.Clamp(ry, 0, frame.Height - 1);
        int x1 = Math.Clamp(rx + rw, x0 + 1, frame.Width);
        int y1 = Math.Clamp(ry + rh, y0 + 1, frame.Height);

        int greenCols = 0;
        for (int x = x0; x < x1; x++)
        {
            int colHits = 0;
            for (int y = y0; y < y1; y++)
            {
                int idx = y * frame.StrideBytes + x * 4;
                byte b = frame.Buffer[idx];
                byte g = frame.Buffer[idx + 1];
                byte r = frame.Buffer[idx + 2];
                // 客户端 #7ed957（R~126, G~217, B~87）免费重选文字
                if (g >= 155 && g - r >= 32 && g - b >= 50)
                    colHits++;
            }
            if (colHits >= 2)
                greenCols++;
        }

        double u = frame.Height / 1080.0;
        return greenCols >= Math.Max(8, (int)Math.Round(12 * u));
    }

    public static int? ReadPriceWithCoinAnchor(
        in BgraFrame frame,
        int rx,
        int ry,
        int rw,
        int rh,
        int minPrice,
        int maxPrice,
        out bool isCantAfford,
        bool allowAnchorlessFallback = false)
    {
        isCantAfford = false;
        double u = frame.Height / 1080.0;
        int x0 = Math.Clamp(rx, 0, frame.Width - 1);
        int y0 = Math.Clamp(ry, 0, frame.Height - 1);
        int x1 = Math.Clamp(rx + rw, x0 + 1, frame.Width);
        int y1 = Math.Clamp(ry + rh, y0 + 1, frame.Height);
        if (x1 - x0 < 16 || y1 - y0 < 8)
            return null;

        int digitEndX;
        int stripY0;
        int stripY1;

        if (TryFindGoldCoinAnchor(in frame, x0, y0, x1, y1, u, out int coinLeftX, out int coinCenterY))
        {
            digitEndX = Math.Clamp(coinLeftX - Math.Max(1, (int)Math.Round(2 * u)), x0, x1);
            int halfH = Math.Max(9, (int)Math.Round(14 * u));
            stripY0 = Math.Clamp(coinCenterY - halfH, y0, y1 - 1);
            stripY1 = Math.Clamp(coinCenterY + halfH + 1, stripY0 + 1, y1);
        }
        else if (allowAnchorlessFallback)
        {
            digitEndX = x1;
            stripY0 = y0;
            stripY1 = y1;
        }
        else
        {
            return null;
        }

        int scanWidth = Math.Max(16, (int)Math.Round(88 * u));
        int digitStartX = Math.Max(x0, digitEndX - scanWidth);
        if (digitEndX - digitStartX < 6)
            return null;

        // 先分别统计数字带内金色墨水与买不起红色墨水，选主要墨色，隔离灰色原价（#8a8f92）和绿色折扣标。
        int stripW = digitEndX - digitStartX;
        int stripH = stripY1 - stripY0;
        byte[] goldMask = new byte[stripW * stripH];
        byte[] redMask = new byte[stripW * stripH];
        int goldCount = 0;
        int redCount = 0;

        for (int ly = 0; ly < stripH; ly++)
        {
            int py = stripY0 + ly;
            int rowBase = py * frame.StrideBytes;
            int mRow = ly * stripW;
            for (int lx = 0; lx < stripW; lx++)
            {
                int px = digitStartX + lx;
                int idx = rowBase + px * 4;
                byte b = frame.Buffer[idx];
                byte g = frame.Buffer[idx + 1];
                byte r = frame.Buffer[idx + 2];

                int lum = (r * 3 + g * 6 + b) / 10;
                if (r >= 158 && g >= 112 && b <= 120 && r - b >= 70 && lum >= 105)
                {
                    goldMask[mRow + lx] = (byte)Math.Clamp((lum - 85) * 255 / 170, 60, 255);
                    goldCount++;
                }
                else if (r >= 170 && g <= 118 && b <= 108 && r - g >= 62 && r - b >= 72)
                {
                    redMask[mRow + lx] = (byte)Math.Clamp((r - 120) * 255 / 135, 60, 255);
                    redCount++;
                }
            }
        }

        bool useRed = redCount > goldCount && redCount >= 8;
        isCantAfford = useRed;
        byte[] inkMask = useRed ? redMask : goldMask;
        int inkCount = useRed ? redCount : goldCount;
        if (inkCount < 8)
            return null;

        int? parsed = DecodeDigitsFromMask(inkMask, stripW, stripH, u);
        if (parsed is int value && value >= minPrice && value <= maxPrice)
            return value;

        return null;
    }

    private static bool TryFindGoldCoinAnchor(
        in BgraFrame frame,
        int x0,
        int y0,
        int x1,
        int y1,
        double u,
        out int coinLeftX,
        out int coinCenterY)
    {
        coinLeftX = 0;
        coinCenterY = (y0 + y1) / 2;

        // 金币图标位于价格带右侧；先找饱和暖金色垂直像素团簇（仅跳过最左 1/6，兼顾左对齐窄数字带与宽面板）。
        int searchLeft = x0 + Math.Max(4, Math.Min((int)Math.Round(36 * u), (x1 - x0) / 6));
        int width = x1 - searchLeft;
        int height = y1 - y0;
        if (width < 8 || height < 8)
            return false;

        int[] colCounts = new int[width];
        int[] colYSum = new int[width];
        for (int x = searchLeft; x < x1; x++)
        {
            int hits = 0, ySum = 0;
            for (int y = y0; y < y1; y++)
            {
                int idx = y * frame.StrideBytes + x * 4;
                byte b = frame.Buffer[idx];
                byte g = frame.Buffer[idx + 1];
                byte r = frame.Buffer[idx + 2];
                // 圆形金币符号高饱和暖金 (#f2b938 .. #ce9b42) 且核心带微橙色差
                if (r >= 155 && g >= 100 && g <= 220 && b <= 92 && r - b >= 85)
                {
                    hits++;
                    ySum += y;
                }
            }
            colCounts[x - searchLeft] = hits;
            colYSum[x - searchLeft] = ySum;
        }

        int minSpan = Math.Max(5, (int)Math.Round(10 * u));
        int maxSpan = Math.Max(minSpan + 8, (int)Math.Round(30 * u));
        int minColHits = Math.Max(3, (int)Math.Round(6 * u));

        // 从右向左找最后一个宽度合适的连续高密度金色团簇（防止左侧金色数字被误当金币，金币通常宽 ~16-24u 且密集）。
        int bestStart = -1, bestEnd = -1, bestMass = 0;
        int runStart = -1, runMass = 0, runY = 0;
        for (int i = 0; i <= width; i++)
        {
            bool active = i < width && colCounts[i] >= minColHits;
            if (active)
            {
                if (runStart < 0) { runStart = i; runMass = 0; runY = 0; }
                runMass += colCounts[i];
                runY += colYSum[i];
            }
            else if (runStart >= 0)
            {
                int span = i - runStart;
                // 金币右侧紧接背景，且通常圆实心像素较多，优先选最右侧合理宽度团簇
                if (span >= minSpan && span <= maxSpan && runMass >= minSpan * minColHits)
                {
                    bestStart = runStart;
                    bestEnd = i - 1;
                    bestMass = runMass;
                    coinCenterY = runY / Math.Max(1, runMass);
                }
                runStart = -1;
            }
        }

        if (bestStart < 0 || bestEnd <= bestStart || bestMass <= 0)
            return false;

        coinLeftX = searchLeft + bestStart;
        return true;
    }

    private static int? DecodeDigitsFromMask(byte[] mask, int w, int h, double u)
    {
        int[] colCount = new int[w];
        for (int x = 0; x < w; x++)
        {
            int c = 0;
            for (int y = 0; y < h; y++)
                if (mask[y * w + x] > 0) c++;
            colCount[x] = c;
        }

        List<(int X0, int X1, int Y0, int Y1)> segments = [];
        int sx = -1;
        for (int x = 0; x <= w; x++)
        {
            bool on = x < w && colCount[x] > 0;
            if (on)
            {
                if (sx < 0) sx = x;
            }
            else if (sx >= 0)
            {
                AddCleanSegments(mask, w, h, sx, x, u, segments);
                sx = -1;
            }
        }

        // 从右向左扫时只保留紧邻金币的连续数字组（如果中间有 >10u 空白说明左边还有杂像素，截断左侧）。
        if (segments.Count == 0 || segments.Count > 6)
            return null;

        int maxGap = Math.Max(5, (int)Math.Round(10 * u));
        int keepFrom = segments.Count - 1;
        while (keepFrom > 0)
        {
            int gap = segments[keepFrom].X0 - segments[keepFrom - 1].X1;
            if (gap > maxGap) break;
            keepFrom--;
        }

        int value = 0;
        int digitCount = 0;
        for (int i = keepFrom; i < segments.Count; i++)
        {
            var seg = segments[i];
            int sw = seg.X1 - seg.X0;
            int sh = seg.Y1 - seg.Y0;
            // 千分位逗号高度远小于主体数字，跳过即可。
            if (sh < Math.Max(5, (int)Math.Round(7 * u)) || sw < 2)
                continue;

            int digit = MatchSingleDigit(mask, w, seg.X0, seg.Y0, sw, sh, out float score);
            if (digit < 0 || score < MinDigitConfidence)
                return null;

            value = value * 10 + digit;
            digitCount++;
        }

        return digitCount is >= 1 and <= 5 ? value : null;
    }

    private static void AddCleanSegments(
        byte[] mask,
        int w,
        int h,
        int x0,
        int x1,
        double u,
        List<(int X0, int X1, int Y0, int Y1)> output)
    {
        if (!TryTightVerticalBounds(mask, w, h, x0, x1, out int y0, out int y1))
            return;

        int sw = x1 - x0;
        int sh = y1 - y0;
        int minH = Math.Max(5, (int)Math.Round(6 * u));
        if (sh < minH)
            return; // 例如小圆点/千分位逗号

        // 若两个数字轻微粘连（宽接近高度），在中间半区找纵投影最小谷值切分一次。
        if (sw > sh * 0.95 && sw >= 8)
        {
            int bestSplit = -1;
            int bestCol = int.MaxValue;
            int midL = x0 + sw / 3;
            int midR = x0 + (sw * 2) / 3;
            for (int x = midL; x <= midR; x++)
            {
                int col = 0;
                for (int y = y0; y < y1; y++)
                    if (mask[y * w + x] > 0) col++;
                if (col < bestCol)
                {
                    bestCol = col;
                    bestSplit = x;
                }
            }

            if (bestSplit > x0 + 1 && bestSplit < x1 - 1 && bestCol <= Math.Max(1, sh / 5))
            {
                AddCleanSegments(mask, w, h, x0, bestSplit, u, output);
                AddCleanSegments(mask, w, h, bestSplit + 1, x1, u, output);
                return;
            }
        }

        output.Add((x0, x1, y0, y1));
    }

    private static bool TryTightVerticalBounds(byte[] mask, int w, int h, int x0, int x1, out int y0, out int y1)
    {
        y0 = h;
        y1 = -1;
        for (int y = 0; y < h; y++)
        {
            for (int x = x0; x < x1; x++)
            {
                if (mask[y * w + x] > 0)
                {
                    if (y < y0) y0 = y;
                    if (y + 1 > y1) y1 = y + 1;
                }
            }
        }
        return y1 > y0;
    }

    private static int MatchSingleDigit(byte[] mask, int maskW, int gx, int gy, int gw, int gh, out float bestScore)
    {
        // '1' 宽高比极窄时直接加分识别，防止拉伸 8x12 后与细竖线模板混淆。
        float aspect = (float)gw / Math.Max(1, gh);
        Span<float> vec = stackalloc float[GlyphDim];

        if (aspect <= 0.36f)
        {
            bestScore = 0.90f;
            return 1;
        }

        for (int ty = 0; ty < GlyphH; ty++)
        {
            int sy0 = gy + (ty * gh) / GlyphH;
            int sy1 = Math.Max(sy0 + 1, gy + ((ty + 1) * gh) / GlyphH);
            for (int tx = 0; tx < GlyphW; tx++)
            {
                int sx0 = gx + (tx * gw) / GlyphW;
                int sx1 = Math.Max(sx0 + 1, gx + ((tx + 1) * gw) / GlyphW);
                float sum = 0f;
                int cnt = 0;
                for (int y = sy0; y < sy1; y++)
                    for (int x = sx0; x < sx1; x++)
                    {
                        sum += mask[y * maskW + x] > 0 ? 1f : 0f;
                        cnt++;
                    }
                vec[ty * GlyphW + tx] = sum / cnt;
            }
        }

        if (!Normalize(vec))
        {
            bestScore = 0f;
            return -1;
        }

        int bestDigit = -1;
        bestScore = float.NegativeInfinity;
        for (int d = 0; d < 10; d++)
        {
            float digitBest = float.NegativeInfinity;
            foreach (float[] tpl in DigitTemplates[d])
            {
                double dot = 0;
                for (int i = 0; i < GlyphDim; i++)
                    dot += vec[i] * tpl[i];
                if ((float)dot > digitBest)
                    digitBest = (float)dot;
            }

            float score = digitBest;
            if (d == 1 && aspect > 0.62f) score -= 0.15f;
            if (score > bestScore)
            {
                bestScore = score;
                bestDigit = d;
            }
        }

        return bestDigit;
    }

    private static bool Normalize(Span<float> v)
    {
        double sum = 0;
        for (int i = 0; i < v.Length; i++) sum += v[i];
        float mean = (float)(sum / v.Length);
        double sq = 0;
        for (int i = 0; i < v.Length; i++)
        {
            v[i] -= mean;
            sq += v[i] * v[i];
        }
        if (sq < 1e-4) return false;
        float inv = (float)(1.0 / Math.Sqrt(sq));
        for (int i = 0; i < v.Length; i++) v[i] *= inv;
        return true;
    }

    private static float[][][] BuildDigitTemplates()
    {
        // 8x12 标准粗体数码字模，兼顾无衬线 Radiance/Inter/Segoe UI 数字变体。
        string[][][] patterns =
        [
            [
                [
                    "..####..",
                    ".##..##.",
                    "##....##",
                    "##....##",
                    "##....##",
                    "##....##",
                    "##....##",
                    "##....##",
                    "##....##",
                    "##....##",
                    ".##..##.",
                    "..####..",
                ],
            ],
            [
                [
                    "...###..",
                    "..####..",
                    ".##.##..",
                    "....##..",
                    "....##..",
                    "....##..",
                    "....##..",
                    "....##..",
                    "....##..",
                    "....##..",
                    "....##..",
                    ".######.",
                ],
                [
                    "...###..",
                    "..####..",
                    ".##.##..",
                    "...###..",
                    "....##..",
                    "....##..",
                    "....##..",
                    "....##..",
                    "....##..",
                    "....##..",
                    "....##..",
                    "....##..",
                ],
            ],
            [
                [
                    ".######.",
                    "##....##",
                    "##....##",
                    "......##",
                    ".....##.",
                    "....##..",
                    "...##...",
                    "..##....",
                    ".##.....",
                    "##......",
                    "##......",
                    "########",
                ],
            ],
            [
                [
                    ".######.",
                    "##....##",
                    "......##",
                    ".....##.",
                    "..####..",
                    ".....##.",
                    "......##",
                    "......##",
                    "......##",
                    "##....##",
                    "##....##",
                    ".######.",
                ],
                [
                    "########",
                    ".....##.",
                    "....##..",
                    "...##...",
                    "..#####.",
                    "......##",
                    "......##",
                    "......##",
                    "......##",
                    "##....##",
                    "##....##",
                    ".######.",
                ],
            ],
            [
                [
                    "....###.",
                    "...####.",
                    "..##.##.",
                    ".##..##.",
                    "##...##.",
                    "##...##.",
                    "########",
                    ".....##.",
                    ".....##.",
                    ".....##.",
                    ".....##.",
                    ".....##.",
                ],
                [
                    "##...##.",
                    "##...##.",
                    "##...##.",
                    "##...##.",
                    "##...##.",
                    "##...##.",
                    "########",
                    ".....##.",
                    ".....##.",
                    ".....##.",
                    ".....##.",
                    ".....##.",
                ],
            ],
            [
                [
                    "########",
                    "##......",
                    "##......",
                    "##......",
                    "######..",
                    ".....##.",
                    "......##",
                    "......##",
                    "......##",
                    "##....##",
                    "##....##",
                    ".######.",
                ],
            ],
            [
                [
                    "..#####.",
                    ".##...##",
                    "##......",
                    "##......",
                    "#######.",
                    "##....##",
                    "##....##",
                    "##....##",
                    "##....##",
                    "##....##",
                    ".##..##.",
                    "..####..",
                ],
            ],
            [
                [
                    "########",
                    "......##",
                    ".....##.",
                    ".....##.",
                    "....##..",
                    "....##..",
                    "...##...",
                    "...##...",
                    "..##....",
                    "..##....",
                    "..##....",
                    "..##....",
                ],
            ],
            [
                [
                    ".######.",
                    "##....##",
                    "##....##",
                    "##....##",
                    ".######.",
                    ".######.",
                    "##....##",
                    "##....##",
                    "##....##",
                    "##....##",
                    "##....##",
                    ".######.",
                ],
            ],
            [
                [
                    "..####..",
                    ".##..##.",
                    "##....##",
                    "##....##",
                    "##....##",
                    ".#######",
                    "......##",
                    "......##",
                    ".....##.",
                    "....##..",
                    ".##..##.",
                    "..####..",
                ],
            ],
        ];

        var result = new float[10][][];
        for (int d = 0; d < 10; d++)
        {
            string[][] variants = patterns[d];
            result[d] = new float[variants.Length][];
            for (int v = 0; v < variants.Length; v++)
            {
                float[] vec = new float[GlyphDim];
                for (int y = 0; y < GlyphH; y++)
                    for (int x = 0; x < GlyphW; x++)
                        vec[y * GlyphW + x] = variants[v][y][x] == '#' ? 1f : 0f;
                Normalize(vec);
                result[d][v] = vec;
            }
        }
        return result;
    }
}

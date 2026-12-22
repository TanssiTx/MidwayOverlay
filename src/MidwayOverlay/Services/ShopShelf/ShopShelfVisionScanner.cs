using MidwayOverlay.Contracts;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services.ShopShelf;

/// <summary>
/// 依据 Dota 2 迷乱奇境商店（dota_hud_dark_carnival_game_mode_shop）官方 CSS 尺寸比例定位 2D 面板并逐卡识别货架。
/// 全程纯内存处理 BgraFrame，不落盘图像，兼容 16:9 / 16:10 / 21:9 分辨率及 3/4 列（FourShopItems）商店。
/// </summary>
public sealed class ShopShelfVisionScanner
{
    private readonly ShopShelfIconMatcher _matcher;

    public ShopShelfVisionScanner(ShopShelfIconMatcher matcher)
    {
        _matcher = matcher ?? throw new ArgumentNullException(nameof(matcher));
    }

    public void InvalidateIconTemplates() => _matcher.InvalidateTemplates();

    public void PrewarmIconTemplates() => _matcher.PrewarmTemplates();

    internal void DisposeMatcher() => _matcher.Dispose();

    public ShopShelfScanResult ScanFrame(in BgraFrame frame, HeroPoolProfile? hero)
    {
        if (frame.Width < 640 || frame.Height < 360 || frame.StrideBytes < frame.Width * 4 || frame.Buffer.Length < frame.StrideBytes * frame.Height)
            return ShopShelfScanResult.ShopClosed;

        double u = frame.Height / 1080.0;
        if (!TryLocateShopBody(in frame, u, hero, out var bodyRect, out int columnCount, out var preMatchedHeaders))
            return ShopShelfScanResult.ShopClosed;

        var items = new List<DetectedShelfItem>(20);
        var headerKeys = new HashSet<string>(StringComparer.Ordinal);

        int specWidth = Px(298, u); // SpecialsSection width 290 + margin-right 8
        int basicContainerLeft = bodyRect.X + Px(20, u);
        int colStep = Px(302, u); // BasicItem 290 + margin 6*2

        // 1. 主列（成装/古董 PrimaryTree + 列内合成散件 Component）
        for (int col = 0; col < columnCount; col++)
        {
            int colX = basicContainerLeft + col * colStep;
            var header = preMatchedHeaders.FirstOrDefault(h => h.ColumnIndex == col);
            int headerBottomY = bodyRect.Y + Px(142, u);

            if (header is not null)
            {
                headerBottomY = header.IconBottomY;
                items.Add(header.Item);
                headerKeys.Add(header.Item.Key);
            }

            ScanColumnComponents(in frame, u, colX, headerBottomY, bodyRect.Bottom - Px(46, u), col, hero, items);
        }

        // 2. 底部库存可合成栏 ExtraRecipesSection
        ScanExtraRecipes(in frame, u, bodyRect.X + Px(20, u), bodyRect.Right - specWidth - Px(12, u), bodyRect.Bottom - Px(110, u), bodyRect.Bottom - Px(16, u), hero, items);

        // 3. 右侧 SpecialsSection（附魔卷轴 + 限时特惠 + 额外生命跳过）
        int specLeft = bodyRect.Right - specWidth;
        ScanSpecialsSection(in frame, u, specLeft, bodyRect.Y + Px(28, u), bodyRect.Right - Px(12, u), bodyRect.Bottom - Px(175, u), hero, items);

        // 4. 底部 RerollButtonContainer（刷新价格与免费刷新标记）
        int rerollBoxW = Px(520, u);
        int rerollBoxX = bodyRect.X + (bodyRect.Width - rerollBoxW) / 2;
        int rerollBoxY = bodyRect.Bottom - Px(30, u);
        int rerollBoxH = Px(74, u);
        bool hasFreeReroll = ShopShelfDigitReader.HasFreeRerollBanner(in frame, rerollBoxX, rerollBoxY, rerollBoxW, rerollBoxH);
        int? rerollCost = hasFreeReroll
            ? null
            : ShopShelfDigitReader.ReadPriceWithCoinAnchor(in frame, rerollBoxX, rerollBoxY, rerollBoxW, rerollBoxH, 45, 2500, out _);

        int highConfCount = items.Count(i => i.SlotKind is ShelfOfferSlotKind.PrimaryTree or ShelfOfferSlotKind.Component or ShelfOfferSlotKind.SpecialOffer or ShelfOfferSlotKind.ExtraRecipe);
        if (highConfCount < 2 && !(headerKeys.Count >= 1 && (rerollCost.HasValue || hasFreeReroll)))
            return ShopShelfScanResult.ShopClosed;

        int distinctItems = items.Count(i => i.SlotKind != ShelfOfferSlotKind.EnchantmentScroll);
        string summary = $"已识别 {distinctItems} 件商品" +
            (hasFreeReroll ? " · 本轮含免费刷新" : rerollCost is int rc ? $" · 刷新 {rc} 金" : "");
        return new ShopShelfScanResult(true, items, rerollCost, hasFreeReroll, false, summary);
    }

    private sealed record HeaderCandidate(int ColumnIndex, DetectedShelfItem Item, int IconBottomY);
    private readonly record struct RectI(int X, int Y, int Width, int Height)
    {
        public int Right => X + Width;
        public int Bottom => Y + Height;
    }

    private bool TryLocateShopBody(
        in BgraFrame frame,
        double u,
        HeroPoolProfile? hero,
        out RectI bodyRect,
        out int columnCount,
        out List<HeaderCandidate> matchedHeaders)
    {
        bodyRect = default;
        columnCount = 3;
        matchedHeaders = [];

        int bodyH = Px(800, u);
        // .InShopPhase 居中且 margin-bottom: 72 => 中心在 (H - 72u)/2，顶边名义 104u
        int nominalTop = Math.Clamp((frame.Height - Px(72, u) - bodyH) / 2, Px(24, u), Math.Max(Px(24, u), frame.Height - bodyH - Px(20, u)));

        // 支持 3 列（总含标签约 1344u，ShopBody 约 1244u）和 4 列 FourShopItems（ShopBody 约 1546u）；兼容 16:9 (x:-54) 和 16:10 (x:-20)。
        // DOTADarkCarnivalShop = ShopTab(100) + ShopBody(W) 居中后再 x=-54，故 ShopBody 中心约 W_screen/2 - 4（36px 标签偏移由后续横向扫描兜底）。
        // 先检测画面中是否实际存在紫木商店底色；完全没有商店底色像素的战斗/主菜单帧可微毫秒级跳过。
        int bodyW4 = Math.Min(frame.Width - Px(20, u), Px(1546, u));
        int bodyW3 = Math.Min(frame.Width - Px(20, u), Px(1244, u));
        if (!HasEnoughShopWoodSignal(in frame, u, frame.Width / 2 - Px(4, u) - bodyW3 / 2, nominalTop, bodyW3, bodyH))
            return false;

        int bestScore = -1;
        int bestCols = 3;
        RectI bestRect = default;
        List<HeaderCandidate> bestHeaders = [];

        // 测试 4 列（优先避免将 4 列误截为 3 列）和 3 列，以及 ±28u 的纵横微调
        ReadOnlySpan<int> colOptions = [4, 3];
        ReadOnlySpan<int> dxOffsets = [Px(-4, u), Px(22, u), Px(-34, u)];
        ReadOnlySpan<int> dyOffsets = [0, Px(-16, u), Px(16, u)];

        foreach (int cols in colOptions)
        {
            int candidateW = cols == 4 ? bodyW4 : bodyW3;
            if (candidateW > frame.Width - Px(16, u)) continue;

            foreach (int dxCenter in dxOffsets)
            {
                int bx = Math.Clamp(frame.Width / 2 + dxCenter - candidateW / 2, 0, Math.Max(0, frame.Width - candidateW));
                foreach (int dy in dyOffsets)
                {
                    int by = Math.Clamp(nominalTop + dy, 0, Math.Max(0, frame.Height - bodyH));
                    var rect = new RectI(bx, by, candidateW, bodyH);
                    if (!HasEnoughShopWoodSignal(in frame, u, rect.X, rect.Y, rect.Width, rect.Height))
                        continue;

                    var headers = ProbeHeaderRow(in frame, u, rect, cols, hero);
                    int score = headers.Count * 100 + (cols == 4 && headers.Count >= 4 ? 50 : 0);
                    if (headers.Count >= 1 && score > bestScore)
                    {
                        bestScore = score;
                        bestCols = cols;
                        bestRect = rect;
                        bestHeaders = headers;
                        if (headers.Count == cols)
                        {
                            bodyRect = bestRect;
                            columnCount = bestCols;
                            matchedHeaders = bestHeaders;
                            return true;
                        }
                    }
                }
            }
        }

        // 若顶栏图标全部在合集未识别出但木底+右侧/散件区能命中，保留最佳候选矩形让 ScanFrame 二次校验。
        if (bestScore >= 100)
        {
            bodyRect = bestRect;
            columnCount = bestCols;
            matchedHeaders = bestHeaders;
            return true;
        }

        // 兜底：若玩家已买走或选池未匹配顶栏，再对默认 3 列（以及够宽时的 4 列）检查底部按钮栏/散件卡是否明确存在。
        int default3X = Math.Clamp(frame.Width / 2 + Px(-4, u) - bodyW3 / 2, 0, Math.Max(0, frame.Width - bodyW3));
        bodyRect = new RectI(default3X, nominalTop, bodyW3, bodyH);
        columnCount = 3;
        matchedHeaders = [];
        return HasShopBorderOrRerollBox(in frame, u, bodyRect);
    }

    private static bool HasEnoughShopWoodSignal(in BgraFrame frame, double u, int x0, int y0, int w, int h)
    {
        int sx0 = Math.Clamp(x0 + Px(16, u), 0, frame.Width - 1);
        int sy0 = Math.Clamp(y0 + Px(16, u), 0, frame.Height - 1);
        int sx1 = Math.Clamp(x0 + w - Px(16, u), sx0 + 1, frame.Width);
        int sy1 = Math.Clamp(y0 + h - Px(16, u), sy0 + 1, frame.Height);
        int step = Math.Max(8, Px(24, u));
        int woodHits = 0, darkShopHits = 0, total = 0;

        for (int y = sy0; y < sy1; y += step)
        {
            int rowBase = y * frame.StrideBytes;
            for (int x = sx0; x < sx1; x += step)
            {
                int idx = rowBase + x * 4;
                byte b = frame.Buffer[idx];
                byte g = frame.Buffer[idx + 1];
                byte r = frame.Buffer[idx + 2];
                total++;
                // .ShopWoodBackgroundImage: #2C2233（R44 G34 B51）及其叠加暗木纹/边框
                if (b >= 26 && b <= 98 && g >= 16 && g <= 74 && r >= 22 && r <= 88 && b >= g + 3)
                    woodHits++;
                else if (r <= 68 && g <= 68 && b <= 74 && Math.Max(r, Math.Max(g, b)) >= 12)
                    darkShopHits++;
            }
        }

        if (total == 0) return false;
        // 要求紫木纹色明确出现，避免普通全黑/蓝灰界面误判
        return woodHits * 100 >= total * 12 && (woodHits + darkShopHits) * 100 >= total * 35;
    }

    private static bool HasShopBorderOrRerollBox(in BgraFrame frame, double u, RectI bodyRect)
    {
        int rx = bodyRect.X + (bodyRect.Width - Px(360, u)) / 2;
        int ry = bodyRect.Bottom - Px(28, u);
        int rw = Px(360, u);
        int rh = Px(68, u);
        if (ShopShelfDigitReader.HasFreeRerollBanner(in frame, rx, ry, rw, rh))
            return true;
        return ShopShelfDigitReader.ReadPriceWithCoinAnchor(in frame, rx, ry, rw, rh, 45, 2500, out _).HasValue;
    }

    private List<HeaderCandidate> ProbeHeaderRow(in BgraFrame frame, double u, RectI bodyRect, int columnCount, HeroPoolProfile? hero)
    {
        var list = new List<HeaderCandidate>(columnCount);
        int iconW = Px(80, u);
        int iconH = Px(58, u);
        int containerLeft = bodyRect.X + Px(20, u);
        int colStep = Px(302, u);
        int nominalY = bodyRect.Y + Px(78, u); // 24 padding + ~54 title container

        for (int col = 0; col < columnCount; col++)
        {
            int colX = containerLeft + col * colStep;
            // .ItemImageContainer 有 margin-left: 60u 或居中偏移（带 UpgradeList），在列宽中心偏右区域微步搜索
            int baseIconX = colX + Px(290 - 80, u) / 2 + Px(20, u);
            HeaderCandidate? bestCol = null;
            float bestScore = 0f;

            for (int dy = -Px(16, u); dy <= Px(22, u); dy += Math.Max(3, Px(8, u)))
            {
                for (int dx = -Px(28, u); dx <= Px(24, u); dx += Math.Max(4, Px(10, u)))
                {
                    int ix = baseIconX + dx;
                    int iy = nominalY + dy;
                    var match = _matcher.MatchRegion(in frame, ix, iy, iconW, iconH, hero, allowGrayBought: true, itemsOnly: true);
                    if (match is not null && match.Score > bestScore)
                    {
                        bestScore = match.Score;
                        bool isSoldOrOwned = match.MatchedGrayscale
                            || IsBoughtSpecialCard(in frame, ix + 4, iy + 4, Math.Max(8, iconW - 8), Math.Max(8, iconH - 8))
                            || IsOwnedComponentCard(in frame, u, colX + Px(14, u), iy - Px(4, u), Px(262, u), iconH + Px(42, u), colX + Px(14, u), colX + Px(276, u), greenTopY: iy + iconH);
                        bool cantAfford = false;
                        int? price = isSoldOrOwned
                            ? null
                            : ReadItemCostRange(in frame, u, colX + Px(14, u), iy + iconH, Px(262, u), Px(44, u), match.BaseCost, out cantAfford);
                        var (rarity, eldritch) = DetectRarityBanner(in frame, colX + Px(14, u), iy + iconH + Px(34, u), Px(262, u), Px(30, u));
                        var item = new DetectedShelfItem(match.Key, ShelfOfferSlotKind.PrimaryTree, price, isSoldOrOwned, cantAfford, rarity, eldritch, col, match.Score);
                        bestCol = new HeaderCandidate(col, item, iy + iconH + Px(36, u));
                    }
                }
            }

            if (bestCol is not null)
                list.Add(bestCol);
        }

        return list;
    }

    private void ScanColumnComponents(
        in BgraFrame frame,
        double u,
        int colX,
        int startY,
        int endY,
        int colIndex,
        HeroPoolProfile? hero,
        List<DetectedShelfItem> output)
    {
        // .ItemComponent width=260 居中于 290，左内边距 6u；.ItemComponentImage height=46 (约 63x46)
        int cardX = colX + Px(15, u);
        int cardW = Px(260, u);
        int imgX = cardX + Px(6, u);
        int imgW = Px(63, u);
        int imgH = Px(46, u);

        int scanY0 = Math.Max(0, startY + Px(10, u));
        int scanY1 = Math.Min(frame.Height - imgH - 4, endY);
        if (scanY1 <= scanY0 + imgH)
            return;

        // 逐行扫描图标条是否有图标内容，遇到高对比块就做小步精定位，跳过卡体高度 ~78u 防止重复命中。
        int y = scanY0;
        int minStep = Math.Max(4, Px(6, u));
        int infoLeft = imgX + imgW + Px(6, u);
        int infoRight = cardX + cardW - Px(4, u);

        while (y <= scanY1)
        {
            if (!LooksLikeIconBlock(in frame, imgX, y, imgW, imgH))
            {
                y += minStep;
                continue;
            }

            // 在找到活跃垂直区块附近微调定位最优匹配框
            ShopShelfIconMatcher.IconMatch? bestMatch = null;
            int bestY = y;
            int searchMaxY = Math.Min(scanY1, y + Px(14, u));
            for (int cy = Math.Max(scanY0, y - Px(4, u)); cy <= searchMaxY; cy += Math.Max(2, Px(3, u)))
            {
                for (int cxOffset = -Px(6, u); cxOffset <= Px(6, u); cxOffset += Math.Max(2, Px(4, u)))
                {
                    var match = _matcher.MatchRegion(in frame, imgX + cxOffset, cy, imgW, imgH, hero, allowGrayBought: true, itemsOnly: true);
                    if (match is not null && (bestMatch is null || match.Score > bestMatch.Score))
                    {
                        bestMatch = match;
                        bestY = cy;
                    }
                }
            }

            if (bestMatch is null)
            {
                y += minStep;
                continue;
            }

            bool isOwned = IsOwnedComponentCard(in frame, u, cardX, bestY - Px(6, u), cardW, Px(58, u), infoLeft, infoRight);
            int priceTop = bestY + Px(10, u);
            int priceHeight = Px(44, u);
            bool cantAfford = false;
            int? price = isOwned
                ? null
                : ReadItemCostRange(in frame, u, infoLeft - Px(12, u), priceTop, cardX + cardW - infoLeft + Px(12, u), priceHeight, bestMatch.BaseCost, out cantAfford);

            var (rarity, eldritch) = DetectRarityBanner(in frame, infoLeft, bestY + imgH - Px(2, u), Math.Max(40, infoRight - infoLeft), Px(28, u));
            output.Add(new DetectedShelfItem(
                bestMatch.Key,
                ShelfOfferSlotKind.Component,
                price,
                isOwned,
                cantAfford,
                rarity,
                eldritch,
                colIndex,
                bestMatch.Score));

            y = bestY + imgH + Px(24, u);
        }
    }

    private void ScanExtraRecipes(
        in BgraFrame frame,
        double u,
        int leftX,
        int rightX,
        int topY,
        int bottomY,
        HeroPoolProfile? hero,
        List<DetectedShelfItem> output)
    {
        // .RecipeItem 宽 160u，图标 .RecipeItemImage 约 58x42
        int imgW = Px(58, u);
        int imgH = Px(42, u);
        int rowTop = Math.Clamp(topY, 0, frame.Height - imgH - 2);
        int rowBot = Math.Clamp(bottomY, rowTop + imgH, frame.Height);
        if (rightX - leftX < Px(180, u) || rowBot - rowTop < imgH)
            return;

        int midY = rowTop + (rowBot - rowTop - imgH) / 2;
        int x = leftX + Px(12, u);
        int xMax = rightX - Px(160, u);

        while (x <= xMax)
        {
            if (!HasGoldBorderAround(in frame, x - Px(6, u), midY - Px(6, u), Px(160, u), imgH + Px(12, u)))
            {
                x += Px(16, u);
                continue;
            }

            ShopShelfIconMatcher.IconMatch? best = null;
            int bestX = x;
            int bestY = midY;
            for (int cy = Math.Max(rowTop, midY - Px(10, u)); cy <= Math.Min(rowBot - imgH, midY + Px(10, u)); cy += Math.Max(2, Px(4, u)))
            {
                for (int cx = x; cx <= Math.Min(xMax, x + Px(14, u)); cx += Math.Max(2, Px(4, u)))
                {
                    var match = _matcher.MatchRegion(in frame, cx, cy, imgW, imgH, hero, allowGrayBought: false, itemsOnly: true);
                    if (match is not null && (best is null || match.Score > best.Score))
                    {
                        best = match;
                        bestX = cx;
                        bestY = cy;
                    }
                }
            }

            if (best is not null)
            {
                int? price = ReadItemCostRange(in frame, u, bestX + imgW, bestY - Px(4, u), Px(96, u), imgH + Px(10, u), best.BaseCost, out bool cantAfford);
                output.Add(new DetectedShelfItem(best.Key, ShelfOfferSlotKind.ExtraRecipe, price, false, cantAfford, DetectedAffixRarity.None, false, -1, best.Score));
                x = bestX + Px(156, u);
            }
            else
            {
                x += Px(24, u);
            }
        }
    }

    private void ScanSpecialsSection(
        in BgraFrame frame,
        double u,
        int specLeft,
        int topY,
        int specRight,
        int bottomY,
        HeroPoolProfile? hero,
        List<DetectedShelfItem> output)
    {
        if (specRight - specLeft < Px(200, u) || bottomY - topY < Px(120, u))
            return;

        // 1. 顶部的独立附魔卷轴区（#EnchantmentScrollsContainer）：通常占 topY..topY+175u，没有物品图，仅识品质和价格。
        int scrollBandBot = Math.Min(bottomY, topY + Px(175, u));
        var (scrollRarity, scrollEldritch) = DetectRarityBanner(in frame, specLeft + Px(8, u), topY + Px(18, u), specRight - specLeft - Px(16, u), Px(95, u));
        int? scrollPrice = ShopShelfDigitReader.ReadPriceWithCoinAnchor(in frame, specLeft + Px(8, u), topY + Px(18, u), specRight - specLeft - Px(16, u), scrollBandBot - topY, 50, 5000, out bool scrollCantAfford);
        if (scrollRarity != DetectedAffixRarity.None || scrollPrice.HasValue)
        {
            output.Add(new DetectedShelfItem("item_dark_carnival_enchantment_scroll", ShelfOfferSlotKind.EnchantmentScroll, scrollPrice, false, scrollCantAfford, scrollRarity, scrollEldritch, 99, 0.9f));
        }

        // 2. 限时特惠区（#LimitedTimeOffersContainer）：向下搜索 1..3 张特惠装备（63x46 或 49x36）或圆形纪念品（40x40）。
        int offerStartY = topY + Px(130, u);
        int imgX46 = specLeft + Px(12, u);
        int imgW46 = Px(63, u);
        int imgH46 = Px(46, u);
        int imgW36 = Px(49, u);
        int imgH36 = Px(36, u);
        int souvX = specLeft + Px(16, u);
        int souvSize = Px(40, u);

        int y = offerStartY;
        int minStep = Math.Max(4, Px(6, u));
        int scanEnd = Math.Min(frame.Height - imgH46 - 4, bottomY);

        while (y <= scanEnd)
        {
            if (!LooksLikeIconBlock(in frame, imgX46, y, imgW46, imgH46))
            {
                y += minStep;
                continue;
            }

            ShopShelfIconMatcher.IconMatch? best = null;
            int bestY = y;
            int bestH = imgH46;

            for (int cy = Math.Max(offerStartY, y - Px(4, u)); cy <= Math.Min(scanEnd, y + Px(12, u)); cy += Math.Max(2, Px(3, u)))
            {
                var m46 = _matcher.MatchRegion(in frame, imgX46, cy, imgW46, imgH46, hero, allowGrayBought: true, itemsOnly: true);
                if (m46 is not null && (best is null || m46.Score > best.Score))
                {
                    best = m46; bestY = cy; bestH = imgH46;
                }

                var m36 = _matcher.MatchRegion(in frame, imgX46, cy, imgW36, imgH36, hero, allowGrayBought: true, itemsOnly: true);
                if (m36 is not null && (best is null || m36.Score > best.Score))
                {
                    best = m36; bestY = cy; bestH = imgH36;
                }

                var mSouv = _matcher.MatchRegion(in frame, souvX, cy + Px(4, u), souvSize, souvSize, hero, allowGrayBought: true, souvenirsOnly: true, circularCrop: true);
                if (mSouv is not null && (best is null || mSouv.Score > best.Score))
                {
                    best = mSouv; bestY = cy; bestH = souvSize;
                }
            }

            if (best is null)
            {
                y += minStep;
                continue;
            }

            bool isBought = best.MatchedGrayscale || IsBoughtSpecialCard(in frame, specLeft + Px(8, u), bestY - Px(4, u), specRight - specLeft - Px(16, u), bestH + Px(24, u));
            int infoX = imgX46 + imgW46 + Px(4, u);
            int infoW = Math.Max(40, specRight - infoX);
            bool cantAfford = false;
            int? price = isBought
                ? null
                : ReadItemCostRange(in frame, u, infoX, bestY + Px(12, u), infoW, bestH + Px(26, u), best.BaseCost, out cantAfford);

            var (rarity, eldritch) = DetectRarityBanner(in frame, infoX, bestY + Px(10, u), Math.Max(40, infoW - Px(8, u)), Px(26, u));
            output.Add(new DetectedShelfItem(best.Key, ShelfOfferSlotKind.SpecialOffer, price, isBought, cantAfford, rarity, eldritch, 99, best.Score));

            y = bestY + bestH + Px(22, u);
        }
    }

    private int? ReadItemCostRange(
        in BgraFrame frame,
        double u,
        int x,
        int y,
        int w,
        int h,
        int baseCost,
        out bool cantAfford)
    {
        int minPrice = baseCost > 0 ? Math.Max(25, (int)Math.Floor(baseCost * 0.35)) : 50;
        int maxPrice = baseCost > 0 ? Math.Max(minPrice + 100, (int)Math.Ceiling(baseCost * 1.65)) : 12000;
        return ShopShelfDigitReader.ReadPriceWithCoinAnchor(in frame, x, y, w, h, minPrice, maxPrice, out cantAfford);
    }

    private static bool LooksLikeIconBlock(in BgraFrame frame, int rx, int ry, int rw, int rh)
    {
        int x0 = Math.Clamp(rx + 2, 0, frame.Width - 1);
        int y0 = Math.Clamp(ry + 2, 0, frame.Height - 1);
        int x1 = Math.Clamp(rx + rw - 2, x0 + 1, frame.Width);
        int y1 = Math.Clamp(ry + rh - 2, y0 + 1, frame.Height);
        if (x1 - x0 < 6 || y1 - y0 < 6) return false;

        int minL = 255, maxL = 0;
        int stepX = Math.Max(2, (x1 - x0) / 6);
        int stepY = Math.Max(2, (y1 - y0) / 5);
        for (int y = y0; y < y1; y += stepY)
        {
            int rowBase = y * frame.StrideBytes;
            for (int x = x0; x < x1; x += stepX)
            {
                int idx = rowBase + x * 4;
                int lum = (frame.Buffer[idx + 2] * 3 + frame.Buffer[idx + 1] * 6 + frame.Buffer[idx]) / 10;
                if (lum < minL) minL = lum;
                if (lum > maxL) maxL = lum;
            }
        }
        return (maxL - minL) >= 9;
    }

    private static bool HasGoldBorderAround(in BgraFrame frame, int rx, int ry, int rw, int rh)
    {
        int x0 = Math.Clamp(rx, 0, frame.Width - 1);
        int y0 = Math.Clamp(ry, 0, frame.Height - 1);
        int x1 = Math.Clamp(rx + rw, x0 + 1, frame.Width - 1);
        int y1 = Math.Clamp(ry + rh, y0 + 1, frame.Height - 1);

        int hits = 0;
        for (int x = x0; x <= x1; x += 3)
        {
            if (IsWarmGold(in frame, x, y0) || IsWarmGold(in frame, x, y0 + 1) || IsWarmGold(in frame, x, y1))
                hits++;
        }
        return hits >= 4;
    }

    private static bool IsWarmGold(in BgraFrame frame, int x, int y)
    {
        int idx = y * frame.StrideBytes + x * 4;
        byte b = frame.Buffer[idx];
        byte g = frame.Buffer[idx + 1];
        byte r = frame.Buffer[idx + 2];
        return r >= 155 && g >= 110 && b <= 95 && r - b >= 75;
    }

    private static bool IsOwnedComponentCard(in BgraFrame frame, double u, int cardX, int cardY, int cardW, int cardH, int infoLeft, int infoRight, int greenTopY = -1)
    {
        int x0 = Math.Clamp(cardX + Px(6, u), 0, frame.Width - 1);
        int y0 = Math.Clamp(cardY + Px(4, u), 0, frame.Height - 1);
        int x1 = Math.Clamp(cardX + cardW - Px(6, u), x0 + 1, frame.Width);
        int y1 = Math.Clamp(cardY + cardH - Px(4, u), y0 + 1, frame.Height);

        double lumSum = 0;
        int cnt = 0;
        for (int y = y0; y < y1; y += 3)
        {
            int rowBase = y * frame.StrideBytes;
            for (int x = x0; x < x1; x += 4)
            {
                int idx = rowBase + x * 4;
                lumSum += (frame.Buffer[idx + 2] * 3 + frame.Buffer[idx + 1] * 6 + frame.Buffer[idx]) / 10.0;
                cnt++;
            }
        }

        double avgLum = cnt > 0 ? lumSum / cnt : 100.0;
        // .OwnedItem 会设置 brightness: 0.15 并把 GoldLabel 替换为绿色 OWNED 标记；折扣绿标出现在亮卡上，故叠加亮度门槛避免误判。
        if (avgLum < 22.0)
            return true;
        if (avgLum >= 38.0)
            return false;

        int gx0 = Math.Clamp(infoLeft, 0, frame.Width - 1);
        int gx1 = Math.Clamp(infoRight, gx0 + 1, frame.Width);
        int gy0 = greenTopY >= 0 ? Math.Clamp(greenTopY, y0, y1 - 1) : y0;
        int greenText = 0;
        for (int y = gy0; y < y1; y += 2)
        {
            int rowBase = y * frame.StrideBytes;
            for (int x = gx0; x < gx1; x += 2)
            {
                int idx = rowBase + x * 4;
                byte b = frame.Buffer[idx], g = frame.Buffer[idx + 1], r = frame.Buffer[idx + 2];
                if (g >= 85 && g - r >= 25 && g - b >= 25)
                    greenText++;
            }
        }
        return greenText >= 10;
    }

    private static bool IsBoughtSpecialCard(in BgraFrame frame, int rx, int ry, int rw, int rh)
    {
        int x0 = Math.Clamp(rx, 0, frame.Width - 1);
        int y0 = Math.Clamp(ry, 0, frame.Height - 1);
        int x1 = Math.Clamp(rx + rw, x0 + 1, frame.Width);
        int y1 = Math.Clamp(ry + rh, y0 + 1, frame.Height);
        double lumSum = 0, satSum = 0;
        int cnt = 0;
        for (int y = y0; y < y1; y += 3)
        {
            int rowBase = y * frame.StrideBytes;
            for (int x = x0; x < x1; x += 4)
            {
                int idx = rowBase + x * 4;
                byte b = frame.Buffer[idx], g = frame.Buffer[idx + 1], r = frame.Buffer[idx + 2];
                lumSum += (r + g + b) / 3.0;
                satSum += Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
                cnt++;
            }
        }
        return cnt > 0 && lumSum / cnt < 55.0 && satSum / cnt < 10.0;
    }

    private static (DetectedAffixRarity Rarity, bool HasEldritch) DetectRarityBanner(in BgraFrame frame, int rx, int ry, int rw, int rh)
    {
        int x0 = Math.Clamp(rx, 0, frame.Width - 1);
        int y0 = Math.Clamp(ry, 0, frame.Height - 1);
        int x1 = Math.Clamp(rx + rw, x0 + 1, frame.Width);
        int y1 = Math.Clamp(ry + rh, y0 + 1, frame.Height);
        if (x1 - x0 < 12 || y1 - y0 < 6)
            return (DetectedAffixRarity.None, false);

        int splitX = x0 + (x1 - x0) / 2;
        int cLeg = 0, cRare = 0, cUncommon = 0, cCommon = 0, cEldritchRight = 0;

        for (int y = y0; y < y1; y += 2)
        {
            int rowBase = y * frame.StrideBytes;
            for (int x = x0; x < x1; x += 2)
            {
                int idx = rowBase + x * 4;
                byte b = frame.Buffer[idx], g = frame.Buffer[idx + 1], r = frame.Buffer[idx + 2];

                if (r >= 195 && g >= 175 && b >= 45 && b <= 135 && r - b >= 70 && g - b >= 55)
                    cLeg++;
                else if (r >= 100 && b >= 95 && r - g >= 24 && b - g >= 16)
                    cRare++;
                else if (b >= 110 && b - r >= 35 && b - g >= 10)
                    cUncommon++;
                else if (g >= 100 && g - r >= 22 && g - b >= 12)
                    cCommon++;
                else if (r >= 110 && r - g >= 40 && r - b >= 40 && x >= splitX)
                    cEldritchRight++;
            }
        }

        const int minHits = 6;
        DetectedAffixRarity rarity = DetectedAffixRarity.None;
        int best = minHits - 1;
        if (cLeg > best) { best = cLeg; rarity = DetectedAffixRarity.Legendary; }
        if (cRare > best) { best = cRare; rarity = DetectedAffixRarity.Rare; }
        if (cUncommon > best) { best = cUncommon; rarity = DetectedAffixRarity.Uncommon; }
        if (cCommon > best) { rarity = DetectedAffixRarity.Common; }

        bool hasEldritch = cEldritchRight >= minHits;
        return (rarity, hasEldritch);
    }

    private static int Px(int designPx, double u) => (int)Math.Round(designPx * u);
}

using System.Collections.Immutable;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MidwayOverlay.Services;

namespace MidwayOverlay.ViewModels;

public sealed record ShelfRow(Guid Id, string Name, string Availability, string Contents, string Advice, bool Sold)
{
    public string SoldLabel => Sold ? "撤销已售" : "标记已售";
    public bool HasContents => Contents.Length != 0;
    public bool HasAdvice => Advice.Length != 0;
}
public sealed record OfferAffixRow(int Index, string Label);

public sealed partial class BuildWorkspaceViewModel
{
    private readonly List<SeenOffer> _offers = [];
    private readonly List<SeenAffix> _offerAffixes = [];
    private static readonly TimeSpan ShelfLifetime = TimeSpan.FromSeconds(60);
    private readonly DispatcherTimer _shelfExpiry = new() { Interval = ShelfLifetime };
    private readonly TimeProvider _shelfClock;
    private long? _confirmedAt;
    private bool IsShelfFresh => _confirmedAt is long start && _shelfClock.GetElapsedTime(start) < ShelfLifetime;
    private ulong? _shelfMatchId;
    private string? _offerKey, _offerAffixKey;
    [ObservableProperty] private string _offerPrice = "";
    [ObservableProperty] private string _offerLevel = "";
    [ObservableProperty] private IReadOnlyList<ShelfRow> _shelfRows = [];
    [ObservableProperty] private IReadOnlyList<OfferAffixRow> _offerAffixRows = [];
    public bool HasOffers => _offers.Count != 0;
    public bool NoOffers => !HasOffers;
    internal IEnumerable<SeenOffer> FreshOffers => IsShelfFresh ? _offers.Where(o => !o.Sold) : [];
    public IEnumerable<string> FreshOfferItemKeys => FreshOffers.Select(o => o.Key);
    public bool ShelfNeedsConfirmation => !IsShelfFresh && _offers.Any(o => !o.Sold);
    public string OfferItemLabel => _offerKey is null ? "选择货架上的商品…" : _advisor.Label(_offerKey);
    public string OfferAffixLabel => _offerAffixKey is null ? "选择附带强化…" : _advisor.Label(_offerAffixKey);
    public bool IsStandaloneAffix => _offerKey is not null && _catalog.Find(_offerKey)?.Kind == "affix";
    public bool CanAddOfferAffix => !IsStandaloneAffix && _offerKey is not null;
    public bool ShowOfferLevel => IsStandaloneAffix || _offerAffixKey is not null;
    public string ShelfStatus => !HasOffers ? "尚未录入商品" : IsShelfFresh ? "本轮手动确认" : "上次录入 · 本轮待确认";
    public string ShelfSummary => !HasOffers ? "核对货架" : $"货架 · {_offers.Count} 件";

    private void RefreshShelfRows(Dictionary<string, string> hints)
    {
        var rows = new List<ShelfRow>();
        var liveHints = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var offer in _offers)
        {
            var reasons = !IsShelfFresh || offer.Sold || HeroMismatch || ActivePlan is null ? [] : _advisor.OfferReasons(offer, _advice, _live);
            string price = offer.Price is int p ? $"{p:N0} 金" : "价格待确认";
            string state = offer.Sold ? "已售" : !IsShelfFresh ? "上次录入" : offer.Price is int cost && _live.CurrentGold is int gold && gold < cost ? "金币不足" : "本轮手动确认";
            var affixes = string.Join("、", offer.Affixes.Select(a => _advisor.Label(a.Key) + (a.Level is int l ? $"（{l} 级）" : "（档位待确认）")));
            rows.Add(new(offer.Id, _advisor.Label(offer.Key), state + " · " + price, affixes, string.Join("；", reasons), offer.Sold));
            if (IsShelfFresh && !offer.Sold && reasons.Length > 0)
            {
                if (!liveHints.TryGetValue(offer.Key, out var list)) liveHints[offer.Key] = list = [];
                list.Add(state + " · " + string.Join("；", reasons.Take(2)));
            }
        }
        foreach (var kv in liveHints) hints[kv.Key] = string.Join("；", kv.Value.Distinct());
        ShelfRows = rows;
        foreach (var n in new[] { nameof(HasOffers), nameof(NoOffers), nameof(ShelfStatus), nameof(ShelfSummary), nameof(ShelfNeedsConfirmation) }) OnPropertyChanged(n);
        ShelfOffersChanged?.Invoke();
    }

    public event Action? ShelfOffersChanged;

    private void MarkFresh()
    {
        _confirmedAt = _shelfClock.GetTimestamp();
        _shelfExpiry.Stop();
        _shelfExpiry.Interval = ShelfLifetime;
        if (HasOffers) _shelfExpiry.Start();
    }
    private void InvalidateShelf() { _confirmedAt = null; _shelfExpiry.Stop(); }
    private void OnShelfExpired(object? sender, EventArgs e)
    {
        if (_confirmedAt is long start && ShelfLifetime - _shelfClock.GetElapsedTime(start) is var left && left > TimeSpan.Zero)
            _shelfExpiry.Interval = left;
        else CheckShelfExpiry();
    }
    internal void CheckShelfExpiry()
    {
        if (_confirmedAt.HasValue && !IsShelfFresh) { InvalidateShelf(); Refresh(); }
    }
    private void ClearShelfCore() { _offers.Clear(); _shelfMatchId = null; InvalidateShelf(); }
    [RelayCommand] private void ResetShelf() { ClearShelfCore(); Refresh(); Say("已清空上一轮货架。"); }
    [RelayCommand] private void ConfirmShelf() { MarkFresh(); Refresh(); Say("已确认以上商品仍在本轮货架。"); }
    internal void ToggleQuickOffer(string key)
    {
        if (!IsShelfFresh) ClearShelfCore();
        if (_offers.Any(o => o.Key == key && !o.Sold))
        {
            // 快选只切换是否在售，保留逐件录入的价格和强化，供工坊撤销已售。
            for (int i = 0; i < _offers.Count; i++)
                if (_offers[i].Key == key && !_offers[i].Sold) _offers[i] = _offers[i] with { Sold = true };
        }
        else
            _offers.Add(new(Guid.NewGuid(), key, [], null, false, QuickPick: true));
        _shelfMatchId = _live.MatchId;
        MarkFresh();
        Refresh();
    }
    [RelayCommand]
    private void ToggleSold(ShelfRow? row)
    {
        int i = _offers.FindIndex(o => o.Id == row?.Id); if (i < 0) return;
        _offers[i] = _offers[i] with { Sold = !_offers[i].Sold }; Refresh();
    }
    [RelayCommand] private void RemoveOffer(ShelfRow? row) { if (row is null) return; _offers.RemoveAll(x => x.Id == row.Id); if (!HasOffers) InvalidateShelf(); Refresh(); }
    [RelayCommand]
    private void NewOffer()
    {
        _offerKey = null; _offerAffixKey = null; _offerAffixes.Clear(); OfferPrice = ""; OfferLevel = "";
        NotifyOfferDraft(); Say(); Go(Page.Offer);
    }
    [RelayCommand] private void CancelOffer() { Say(); Go(Page.Shelf); }
    private void NotifyOfferDraft()
    {
        OfferAffixRows = _offerAffixes.Select((a, i) => new OfferAffixRow(i, _advisor.Label(a.Key) + (a.Level is int l ? $" · {l} 级" : " · 档位待确认"))).ToArray();
        foreach (var n in new[] { nameof(OfferItemLabel), nameof(OfferAffixLabel), nameof(IsStandaloneAffix), nameof(CanAddOfferAffix), nameof(ShowOfferLevel) }) OnPropertyChanged(n);
    }
    private bool ReadLevel(out int? value)
    {
        value = null; if (string.IsNullOrWhiteSpace(OfferLevel)) return true;
        if (int.TryParse(OfferLevel, out int n) && n is >= 1 and <= 99) { value = n; return true; }
        Say("档位请填 1 至 99 的整数；看不清时留空。", true); return false;
    }
    [RelayCommand]
    private void AddOfferAffix()
    {
        if (_offerAffixKey is null) { Say("请先选择看到的强化。", true); return; }
        if (!ReadLevel(out var level)) return;
        _offerAffixes.Add(new(_offerAffixKey, level)); _offerAffixKey = null; OfferLevel = ""; NotifyOfferDraft(); Say();
    }
    [RelayCommand]
    private void RemoveOfferAffix(OfferAffixRow? row)
    { if (row is not null && row.Index >= 0 && row.Index < _offerAffixes.Count) { _offerAffixes.RemoveAt(row.Index); NotifyOfferDraft(); } }
    [RelayCommand]
    private void CommitOffer()
    {
        if (_offerKey is null) { Say("请先选择在游戏商店看到的商品。", true); return; }
        int? price = null; if (!string.IsNullOrWhiteSpace(OfferPrice))
        {
            if (!int.TryParse(OfferPrice, out var n) || n < 0) { Say("价格请填非负整数；不确定时留空。", true); return; }
            price = n;
        }
        ImmutableArray<SeenAffix> affixes;
        if (IsStandaloneAffix)
        {
            if (!ReadLevel(out var level)) return;
            affixes = [new(_offerKey, level)];
        }
        else
        {
            if (_offerAffixKey is not null)
            {
                if (!ReadLevel(out var level)) return;
                _offerAffixes.Add(new(_offerAffixKey, level)); _offerAffixKey = null;
            }
            affixes = [.. _offerAffixes];
        }
        // 旧记录已失效时，新看到的一件商品不能替其他旧商品确认仍在售。
        if (!IsShelfFresh) ClearShelfCore();
        _shelfMatchId = _live.MatchId;
        // 首次详细录入补全快选占位；再次录入同名商品代表货架上的另一件。
        int quick = _offers.FindIndex(o => o.Key == _offerKey && o.QuickPick && !o.Sold);
        if (quick >= 0) _offers[quick] = _offers[quick] with { Affixes = affixes, Price = price, QuickPick = false };
        else _offers.Add(new(Guid.NewGuid(), _offerKey, affixes, price, false));
        MarkFresh(); Refresh();
        Say("已录入看到的商品。游戏商店刷新后请清空上一轮。"); Go(Page.Shelf);
    }
    public void Dispose() { _shelfExpiry.Stop(); _shelfExpiry.Tick -= OnShelfExpired; _workshop?.Dispose(); }
}

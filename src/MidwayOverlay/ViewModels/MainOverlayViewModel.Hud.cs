using Avalonia;
using MidwayOverlay.Models;
using MidwayOverlay.Services;

namespace MidwayOverlay.ViewModels;

public sealed partial class MainOverlayViewModel
{
    private void RestoreHudGroups(UserOverlayPrefs prefs)
    {
        var legacy = new PinnedHudGroupPrefs(prefs.PinnedEquipmentKeys, prefs.PinnedBonusRoundKey, prefs.PinnedHudX, prefs.PinnedHudY);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var saved in prefs.HudGroups is { Count: > 0 } groups ? groups : [legacy])
        {
            if (saved is null) continue;
            var group = NewHud(saved.X is int x && saved.Y is int y ? new(x, y) : null);
            group.EquipmentKeys.AddRange((saved.EquipmentKeys ?? []).Where(k => k is not null && _equipByKey.ContainsKey(k) && seen.Add(k)));
            if (PinnedBonusKey is null && BonusRounds.Any(b => b.Key == saved.BonusKey)) group.BonusKey = saved.BonusKey;
            HudGroups.Add(group);
        }
        if (HudGroups.Count == 0) HudGroups.Add(NewHud(null));
        RemoveEmptyGroups();
    }

    private PinnedHudViewModel NewHud(PixelPoint? position)
    {
        var group = new PinnedHudViewModel { Position = position, IsClickThroughLocked = IsClickThroughLocked,
            ToggleShortcut = Shortcuts.Hud.ToString(), Compact = Appearance.CompactHud };
        group.ConfigureCallbacks(
            key => { if (group.EquipmentKeys.Remove(key)) CommitHudChange(); },
            () => { group.BonusKey = null; CommitHudChange(); }, TogglePassThrough,
            () => { group.EquipmentKeys.Clear(); group.BonusKey = null; CommitHudChange(); },
            p => { if (p != group.Position) { group.Position = p; PersistPrefs(); } });
        return group;
    }

    // 只在松手时改变归属。保留最后一个空组作为下次钉住的目标，但不显示空窗。
    internal void MoveHudEntry(PinnedHudViewModel source, string key, PinnedHudViewModel? target, PixelPoint position)
    {
        if (IsClickThroughLocked || HudHidden || !HudGroups.Contains(source) || target == source ||
            (target is not null && !HudGroups.Contains(target))) return;
        bool bonus = source.BonusKey == key;
        if (!bonus && !source.EquipmentKeys.Contains(key)) return;
        if (target is null && source.EquipmentKeys.Count + (source.BonusKey is null ? 0 : 1) == 1)
        {
            source.RememberPosition(position);
            HudContentChanged?.Invoke();
            return;
        }
        if (target is null) { target = NewHud(position); HudGroups.Add(target); }
        if (bonus) { source.BonusKey = null; target.BonusKey = key; }
        else { source.EquipmentKeys.Remove(key); target.EquipmentKeys.Add(key); }
        CommitHudChange();
    }

    private void RemoveEmptyGroups()
    {
        foreach (var group in HudGroups.Where(g => g.EquipmentKeys.Count == 0 && g.BonusKey is null).ToArray())
            if (HudGroups.Count > 1) HudGroups.Remove(group);
    }

    private void CommitHudChange()
    {
        RemoveEmptyGroups();
        var keys = PinnedEquipmentKeys.ToHashSet(StringComparer.Ordinal);
        foreach (var card in _heroEquipmentCatalog) card.IsPinned = keys.Contains(card.Key);
        foreach (var bonus in BonusRounds) bonus.IsPinned = bonus.Key == PinnedBonusKey;
        Encounters.SyncPinnedBonusKey(PinnedBonusKey);
        RefreshPinnedAndShelfFeedback();
        if (IsShopShelfOpen) RebuildShopShelfQuickCandidates();
        PersistPrefs();
    }

    private void SyncPinnedHud()
    {
        foreach (var group in HudGroups)
        {
            List<EquipmentCardViewModel> desired = [];
            foreach (var key in group.EquipmentKeys)
            {
                var card = _heroEquipmentCatalog.FirstOrDefault(c => c.Key == key) ?? _otherPinnedCards.GetValueOrDefault(key);
                if (card is not null) desired.Add(card);
            }
            bool sameRecipes = group.PinnedRecipes.Count == desired.Count &&
                desired.Select((card, i) => (card, existing: group.PinnedRecipes[i]))
                    .All(pair => pair.existing.Key == pair.card.Key &&
                                 ReferenceEquals(pair.existing.Components, pair.card.Components) &&
                                 pair.existing.SourceBadge == pair.card.SourceBadge);
            if (sameRecipes)
            {
                for (int i = 0; i < desired.Count; i++)
                {
                    var card = desired[i];
                    _pinnedStatuses.TryGetValue(card.Key, out var status);
                    group.PinnedRecipes[i].RemainingGoldText = card.RemainingGoldText;
                    group.PinnedRecipes[i].CanAffordNow = card.CanAffordNow;
                    group.PinnedRecipes[i].IsOwnedComplete = status?.IsOwnedComplete ?? false;
                    group.PinnedRecipes[i].ShopAlertText = status?.Kind is PinnedMatchKind.WholeItemInShop or PinnedMatchKind.ComponentInShop ? status.AlertText : string.Empty;
                    group.PinnedRecipes[i].IsWholeInShop = status?.IsWholeInShop ?? false;
                }
            }
            else
            {
                group.PinnedRecipes.Clear();
                foreach (var card in desired)
                {
                    _pinnedStatuses.TryGetValue(card.Key, out var status);
                    string alert = status?.Kind is PinnedMatchKind.WholeItemInShop or PinnedMatchKind.ComponentInShop ? status.AlertText : string.Empty;
                    group.PinnedRecipes.Add(new(card.Key, card.Name, card.SourceBadge, card.Icon,
                        card.Components, card.RemainingGoldText, card.CanAffordNow,
                        status?.IsOwnedComplete ?? false, alert, status?.IsWholeInShop ?? false));
                }
            }
            var bonus = BonusRounds.FirstOrDefault(b => b.Key == group.BonusKey);
            if (bonus is null)
            {
                if (group.PinnedBonus is not null) group.PinnedBonus = null;
            }
            else if (group.PinnedBonus?.Key != bonus.Key)
            {
                group.PinnedBonus = new(bonus.Key, bonus.Name, $"{bonus.ActBadge} · {bonus.DurationText}",
                    bonus.Objective, bonus.Entry.HudBullets ?? bonus.Rules.Take(2).ToArray());
            }
            group.NotifyCollectionsChanged();
        }
        if (!HasPinnedContent) HudHidden = false;
        OnPropertyChanged(nameof(HasPinnedContent));
        HudContentChanged?.Invoke();
    }
}

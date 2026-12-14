using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

/// <summary>工坊和目标编辑共用的可选范围。查询图鉴、导入旧方案和记录货架不受此限制。</summary>
internal sealed class BuildHeroPool
{
    private readonly HashSet<string> _equipment;
    private readonly HashSet<string> _souvenirKeys;
    private readonly HashSet<string> _affixKeys;
    private readonly HeroPoolProfile _hero;

    public BuildHeroPool(OverlayDataPack pack, HeroPoolProfile hero)
    {
        _hero = hero;
        _equipment = [.. hero.ShopItems, .. hero.Antiques, .. hero.ExtraAntiques.Select(a => a.Key),
            .. hero.LtoAntiques ?? [], .. pack.Equipment.Where(e => e.IsLto).Select(e => e.Key)];
        _souvenirKeys = SouvenirKeys(pack).Where(p => HasSouvenir(p.Key)).Select(p => p.Value).ToHashSet();
        _affixKeys = (pack.WebAffixes ?? []).Where(CanSocket).SelectMany(a => a.ActivityKeys ?? []).ToHashSet();
    }

    public bool CanEquip(EquipmentEntry item) =>
        _equipment.Contains(item.Key) && BuildWorkshopCalculator.IsEquippableInBuild(item);

    public bool HasSouvenir(string id) =>
        _hero.SouvenirPool?.Contains(id) == true || _hero.FlexSouvenirPool?.Contains(id) == true;

    public bool CanSocket(WebAffixEntry a) => a.Category switch
    {
        "hero_skill" => a.Hero == _hero.Name,
        "souvenir_affix" => BuildWorkshopCalculator.IsHeroInSouvenirAffixPool(a, _hero),
        "item_socket" or "event" or "eldritch" => true,
        _ => false
    };

    public bool CanTarget(BuildGoalKind kind, string key) => kind switch
    {
        BuildGoalKind.Equipment => _equipment.Contains(key),
        BuildGoalKind.Souvenir => _souvenirKeys.Contains(key),
        BuildGoalKind.Affix => _affixKeys.Contains(key),
        BuildGoalKind.Upgrade => true,
        _ => false
    };

    // 图鉴用 se-*，战报和手工目标用客户端键。旧图鉴只含图标键，两份字典按同一资源匹配。
    public static Dictionary<string, string> SouvenirKeys(OverlayDataPack pack)
    {
        var keys = (pack.ActivityDefinitions?.Entries ?? []).Where(e => e.Kind == "souvenir" && !string.IsNullOrEmpty(e.IconKey))
            .ToDictionary(e => e.IconKey!, e => e.Key);
        var result = new Dictionary<string, string>();
        foreach (var s in pack.Souvenirs ?? [])
        {
            if (!string.IsNullOrEmpty(s.ClientKey)) result[s.Id] = s.ClientKey;
            else if (keys.TryGetValue(s.IconKey, out var key)) result[s.Id] = key;
        }
        return result;
    }
}

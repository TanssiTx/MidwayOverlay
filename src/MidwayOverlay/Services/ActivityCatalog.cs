using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

/// <summary>客户端版本化字典，与 OpenDota 的英雄、物品和活动内部键对应。</summary>
public sealed class ActivityCatalog
{
    private readonly Dictionary<string, ActivityDefinition> _byKey;
    private readonly Dictionary<int, ActivityDefinition> _byItemId;
    private readonly Dictionary<int, ActivityDefinition> _byHeroId;
    public IReadOnlyList<ActivityDefinition> Entries { get; }
    public string Build { get; }

    internal static IReadOnlyDictionary<string, string> ExtraIcons { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

    internal int? HeroIdForKey(string? key) => Find(key) is { Kind: "hero", Id: > 0 } hero ? hero.Id : null;

    public ActivityCatalog(OverlayDataPack pack)
    {
        var data = pack.ActivityDefinitions
            ?? throw new InvalidDataException("资料包缺少活动物品字典。");
        Build = data.Build;
        _byKey = data.Entries.ToDictionary(e => e.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var affix in pack.WebAffixes ?? [])
            foreach (var key in affix.ActivityKeys ?? [])
                if (_byKey.TryGetValue(key, out var def) && string.IsNullOrEmpty(def.IconKey) && !string.IsNullOrEmpty(affix.IconKey))
                    _byKey[key] = def with { IconKey = affix.IconKey };
        foreach (var e in pack.Equipment)
        {
            _byKey.TryGetValue(e.Key, out var def);
            var stats = string.Join("；", e.Stats.Select(s => $"{s.Label} {s.DisplayValue}"));
            var details = new[] { stats }.Concat(e.Abilities.Select(a => $"{a.Heading}：{a.Body}")).Concat(e.Notes);
            _byKey[e.Key] = new(e.Key, e.Name, "equipment", def?.Id, [], null,
                string.Join("\n", details.Where(s => !string.IsNullOrWhiteSpace(s))), e.IconKey, def?.Properties);
        }
        Entries = _byKey.Values.ToArray();
        _byHeroId = Entries.Where(e => e.Kind == "hero" && e.Id.HasValue).ToDictionary(e => e.Id!.Value);
        _byItemId = Entries.Where(e => (e.Kind is "equipment" or "souvenir" or "otherItem") && e.Id.HasValue)
            .ToDictionary(e => e.Id!.Value);
    }

    public ActivityDefinition? Find(string? key) => key is null ? null : _byKey.GetValueOrDefault(key);
    public ActivityDefinition? FindItem(int id) => _byItemId.GetValueOrDefault(id);
    public string Label(string? key) => Find(key)?.Name ?? "尚未收录";
    public string? HeroKey(int id) => _byHeroId.GetValueOrDefault(id)?.Key;
    public string HeroName(int id) => _byHeroId.GetValueOrDefault(id)?.Name ?? "未识别英雄";
}

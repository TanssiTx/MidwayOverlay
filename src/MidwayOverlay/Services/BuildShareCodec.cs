using System.Buffers;
using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

public sealed record DecodedBuildShare(
    HeroPoolProfile Hero,
    BuildLoadout Loadout,
    string Revision,
    bool RevisionMismatch);

public static partial class BuildShareCodec
{
    public static string GuideUrl => ServiceEndpoints.Current.Guide.AbsoluteUri;
    private const int ShareVersion = 1;
    private static readonly HashSet<string> AllowedCategories =
        ["hero_skill", "souvenir_affix", "item_socket", "event", "eldritch"];

    public static string CurrentRevision(OverlayDataPack pack) =>
        $"{pack.SourceBuildId}/{(string.IsNullOrWhiteSpace(pack.HeroStatsBuildId) ? pack.SourceBuildId : pack.HeroStatsBuildId)}";

    public static string PackBuildCode(OverlayDataPack pack, HeroPoolProfile hero, BuildLoadout loadout)
    {
        var buffer = new ArrayBufferWriter<byte>(512);
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartArray();
            w.WriteNumberValue(ShareVersion);
            w.WriteStringValue(CurrentRevision(pack));
            w.WriteStringValue(hero.Slug);
            w.WriteNumberValue(Math.Clamp(loadout.Level, 1, BuildWorkshopCalculator.MaxHeroLevel));
            w.WriteStartArray();
            for (int i = 0; i < BuildWorkshopCalculator.MaxBuildSlots; i++)
            {
                var slot = i < loadout.Slots.Length ? loadout.Slots[i] : null;
                if (slot is null)
                {
                    w.WriteNullValue();
                    continue;
                }
                w.WriteStartArray();
                w.WriteStringValue(slot.ItemKey);
                w.WriteStartArray();
                int count = Math.Clamp(slot.Sockets.IsDefault ? slot.MaxSockets : slot.Sockets.Length, 1, BuildWorkshopCalculator.MaxItemSockets);
                for (int k = 0; k < count; k++)
                {
                    var sock = !slot.Sockets.IsDefault && k < slot.Sockets.Length ? slot.Sockets[k] : null;
                    if (sock is null)
                    {
                        w.WriteNullValue();
                    }
                    else
                    {
                        w.WriteStartArray();
                        w.WriteStringValue(sock.AffixId);
                        w.WriteNumberValue(Math.Clamp(sock.Tier, 1, BuildWorkshopCalculator.MaxAffixTier));
                        w.WriteEndArray();
                    }
                }
                w.WriteEndArray();
                w.WriteEndArray();
            }
            w.WriteEndArray();
            w.WriteEndArray();
        }
        return Convert.ToBase64String(buffer.WrittenSpan).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    public static string PackBuildLink(OverlayDataPack pack, HeroPoolProfile hero, BuildLoadout loadout)
    {
        var link = $"{GuideUrl}#view=builder&b={PackBuildCode(pack, hero, loadout)}";
        if (loadout.SouvenirIds is { Length: > 0 } ids)
            link += "&sv=" + Uri.EscapeDataString(string.Join(",", ids));
        return link + (loadout.TreeMode switch
        {
            "full" => "&tm=full",
            "custom" => "&tm=custom&td=" + loadout.TreeDepths,
            _ => ""
        });
    }

    public static bool TryUnpackBuildLink(string? rawInput, OverlayDataPack pack, out DecodedBuildShare? decoded, out string error)
    {
        decoded = null;
        error = "";
        string input = (rawInput ?? "").Trim();
        if (input.Length > 12288) { error = "分享链接过长。"; return false; }
        int sep = input.IndexOf('#');
        if (sep < 0) sep = input.IndexOf('?');
        var parts = input[(sep + 1)..].Split('&');
        string? Read(string key) => parts.FirstOrDefault(p => p.StartsWith(key + "=", StringComparison.Ordinal)) is { } part
            ? Uri.UnescapeDataString(part[(key.Length + 1)..]) : null;
        string code = Read("b")?.Trim() ?? input;
        if (code.Length == 0 || code.Length > 8192 || !Base64UrlRegex().IsMatch(code))
        {
            error = "分享码为空、过长或已损坏。";
            return false;
        }

        byte[] bytes;
        try
        {
            string padded = code.Replace('-', '+').Replace('_', '/');
            int rem = padded.Length % 4;
            if (rem == 2) padded += "==";
            else if (rem == 3) padded += "=";
            else if (rem == 1) { error = "分享码不完整，请重新复制整条链接。"; return false; }
            bytes = Convert.FromBase64String(padded);
            _ = new UTF8Encoding(false, true).GetString(bytes);
        }
        catch
        {
            error = "分享码不完整，请重新复制整条链接。";
            return false;
        }

        JsonDocument doc;
        try { doc = JsonDocument.Parse(bytes); }
        catch { error = "分享码不完整，请重新复制整条链接。"; return false; }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() < 1 ||
                root[0].ValueKind != JsonValueKind.Number || !root[0].TryGetInt32(out int ver) || ver != ShareVersion)
            {
                error = "当前图鉴不支持此版本的分享码。";
                return false;
            }

            if (root.GetArrayLength() != 5 ||
                root[1].ValueKind != JsonValueKind.String ||
                root[2].ValueKind != JsonValueKind.String ||
                root[3].ValueKind != JsonValueKind.Number || !root[3].TryGetInt32(out int level) ||
                level is < 1 or > BuildWorkshopCalculator.MaxHeroLevel ||
                root[4].ValueKind != JsonValueKind.Array || root[4].GetArrayLength() != BuildWorkshopCalculator.MaxBuildSlots)
            {
                error = "分享方案中的英雄、等级或装备栏无法识别。";
                return false;
            }

            string revision = root[1].GetString() ?? "";
            string slug = root[2].GetString() ?? "";
            if (!RevisionRegex().IsMatch(revision))
            {
                error = "分享方案中的英雄、等级或装备栏无法识别。";
                return false;
            }

            var hero = pack.Heroes.FirstOrDefault(h => string.Equals(h.Slug, slug, StringComparison.Ordinal));
            if (hero is null)
            {
                error = "分享方案中的英雄、等级或装备栏无法识别。";
                return false;
            }

            var equipByKey = pack.Equipment.ToDictionary(e => e.Key, StringComparer.Ordinal);
            var affixById = (pack.WebAffixes ?? []).ToDictionary(a => a.Id, StringComparer.Ordinal);
            var slots = ImmutableArray.CreateBuilder<BuildSlotConfig?>(BuildWorkshopCalculator.MaxBuildSlots);

            foreach (var slotEl in root[4].EnumerateArray())
            {
                if (slotEl.ValueKind == JsonValueKind.Null)
                {
                    slots.Add(null);
                    continue;
                }
                if (slotEl.ValueKind != JsonValueKind.Array || slotEl.GetArrayLength() != 2 ||
                    slotEl[0].ValueKind != JsonValueKind.String ||
                    slotEl[1].ValueKind != JsonValueKind.Array)
                {
                    error = "分享方案含未收录或不可穿戴的装备，或孔位无效，未载入草稿。";
                    return false;
                }

                string itemKey = slotEl[0].GetString() ?? "";
                int sockCount = slotEl[1].GetArrayLength();
                if (!equipByKey.TryGetValue(itemKey, out var eq) ||
                    !BuildWorkshopCalculator.IsEquippableInBuild(eq) ||
                    sockCount is < 1 or > BuildWorkshopCalculator.MaxItemSockets)
                {
                    error = "分享方案含未收录或不可穿戴的装备，或孔位无效，未载入草稿。";
                    return false;
                }

                var socks = ImmutableArray.CreateBuilder<BuildSocketEntry?>(sockCount);
                foreach (var aEl in slotEl[1].EnumerateArray())
                {
                    if (aEl.ValueKind == JsonValueKind.Null)
                    {
                        socks.Add(null);
                        continue;
                    }
                    if (aEl.ValueKind != JsonValueKind.Array || aEl.GetArrayLength() != 2 ||
                        aEl[0].ValueKind != JsonValueKind.String ||
                        aEl[1].ValueKind != JsonValueKind.Number || !aEl[1].TryGetInt32(out int tier))
                    {
                        error = "分享方案含未收录的强化或无效档位。";
                        return false;
                    }

                    string affixId = aEl[0].GetString() ?? "";
                    if (!affixById.TryGetValue(affixId, out var affix) ||
                        !AllowedCategories.Contains(affix.Category) ||
                        tier is < 1 or > BuildWorkshopCalculator.MaxAffixTier)
                    {
                        error = "分享方案含未收录的强化或无效档位。";
                        return false;
                    }
                    if (!BuildWorkshopCalculator.IsTierAllowed(affix, tier))
                    {
                        error = "分享方案含不允许的强化档位，未载入草稿。";
                        return false;
                    }
                    socks.Add(new BuildSocketEntry(affixId, tier));
                }

                slots.Add(new BuildSlotConfig(itemKey, sockCount, socks.MoveToImmutable()));
            }

            var loadout = new BuildLoadout(level, slots.MoveToImmutable(),
                Read("sv") is { Length: > 0 } sv ? [.. sv.Split(',')] : null, Read("tm"), Read("td"));
            if (!loadout.ValidExtras() || loadout.SouvenirIds?.Any(id => !(pack.Souvenirs ?? []).Any(s => s.Id == id)) == true)
            {
                error = "分享链接中的纪念品或永久升级进度无效。";
                return false;
            }
            decoded = new DecodedBuildShare(hero, loadout, revision, !string.Equals(revision, CurrentRevision(pack), StringComparison.Ordinal));
            return true;
        }
    }

    public static ImmutableArray<BuildGoal> DeriveGoalsFromLoadout(OverlayDataPack pack, ActivityCatalog catalog, BuildLoadout loadout)
    {
        var affixById = (pack.WebAffixes ?? []).ToDictionary(a => a.Id, StringComparer.Ordinal);
        var counts = new Dictionary<(BuildGoalKind Kind, string Key, int Level, string? Carrier), int>();

        void Add(BuildGoalKind kind, string key, int level = 1, string? carrier = null)
        {
            if (string.IsNullOrWhiteSpace(key)) return;
            var k = (kind, key, level, carrier);
            counts[k] = counts.GetValueOrDefault(k) + 1;
        }

        foreach (var slot in loadout.Slots)
        {
            if (slot is null || string.IsNullOrWhiteSpace(slot.ItemKey)) continue;
            Add(BuildGoalKind.Equipment, slot.ItemKey);
            foreach (var sock in slot.Sockets)
            {
                if (sock is null || !affixById.TryGetValue(sock.AffixId, out var affix)) continue;
                string? actKey = affix.ActivityKeys?.FirstOrDefault(k => catalog.Find(k) is not null)
                                 ?? affix.ActivityKeys?.FirstOrDefault();
                if (!string.IsNullOrEmpty(actKey))
                    Add(BuildGoalKind.Affix, actKey, Math.Clamp(sock.Tier, 1, BuildWorkshopCalculator.MaxAffixTier), slot.ItemKey);
            }
        }

        if (loadout.SouvenirIds is { Length: > 0 } ids)
        {
            var keys = BuildHeroPool.SouvenirKeys(pack);
            foreach (var id in ids)
                if (keys.TryGetValue(id, out var key)) Add(BuildGoalKind.Souvenir, key);
        }
        var goals = ImmutableArray.CreateBuilder<BuildGoal>(counts.Count);
        foreach (var (k, qty) in counts)
            goals.Add(new BuildGoal(k.Kind, [k.Key], qty, k.Level, k.Carrier));
        return goals.MoveToImmutable();
    }

    internal static BuildPlan CleanPlan(OverlayDataPack pack,ActivityCatalog catalog,BuildPlan source)
    {
        var costs=pack.NpcDeals.Where(n=>!string.IsNullOrWhiteSpace(n.Penalty)).Select(n=>n.Key).ToHashSet(StringComparer.Ordinal);
        var badSockets=(pack.WebAffixes??[]).Where(a=>a.Category=="eldritch" || a.Category=="event" && costs.Contains(a.Id)).ToArray();
        var ids=badSockets.Select(a=>a.Id).ToHashSet(StringComparer.Ordinal);
        var keys=badSockets.SelectMany(a=>a.ActivityKeys??[]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Negative(string key)=>ids.Contains(key) || keys.Contains(key) || key.StartsWith("item_dark_carnival_affix_eldritch_",StringComparison.OrdinalIgnoreCase) ||
            string.Equals(catalog.Find(key)?.Pool,"Eldritch",StringComparison.OrdinalIgnoreCase);
        var goals=source.Goals.Select(g=>g.Kind==BuildGoalKind.Affix ? g with { Keys=[..g.Keys.Where(k=>!Negative(k))] } : g)
            .Where(g=>g.Keys.Length>0).ToImmutableArray();
        if(goals.Length==0) throw new InvalidDataException("移除负面强化后没有可保存的目标。");
        var loadout=source.Loadout is { } l ? l with { Slots=[..l.Slots.Select(s=>s is null ? null : s with {
            Sockets=[..s.Sockets.Select(a=>a is not null && ids.Contains(a.AffixId) ? null : a)] })] } : null;
        return source with { Id=Guid.NewGuid().ToString("N"),Revision=1,Name=source.Name[..Math.Min(source.Name.Length,58)]+" · 纯净版",
            Origin=null,Goals=goals,Loadout=loadout };
    }

    internal static BuildPlan PlanFromReport(OverlayDataPack pack,ActivityCatalog catalog,MatchPlayer player,string? heroKey,string name,out string note)
    {
        var goals = new Dictionary<(BuildGoalKind Kind, string Key, int Level, string? Carrier), int>();
        void Add(BuildGoalKind kind, string key, int level = 1, string? carrier = null)
        {
            if (string.IsNullOrEmpty(key) || kind != BuildGoalKind.Upgrade && catalog.Find(key) is null && !pack.Equipment.Any(e => e.Key == key)) return;
            var k = (kind, key, level, carrier); goals[k] = goals.GetValueOrDefault(k) + 1;
        }
        foreach (var item in player.Items)
        {
            var key = !string.IsNullOrEmpty(item.Key) ? item.Key : item.ItemId is int id ? catalog.FindItem(id)?.Key : null;
            if (key is null || key == "item_dark_carnival_souvenir_activator") continue;
            Add(item.IsSouvenir ? BuildGoalKind.Souvenir : BuildGoalKind.Equipment, key);
            foreach (var aff in item.Affixes ?? []) Add(BuildGoalKind.Affix, aff.Key, aff.Level ?? 1, key);
        }

        if (player.HasScepter == true) Add(BuildGoalKind.Upgrade, BuildAdvisor.Scepter);
        if (player.HasShard == true) Add(BuildGoalKind.Upgrade, BuildAdvisor.Shard);
        var loadout = BuildLoadoutFromReport(pack,catalog,player,out note);
        return new(Guid.NewGuid().ToString("N"),1,name,heroKey,[..goals.Select(pair=>new BuildGoal(pair.Key.Kind,[pair.Key.Key],pair.Value,pair.Key.Level,pair.Key.Carrier))],loadout);
    }

    public static BuildLoadout? BuildLoadoutFromReport(OverlayDataPack pack, ActivityCatalog catalog, MatchPlayer player, out string note)
    {
        var equipByKey = pack.Equipment.ToDictionary(e => e.Key, StringComparer.Ordinal);
        var actKeyToAffix = new Dictionary<string, WebAffixEntry>(StringComparer.Ordinal);
        foreach (var a in pack.WebAffixes ?? [])
        {
            foreach (string ak in a.ActivityKeys ?? [])
                actKeyToAffix.TryAdd(ak, a);
        }

        var slots = new BuildSlotConfig?[BuildWorkshopCalculator.MaxBuildSlots];
        var mainItems = (player.Items ?? [])
            .Where(i => !i.IsSouvenir && i.Slot is >= 0 and < BuildWorkshopCalculator.MaxBuildSlots)
            .OrderBy(i => i.Slot)
            .ToArray();

        bool any = false;
        int skippedItems = 0, skippedAffixes = 0, attached = 0;
        foreach (var item in mainItems)
        {
            string? key = !string.IsNullOrEmpty(item.Key)
                ? item.Key
                : item.ItemId is int id ? catalog.FindItem(id)?.Key : null;
            if (string.IsNullOrEmpty(key) || !equipByKey.TryGetValue(key, out var eq) || !BuildWorkshopCalculator.IsEquippableInBuild(eq))
                { skippedItems++; continue; }

            int targetSlot = item.Slot is >= 0 and < BuildWorkshopCalculator.MaxBuildSlots && slots[item.Slot] is null
                ? item.Slot
                : Array.FindIndex(slots, s => s is null);
            if (targetSlot < 0) { skippedItems++; continue; }

            int realSockets = BuildWorkshopCalculator.GetDefaultSocketCount(key, equipByKey);
            var socketList = new List<BuildSocketEntry?>();
            // Web 工坊按记录顺序放入主强化。附属邪异保留在战报中，不另占一孔。
            foreach (var aff in (item.Affixes ?? []).OrderBy(a => a.RecordIndex))
            {
                if (!string.IsNullOrEmpty(aff.EldritchKey)) attached++;
                if (socketList.Count < BuildWorkshopCalculator.MaxItemSockets && actKeyToAffix.TryGetValue(aff.Key, out var wa))
                {
                    int tier = BuildWorkshopCalculator.NormalizeTier(wa, aff.Level ?? 1);
                    socketList.Add(new BuildSocketEntry(wa.Id, tier));
                }
                else skippedAffixes++;
            }

            int maxSockets = Math.Clamp(Math.Max(realSockets, socketList.Count), 1, BuildWorkshopCalculator.MaxItemSockets);
            while (socketList.Count < maxSockets) socketList.Add(null);

            slots[targetSlot] = new BuildSlotConfig(key, maxSockets, [.. socketList]);
            any = true;
        }

        List<string> details = [];
        if (skippedItems > 0) details.Add($"{skippedItems} 件未能放入的装备");
        if (skippedAffixes > 0) details.Add($"{skippedAffixes} 条未匹配或超过八孔的强化");
        if (attached > 0) details.Add($"{attached} 条附属邪异");
        note = details.Count == 0 ? "" : string.Join("、", details) + "保留在原战报，不计入六格模拟。";
        var souvenirs = SouvenirIds(pack, (player.Items ?? []).Where(i => i.IsSouvenir)
            .Select(i => !string.IsNullOrEmpty(i.Key) ? i.Key : i.ItemId is int id ? catalog.FindItem(id)?.Key : null));
        if (!any && souvenirs is null) return null;
        int level = Math.Clamp(player.Level ?? 1, 1, BuildWorkshopCalculator.MaxHeroLevel);
        return new BuildLoadout(level, [.. slots], souvenirs);
    }

    private static ImmutableArray<string>? SouvenirIds(OverlayDataPack pack, IEnumerable<string?> keys)
    {
        var mapping = BuildHeroPool.SouvenirKeys(pack).ToDictionary(p => p.Value, p => p.Key);
        var ids = keys.OfType<string>().Where(mapping.ContainsKey).Select(k => mapping[k])
            .Distinct().Take(BuildLoadout.MaxSouvenirs).ToImmutableArray();
        return ids.IsEmpty ? null : ids;
    }

    public static BuildLoadout BuildLoadoutFromPlan(OverlayDataPack pack, BuildPlan plan)
    {
        var souvenirs = plan.Loadout?.SouvenirIds ??
            SouvenirIds(pack, plan.Goals.Where(g => g.Kind == BuildGoalKind.Souvenir).Select(g => g.Keys.FirstOrDefault()));
        if (plan.Loadout is { } existing) return existing with { SouvenirIds = souvenirs };

        var equipByKey = pack.Equipment.ToDictionary(e => e.Key, StringComparer.Ordinal);
        var actKeyToAffix = new Dictionary<string, WebAffixEntry>(StringComparer.Ordinal);
        foreach (var a in pack.WebAffixes ?? [])
        {
            foreach (string ak in a.ActivityKeys ?? [])
                actKeyToAffix.TryAdd(ak, a);
        }

        var slotItems = new List<(string ItemKey, List<BuildSocketEntry?> Sockets)>();
        foreach (var g in plan.Goals)
        {
            if (g.Kind != BuildGoalKind.Equipment) continue;
            string? eqKey = g.Keys.FirstOrDefault(k => equipByKey.TryGetValue(k, out var eq) && BuildWorkshopCalculator.IsEquippableInBuild(eq));
            if (eqKey is null) continue;
            for (int q = 0; q < g.Quantity && slotItems.Count < BuildWorkshopCalculator.MaxBuildSlots; q++)
                slotItems.Add((eqKey, []));
        }

        foreach (var g in plan.Goals)
        {
            if (g.Kind != BuildGoalKind.Affix) continue;
            WebAffixEntry? wa = g.Keys.Select(k => actKeyToAffix.GetValueOrDefault(k)).FirstOrDefault(x => x is not null);
            if (wa is null) continue;
            int tier = BuildWorkshopCalculator.NormalizeTier(wa, g.MinLevel);
            for (int q = 0; q < g.Quantity; q++)
            {
                int idx = !string.IsNullOrEmpty(g.CarrierKey)
                    ? slotItems.FindIndex(s => s.ItemKey == g.CarrierKey && s.Sockets.Count < BuildWorkshopCalculator.GetDefaultSocketCount(s.ItemKey, equipByKey))
                    : slotItems.FindIndex(s => s.Sockets.Count < BuildWorkshopCalculator.GetDefaultSocketCount(s.ItemKey, equipByKey));
                if (idx < 0)
                {
                    idx = !string.IsNullOrEmpty(g.CarrierKey)
                        ? slotItems.FindIndex(s => s.ItemKey == g.CarrierKey && s.Sockets.Count < BuildWorkshopCalculator.MaxItemSockets)
                        : slotItems.FindIndex(s => s.Sockets.Count < BuildWorkshopCalculator.MaxItemSockets);
                }
                if (idx < 0 && !string.IsNullOrEmpty(g.CarrierKey) &&
                    equipByKey.TryGetValue(g.CarrierKey, out var ceq) && BuildWorkshopCalculator.IsEquippableInBuild(ceq) &&
                    slotItems.Count < BuildWorkshopCalculator.MaxBuildSlots)
                {
                    slotItems.Add((g.CarrierKey, []));
                    idx = slotItems.Count - 1;
                }
                if (idx >= 0) slotItems[idx].Sockets.Add(new BuildSocketEntry(wa.Id, tier));
            }
        }

        var slots = new BuildSlotConfig?[BuildWorkshopCalculator.MaxBuildSlots];
        for (int i = 0; i < slotItems.Count; i++)
        {
            var (itemKey, socks) = slotItems[i];
            int realSockets = BuildWorkshopCalculator.GetDefaultSocketCount(itemKey, equipByKey);
            int maxSockets = Math.Clamp(Math.Max(realSockets, socks.Count), 1, BuildWorkshopCalculator.MaxItemSockets);
            while (socks.Count < maxSockets) socks.Add(null);
            slots[i] = new BuildSlotConfig(itemKey, maxSockets, [.. socks]);
        }
        return new BuildLoadout(1, [.. slots], souvenirs);
    }

    [GeneratedRegex(@"^[A-Za-z0-9_-]+$")]
    private static partial Regex Base64UrlRegex();

    [GeneratedRegex(@"^\d+\/\d+$")]
    private static partial Regex RevisionRegex();
}

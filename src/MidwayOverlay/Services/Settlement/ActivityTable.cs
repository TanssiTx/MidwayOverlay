using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

internal static class ActivityTable
{
    internal const int MaxBytes = 2 * 1024 * 1024;
    internal const int EventId = 54, Version = 3;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal static MatchReport Complete(MatchReport basis, int version, int eventId, byte[] table)
    {
        if (version != Version) throw new NotSupportedException($"暂不支持赛后元数据版本 {version}；请保留源文件。");
        if (eventId != EventId) throw new InvalidDataException("这场比赛的元数据不属于迷乱奇境。");
        using var document = Decode(table);
        JsonElement ev = document.RootElement.Prop("dark_carnival_event_metadata");
        if (ev.Text("event_name") != "dark_carnival") throw new InvalidDataException("未找到迷乱奇境活动结算。");
        var identities = basis.Players.ToDictionary(p => p.Slot);
        var players = new List<MatchPlayer>();
        foreach (var (slot, p) in Rows(ev, "player_list", required: true))
        {
            if (identities.Count > 0 && !identities.ContainsKey(slot))
                throw new InvalidDataException($"活动玩家槽位 {slot} 与该场战绩不匹配。");
            var identity = identities.GetValueOrDefault(slot);
            // 某位玩家和物品的记录序号不变，即使多件纪念品共用 -1 栏位或两条强化同名。
            players.Add(new MatchPlayer
            {
                Slot = slot, HeroId = identity?.HeroId ?? 0, Level = identity?.Level,
                HeroDamage = p.Long("hero_damage"), UnitDamage = p.Long("unit_damage"),
                BossDamage = p.Long("boss_damage"), Healing = p.Long("healing"), DamageTaken = p.Long("damage_taken"),
                CreepKills = p.Int("creep_kills"), CaptainKills = p.Int("captain_kills"), EliteKills = p.Int("elite_kills"),
                Deaths = p.Int("deaths"), Cogs = p.Int("tickets_earned"), BlessingPoints = p.Int("active_blessing_points"),
                HasScepter = p.Flag("has_scepter"), HasShard = p.Flag("has_shard"),
                Abilities = Rows(p, "ability_list").Select(v => new MatchAbility(v.Row.RequiredText("name"), v.Row.Int("level"))).ToArray(),
                Items = Rows(p, "item_list", required: true).Select(v => ReadItem(v.Index, v.Row)).ToArray(),
                DamageSources = Sources(p, "damage_list", "damage"), HealingSources = Sources(p, "healing_list", "healing"),
                BossSources = Sources(p, "boss_damage_list", "damage")
            });
        }
        if (players.Count == 0) throw new InvalidDataException("活动结算没有玩家记录。");
        return basis with
        {
            Coverage = ReportCoverage.Detailed, IsConfirmedMidway = true, MetadataVersion = version, EventId = eventId, ActivityTable = table,
            DetailNotice = "", Won = ev.Flag("won_game"), DurationSeconds = ev.Int("game_time") ?? basis.DurationSeconds,
            AscensionLevel = ev.Int("ascension_level"), Players = players.ToArray(),
            Rounds = Rows(ev, "round_list").Select(v => ReadRound(v.Row)).ToArray(),
            Accolades = Rows(ev, "accolade_list").Select(v => new MatchAccolade(v.Row.RequiredInt("player_id"), v.Row.RequiredText("accolade"))).ToArray()
        };
    }

    private static MatchItem ReadItem(int index, JsonElement item) => new()
    {
        RecordIndex = index, Key = item.RequiredText("name"), Slot = item.RequiredInt("slot"),
        Level = item.Int("level"), IsSouvenir = item.Flag("souvenir") ?? throw new InvalidDataException("物品缺少纪念品标记。"),
        Affixes = item.TryGetProperty("affix_list", out _)
            ? Rows(item, "affix_list").Select(v => new MatchAffix(v.Index, v.Row.RequiredText("name"),
                v.Row.Int("level"), v.Row.Int("bonus_pct"), v.Row.Text("eldritch_affix"))).ToArray()
            : null
    };

    private static MatchStatSource[] Sources(JsonElement p, string key, string metric) => Rows(p, key)
        .Select(v => new MatchStatSource(v.Row.Text("unit") ?? "", v.Row.Text("ability") ?? "",
            v.Row.Flag("is_hero"), v.Row.Long(metric) ?? throw new InvalidDataException("来源明细缺少累计值。"))).ToArray();

    private static MatchRound ReadRound(JsonElement r) => new()
    {
        Number = r.RequiredInt("round"), EncounterKey = r.Text("encounter_name") ?? "",
        Stars = r.Int("stars_earned"), MaxStars = r.Int("max_stars"), TeamGold = r.Long("gold_earned"),
        Objective = r.Int("objective"), ObjectiveResult = r.Int("objective_result"), NpcKey = r.Text("objective_event_npc"),
        PlayerGold = Rows(r, "player_gold", valuesAreObjects: false).ToDictionary(v => v.Index, v => v.Row.GetInt64()),
        Rewards = Rows(r, "objective_rewards").Select(v => ReadReward(v.Index, v.Row)).ToArray()
    };

    private static MatchReward ReadReward(int playerSlot, JsonElement row)
    {
        static MatchAbility[] Entries(JsonElement r, string key) => Rows(r, key)
            .Select(v => new MatchAbility(v.Row.RequiredText("name"), v.Row.Int("level"))).ToArray();
        var items = Entries(row, "item");
        var augments = Entries(row, "augment");
        return new MatchReward(playerSlot, row.Text("option") ?? "", row.Long("gold_reward"),
            items.FirstOrDefault()?.Key, augments.FirstOrDefault()?.Key)
            { ItemRewards = items, AugmentRewards = augments };
    }

    private static List<(int Index, JsonElement Row)> Rows(JsonElement parent, string key, bool required = false, bool valuesAreObjects = true)
    {
        JsonElement obj = parent.Prop(key);
        if (obj.ValueKind == JsonValueKind.Undefined && !required) return [];
        if (obj.ValueKind != JsonValueKind.Object) throw new InvalidDataException($"活动表缺少有效列表：{key}。");
        List<(int Index, JsonElement Row)> rows = [];
        HashSet<int> indices = [];
        foreach (var p in obj.EnumerateObject())
        {
            if (!int.TryParse(p.Name, NumberStyles.None, CultureInfo.InvariantCulture, out int index) || !indices.Add(index) ||
                (valuesAreObjects ? p.Value.ValueKind != JsonValueKind.Object : p.Value.ValueKind != JsonValueKind.Number))
                throw new InvalidDataException($"活动表列表 {key} 的记录序号或类型无效。");
            rows.Add((index, p.Value));
        }
        rows.Sort((a, b) => a.Index.CompareTo(b.Index));
        return rows;
    }

    private static JsonDocument Decode(byte[] table)
    {
        if (table.Length < 9 || table.Length > MaxBytes || !table.AsSpan(0, 4).SequenceEqual("VBKV"u8))
            throw new InvalidDataException("活动结算的 VBKV 文件头无效或长度超限。");
        var payload = table.AsSpan(8);
        uint crc = uint.MaxValue;
        foreach (byte x in payload)
        {
            crc ^= x;
            for (int bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ (0xedb88320u & (0u - (crc & 1)));
        }
        if (~crc != BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan(4)))
            throw new InvalidDataException("活动结算 CRC32 校验失败，未导入。");

        var output = new ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(output))
        {
            var reader = new KvReader(payload);
            reader.WriteObject(w, 0);
            if (!reader.Done) throw new InvalidDataException("VBKV 对象结束后仍有多余数据。");
        }
        return JsonDocument.Parse(output.WrittenMemory);
    }

    // Valve alternate binary KeyValues：0x0b 结束对象；保持整数和字符串类型，不按文本猜类型。
    private ref struct KvReader(ReadOnlySpan<byte> input)
    {
        private ReadOnlySpan<byte> _rest = input;
        public bool Done => _rest.IsEmpty;
        private ReadOnlySpan<byte> Take(int n)
        {
            if ((uint)n > (uint)_rest.Length) throw new InvalidDataException("VBKV 字段被截断。");
            var result = _rest[..n]; _rest = _rest[n..]; return result;
        }
        private string String()
        {
            int n = _rest.IndexOf((byte)0);
            if (n < 0) throw new InvalidDataException("VBKV 字符串未结束。");
            return Utf8.GetString(Take(n + 1)[..n]);
        }
        public void WriteObject(Utf8JsonWriter w, int depth)
        {
            if (depth > 48) throw new InvalidDataException("VBKV 对象嵌套过深。");
            w.WriteStartObject();
            HashSet<string> keys = new(StringComparer.Ordinal);
            byte type;
            while ((type = Take(1)[0]) != 11)
            {
                string key = String();
                if (!keys.Add(key)) throw new InvalidDataException("VBKV 包含重复的字段。");
                w.WritePropertyName(key);
                switch (type)
                {
                    case 0: WriteObject(w, depth + 1); break;
                    case 1: w.WriteStringValue(String()); break;
                    case 2: w.WriteNumberValue(BinaryPrimitives.ReadInt32LittleEndian(Take(4))); break;
                    case 3:
                        float value = BinaryPrimitives.ReadSingleLittleEndian(Take(4));
                        if (!float.IsFinite(value)) throw new InvalidDataException("活动表含非有限数值。");
                        w.WriteNumberValue(value); break;
                    case 7: w.WriteNumberValue(BinaryPrimitives.ReadUInt64LittleEndian(Take(8))); break;
                    default: throw new NotSupportedException($"暂不支持活动结算字段类型 {type}。");
                }
            }
            w.WriteEndObject();
        }
    }
}

internal static class SettlementFields
{
    internal static JsonElement Prop(this JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) ? v : default;
    internal static string? Text(this JsonElement e, string k) => e.Prop(k) is { ValueKind: JsonValueKind.String } s ? s.GetString() : null;
    internal static string RequiredText(this JsonElement e, string k) => e.Text(k) is { Length: > 0 } value ? value : throw new InvalidDataException($"活动记录缺少 {k}。");
    internal static long? Long(this JsonElement e, string k) => e.Prop(k) is { ValueKind: JsonValueKind.Number } n && n.TryGetInt64(out var v) ? v : null;
    internal static int? Int(this JsonElement e, string k) => e.Prop(k) is { ValueKind: JsonValueKind.Number } n && n.TryGetInt32(out var v) ? v : null;
    internal static int RequiredInt(this JsonElement e, string k) => e.Int(k) ?? throw new InvalidDataException($"活动记录缺少 {k}。");
    internal static bool? Flag(this JsonElement e, string k) => e.Prop(k).ValueKind switch
    {
        JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.Number => e.Int(k) switch { 0 => false, 1 => true, _ => null }, _ => null
    };
    internal static ulong? Id(this JsonElement e, string k)
    {
        var prop = e.Prop(k);
        return (prop.ValueKind == JsonValueKind.Number && prop.TryGetUInt64(out ulong id)) ||
               (prop.ValueKind == JsonValueKind.String && ulong.TryParse(prop.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out id)) ? id : null;
    }
}

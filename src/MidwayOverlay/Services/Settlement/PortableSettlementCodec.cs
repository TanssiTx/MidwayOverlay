using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

/// <summary>
/// 与网页图鉴交换战报 JSON 和不含比赛编号的队伍摘要。
/// </summary>
public static partial class PortableSettlementCodec
{
    public static string GuideUrl => ServiceEndpoints.Current.Guide.AbsoluteUri;
    public const string FormatName = "midway-settlement-v1";
    public const int ShareVersion = 1;
    private const int MaxShareCodeLength = 8192;

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]{0,127}$")]
    private static partial Regex GameKeyRegex();

    [GeneratedRegex(@"^[A-Za-z0-9_-]+$")]
    private static partial Regex Base64UrlRegex();

    private static string CleanKey(string? value)
        => !string.IsNullOrEmpty(value) && GameKeyRegex().IsMatch(value) ? value : "";

    private const string UnconfirmedBuildReport = "midway-build-basic-v1";
    public static byte[] WritePortableJson(MatchReport report, ActivityCatalog catalog,bool allowBasicAttachment=false,int? publicSlot=null)
    {
        bool unconfirmed=allowBasicAttachment && !report.IsConfirmedMidway && report.Coverage==ReportCoverage.Basic;
        if (report.MatchId == 0 && !publicSlot.HasValue || !report.IsConfirmedMidway && !unconfirmed || report.Players.Length is < 1 or > 10)
            throw new InvalidDataException("完整战报需要已确认的活动、比赛号和队员记录。");
        if(publicSlot is { } slot && report.Players.Count(p=>p.Slot==slot)!=1)
            throw new InvalidDataException("战报没有可核对的来源队员。");
        using var buffer = new MemoryStream();
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            w.WriteString("guide_format", unconfirmed ? UnconfirmedBuildReport : FormatName);
            w.WriteString("coverage", report.Coverage == ReportCoverage.Detailed ? "detailed" : "basic");
            if(publicSlot.HasValue) w.WriteNumber("selected_slot",publicSlot.Value);
            else w.WriteString("match_id", report.MatchId.ToString(CultureInfo.InvariantCulture));
            WriteNullableInt(w,"metadata_version",report.MetadataVersion);
            WriteNullableInt(w,"event_id",report.EventId);
            WriteNullableInt(w,"replay_build",report.ReplayBuild);
            WriteNullableInt(w,"provider_patch",report.ProviderPatch);
            if(!publicSlot.HasValue)
            {
                if (report.StartedAt is { } started) w.WriteNumber("start_time", started.ToUnixTimeSeconds());
                else w.WriteNull("start_time");
            }

            w.WritePropertyName("event");
            w.WriteStartObject();
            if(!unconfirmed) w.WriteString("event_name", "dark_carnival");
            WriteNullableBool(w, "won_game", unconfirmed ? null : report.Won);
            WriteNullableInt(w, "ascension_level", report.AscensionLevel is >= 0 ? report.AscensionLevel : null);
            WriteNullableInt(w, "game_time", report.DurationSeconds is >= 0 ? report.DurationSeconds : null);
            w.WriteEndObject();

            w.WritePropertyName("players");
            w.WriteStartArray();
            foreach (var p in report.Players)
            {
                w.WriteStartObject();
                w.WriteNumber("player_slot", Math.Clamp(p.Slot, 0, 255));
                w.WriteNumber("hero_id", Math.Clamp(p.HeroId, 0, 10000));
                WriteNullableInt(w, "level", p.Level);
                WriteNullableLong(w, "hero_damage", p.HeroDamage);
                WriteNullableLong(w, "unit_damage", p.UnitDamage);
                WriteNullableLong(w, "boss_damage", p.BossDamage);
                WriteNullableLong(w, "healing", p.Healing);
                WriteNullableLong(w, "damage_taken", p.DamageTaken);
                WriteNullableInt(w, "creep_kills", p.CreepKills);
                WriteNullableInt(w, "captain_kills", p.CaptainKills);
                WriteNullableInt(w, "elite_kills", p.EliteKills);
                WriteNullableInt(w, "deaths", p.Deaths);
                WriteNullableInt(w, "tickets_earned", p.Cogs);
                WriteNullableInt(w, "active_blessing_points", p.BlessingPoints);
                WriteNullableBool(w, "has_scepter", p.HasScepter);
                WriteNullableBool(w, "has_shard", p.HasShard);

                w.WritePropertyName("abilities");
                w.WriteStartArray();
                foreach (var ab in p.Abilities ?? [])
                {
                    w.WriteStartObject();
                    w.WriteString("name", CleanKey(ab.Key));
                    WriteNullableInt(w, "level", ab.Level);
                    w.WriteEndObject();
                }
                w.WriteEndArray();

                w.WritePropertyName("items");
                w.WriteStartArray();
                foreach (var item in p.Items ?? [])
                {
                    string itemKey = !string.IsNullOrEmpty(item.Key)
                        ? item.Key
                        : item.ItemId is { } id ? catalog.FindItem(id)?.Key ?? "" : "";
                    w.WriteStartObject();
                    w.WriteNumber("list_order", item.RecordIndex);
                    w.WriteString("name", CleanKey(itemKey));
                    WriteNullableInt(w, "item_id", item.ItemId);
                    WriteNullableInt(w, "slot", item.Slot);
                    WriteNullableInt(w, "level", item.Level);
                    w.WriteBoolean("souvenir", item.IsSouvenir);
                    w.WriteBoolean("affixes_known",item.Affixes is not null);
                    w.WritePropertyName("affixes");
                    w.WriteStartArray();
                    foreach (var aff in item.Affixes ?? [])
                    {
                        w.WriteStartObject();
                        w.WriteNumber("entry_number", aff.RecordIndex);
                        WriteNullableInt(w,"socket_index",aff.PhysicalSocketIndex);
                        w.WriteString("name", CleanKey(aff.Key));
                        WriteNullableInt(w, "level", aff.Level);
                        WriteNullableInt(w, "bonus_pct", aff.BonusPct);
                        w.WriteString("eldritch_affix", CleanKey(aff.EldritchKey));
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                    w.WriteEndObject();
                }
                w.WriteEndArray();

                WriteSources(w, "damage_sources", p.DamageSources);
                WriteSources(w, "healing_sources", p.HealingSources);
                WriteSources(w, "boss_sources", p.BossSources);
                w.WriteEndObject();
            }
            w.WriteEndArray();

            w.WritePropertyName("rounds");
            w.WriteStartArray();
            foreach (var r in report.Rounds ?? [])
            {
                w.WriteStartObject();
                w.WriteNumber("round", r.Number);
                w.WriteString("encounter_name", CleanKey(r.EncounterKey));
                WriteNullableInt(w, "stars_earned", r.Stars);
                WriteNullableInt(w, "max_stars", r.MaxStars);
                WriteNullableLong(w, "gold_earned", r.TeamGold);
                WriteNullableInt(w, "objective", r.Objective);
                WriteNullableInt(w, "objective_result", r.ObjectiveResult);
                w.WriteString("objective_event_npc", CleanKey(r.NpcKey));

                w.WritePropertyName("player_gold");
                w.WriteStartObject();
                foreach (var kv in r.PlayerGold ?? [])
                {
                    if (kv.Key >= 0) w.WriteNumber(kv.Key.ToString(CultureInfo.InvariantCulture), kv.Value);
                }
                w.WriteEndObject();

                w.WritePropertyName("objective_rewards");
                w.WriteStartObject();
                foreach (var rw in r.Rewards ?? [])
                {
                    if (rw.PlayerSlot < 0) continue;
                    w.WritePropertyName(rw.PlayerSlot.ToString(CultureInfo.InvariantCulture));
                    w.WriteStartObject();
                    w.WriteString("option", CleanKey(rw.Option));
                    WriteNullableLong(w, "gold_reward", rw.Gold);
                    WriteRewardEntries(w, "item", rw.ItemRewards, rw.ItemKey);
                    WriteRewardEntries(w, "augment", rw.AugmentRewards, rw.AugmentKey);
                    w.WriteEndObject();
                }
                w.WriteEndObject();
                w.WriteEndObject();
            }
            w.WriteEndArray();

            w.WritePropertyName("accolades");
            w.WriteStartArray();
            foreach (var acc in report.Accolades ?? [])
            {
                w.WriteStartObject();
                w.WriteNumber("player_id", Math.Clamp(acc.PlayerSlot, 0, 255));
                w.WriteString("accolade", CleanKey(acc.Key));
                w.WriteEndObject();
            }
            w.WriteEndArray();

            w.WriteEndObject();
        }
        return buffer.ToArray();
    }

    /// <summary>尝试解析 Web / Overlay 导出的 midway-settlement-v1 便携战报 JSON。</summary>
    public static bool TryReadPortableJson(JsonElement root, ulong? expectedId, ReportSource source, out MatchReport? report)
        => TryRead(root,expectedId,source,null,out report);

    internal static MatchReport ReadPublicReport(JsonElement root,string publicationId)
    {
        if (!WebsitePublicationCodec.ValidId(publicationId) || root.Prop("match_id").ValueKind!=JsonValueKind.Undefined ||
            root.Prop("start_time").ValueKind!=JsonValueKind.Undefined || !TryRead(root,null,ReportSource.SavedJson,publicationId,out var report) ||
            report is null || root.Int("selected_slot") is not { } slot || !report.Players.Any(p=>p.Slot==slot))
            throw new InvalidDataException("网站作品的匿名战报或来源队员无效。");
        return report with {PublicationId=publicationId,PublicationPlayerSlot=slot};
    }

    private static bool TryRead(JsonElement root,ulong? expectedId,ReportSource source,string? publicationId,out MatchReport? report)
    {
        report = null;
        if (root.ValueKind != JsonValueKind.Object) return false;
        string? fmt = root.Text("guide_format");
        var ev = root.Prop("event");
        bool basicAttachment=fmt==UnconfirmedBuildReport;
        if (fmt is not null && fmt != FormatName && !basicAttachment) throw new InvalidDataException("暂不支持此版本的图鉴战报。");
        if (basicAttachment && root.Text("coverage")!="basic") throw new InvalidDataException("未确认活动的方案附件只能包含基础战绩。");
        if (!basicAttachment && ev.Text("event_name") != "dark_carnival")
        {
            if (fmt == FormatName) throw new InvalidDataException("这份战报的活动标识与迷乱奇境不符。");
            return false;
        }

        ulong matchId = root.Id("match_id") ?? 0;
        if (matchId == 0 && publicationId is null)
            throw new InvalidDataException("便携战报缺少比赛编号，请先确认战报来源或使用比赛号导入。");
        if (expectedId.HasValue && expectedId.Value != matchId)
            throw new InvalidDataException($"便携战报属于比赛 {matchId}，与目标比赛 {expectedId.Value} 不符。");

        var playersEl = root.Prop("players");
        if (playersEl.ValueKind != JsonValueKind.Array || playersEl.GetArrayLength() is < 1 or > 10)
            throw new InvalidDataException("便携战报缺少有效的队员记录。");

        var players = new List<MatchPlayer>();
        var slots = new HashSet<int>();
        foreach (var p in playersEl.EnumerateArray())
        {
            int slot = p.RequiredInt("player_slot");
            if (slot is < 0 or > 255 || !slots.Add(slot)) throw new InvalidDataException("便携战报包含无效或重复的玩家槽位。");

            var abilities = new List<MatchAbility>();
            if (p.Prop("abilities") is { ValueKind: JsonValueKind.Array } abArr)
            {
                foreach (var ab in abArr.EnumerateArray())
                {
                    string key = ab.Text("name") ?? "";
                    if (key.Length > 0) abilities.Add(new(key, ab.Int("level")));
                }
            }

            var items = new List<MatchItem>();
            if (p.Prop("items") is { ValueKind: JsonValueKind.Array } itemArr)
            {
                int idx = 1;
                foreach (var it in itemArr.EnumerateArray())
                {
                    var affixes = new List<MatchAffix>();
                    if (it.Prop("affixes") is { ValueKind: JsonValueKind.Array } afArr)
                    {
                        int entryNo = 1;
                        foreach (var af in afArr.EnumerateArray())
                        {
                            string afKey = af.Text("name") ?? "";
                            if (afKey.Length == 0) continue;
                            string? eld = af.Text("eldritch_affix");
                            int? bonus = af.Int("bonus_pct") ?? (af.Prop("bonus_pct") is { ValueKind: JsonValueKind.Number } bp && bp.TryGetDouble(out double bd) ? (int)Math.Round(bd) : null);
                            affixes.Add(new MatchAffix(
                                af.Int("entry_number") ?? entryNo,
                                afKey,
                                af.Int("level"),
                                bonus,
                                string.IsNullOrEmpty(eld) ? null : eld,af.Int("socket_index")));
                            entryNo++;
                        }
                    }

                    items.Add(new MatchItem
                    {
                        RecordIndex = it.Int("list_order") ?? idx,
                        Key = it.Text("name") ?? "",
                        ItemId = it.Int("item_id"),
                        Slot = it.Int("slot") ?? -1,
                        Level = it.Int("level"),
                        IsSouvenir = it.Flag("souvenir") == true,
                        Affixes = it.Flag("affixes_known") == false && affixes.Count == 0 ? null : affixes.ToArray(),
                    });
                    idx++;
                }
            }

            players.Add(new MatchPlayer
            {
                Slot = slot,
                HeroId = p.Int("hero_id") ?? 0,
                Level = p.Int("level"),
                HeroDamage = p.Long("hero_damage"),
                UnitDamage = p.Long("unit_damage"),
                BossDamage = p.Long("boss_damage"),
                Healing = p.Long("healing"),
                DamageTaken = p.Long("damage_taken"),
                CreepKills = p.Int("creep_kills"),
                CaptainKills = p.Int("captain_kills"),
                EliteKills = p.Int("elite_kills"),
                Deaths = p.Int("deaths"),
                Cogs = p.Int("tickets_earned"),
                BlessingPoints = p.Int("active_blessing_points"),
                HasScepter = p.Flag("has_scepter"),
                HasShard = p.Flag("has_shard"),
                Abilities = abilities.ToArray(),
                Items = items.ToArray(),
                DamageSources = ReadSources(p.Prop("damage_sources")),
                HealingSources = ReadSources(p.Prop("healing_sources")),
                BossSources = ReadSources(p.Prop("boss_sources")),
            });
        }

        var rounds = new List<MatchRound>();
        if (root.Prop("rounds") is { ValueKind: JsonValueKind.Array } roundsEl)
        {
            int roundFallback = 1;
            foreach (var r in roundsEl.EnumerateArray())
            {
                var pGold = new Dictionary<int, long>();
                if (r.Prop("player_gold") is { ValueKind: JsonValueKind.Object } pgObj)
                {
                    foreach (var kv in pgObj.EnumerateObject())
                    {
                        if (int.TryParse(kv.Name, NumberStyles.None, CultureInfo.InvariantCulture, out int ps) &&
                            kv.Value.ValueKind == JsonValueKind.Number && kv.Value.TryGetInt64(out long gVal))
                            pGold[ps] = gVal;
                    }
                }

                var rewards = new List<MatchReward>();
                if (r.Prop("objective_rewards") is { ValueKind: JsonValueKind.Object } rwObj)
                {
                    foreach (var kv in rwObj.EnumerateObject())
                    {
                        if (!int.TryParse(kv.Name, NumberStyles.None, CultureInfo.InvariantCulture, out int ps) ||
                            kv.Value.ValueKind != JsonValueKind.Object) continue;
                        var itemRewards = ReadRewardMap(kv.Value.Prop("item"));
                        var augRewards = ReadRewardMap(kv.Value.Prop("augment"));
                        string opt = kv.Value.Text("option") ?? "";
                        rewards.Add(new MatchReward(ps, opt, kv.Value.Long("gold_reward"),
                            itemRewards.FirstOrDefault()?.Key, augRewards.FirstOrDefault()?.Key)
                        {
                            ItemRewards = itemRewards,
                            AugmentRewards = augRewards,
                        });
                    }
                }

                string? npc = r.Text("objective_event_npc");
                rounds.Add(new MatchRound
                {
                    Number = r.Int("round") ?? roundFallback,
                    EncounterKey = r.Text("encounter_name") ?? "",
                    Stars = r.Int("stars_earned"),
                    MaxStars = r.Int("max_stars"),
                    TeamGold = r.Long("gold_earned"),
                    Objective = r.Int("objective"),
                    ObjectiveResult = r.Int("objective_result"),
                    NpcKey = string.IsNullOrEmpty(npc) ? null : npc,
                    PlayerGold = pGold,
                    Rewards = rewards.ToArray(),
                });
                roundFallback++;
            }
        }

        var accolades = new List<MatchAccolade>();
        if (root.Prop("accolades") is { ValueKind: JsonValueKind.Array } accEl)
        {
            foreach (var a in accEl.EnumerateArray())
            {
                string key = a.Text("accolade") ?? "";
                if (key.Length > 0 && a.Int("player_id") is { } pid)
                    accolades.Add(new(pid, key));
            }
        }

        string? cov = root.Text("coverage");
        bool detailed = cov switch
        {
            "basic" => false, "detailed" => true,
            null when fmt is null => true, // 网页图鉴也支持没有 guide_format 的旧版活动结算。
            _ => throw new InvalidDataException("无法识别这份战报的明细类型。")
        };
        DateTimeOffset? startedAt = root.Long("start_time") is >= 0 and <= 253402300799 and var epoch
            ? DateTimeOffset.FromUnixTimeSeconds(epoch)
            : null;
        int? duration = ev.Int("game_time") ?? (ev.Prop("game_time") is { ValueKind: JsonValueKind.Number } gt && gt.TryGetDouble(out double d) ? (int)Math.Round(d) : null);

        report = new MatchReport
        {
            MatchId = matchId,
            Source = source,
            Coverage = detailed ? ReportCoverage.Detailed : ReportCoverage.Basic,
            IsConfirmedMidway = !basicAttachment,
            MetadataVersion=root.Int("metadata_version"), EventId=root.Int("event_id"),
            ReplayBuild=root.Int("replay_build"), ProviderPatch=root.Int("provider_patch"),
            Won = basicAttachment ? null : ev.Flag("won_game"),
            AscensionLevel = ev.Int("ascension_level"),
            DurationSeconds = duration,
            StartedAt = startedAt,
            Players = players.OrderBy(p => p.Slot).ToArray(),
            Rounds = rounds.OrderBy(r => r.Number).ToArray(),
            Accolades = accolades.ToArray(),
            DetailNotice = detailed ? "" : "此便携战报仅含基础战绩，可导入同场录像补全强化明细。",
        };
        return true;
    }

    /// <summary>仅把队伍统计写入链接片段，省略比赛号和玩家身份。</summary>
    public static string PackSummaryLink(MatchReport report, int selectedSlot)
    {
        using var buffer = new MemoryStream();
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartArray();
            w.WriteNumberValue(ShareVersion);
            if (report.Won.HasValue) w.WriteBooleanValue(report.Won.Value); else w.WriteNullValue();
            if (report.AscensionLevel.HasValue) w.WriteNumberValue(report.AscensionLevel.Value); else w.WriteNullValue();
            if (report.DurationSeconds.HasValue) w.WriteNumberValue(report.DurationSeconds.Value); else w.WriteNullValue();
            w.WriteNumberValue(selectedSlot);
            w.WriteStartArray();
            foreach (var p in report.Players.Take(10))
            {
                w.WriteStartArray();
                w.WriteNumberValue(p.Slot);
                w.WriteNumberValue(p.HeroId);
                WriteRawNullable(w, p.Level);
                WriteRawNullable(w, p.HeroDamage);
                WriteRawNullable(w, p.UnitDamage);
                WriteRawNullable(w, p.BossDamage);
                WriteRawNullable(w, p.Healing);
                WriteRawNullable(w, p.DamageTaken);
                WriteRawNullable(w, p.Deaths);
                w.WriteEndArray();
            }
            w.WriteEndArray();
            w.WriteEndArray();
        }
        return $"{GuideUrl}#view=report&r={ToBase64Url(buffer.ToArray())}";
    }

    /// <summary>解析 Web / Overlay 战报队伍摘要链接或纯分享码。</summary>
    public static (MatchReport Report, int SelectedSlot) UnpackSummaryLink(string linkOrCode)
    {
        string code = ExtractCode(linkOrCode, "r");
        byte[] bytes = DecodeShareCode(code);
        using var doc = JsonDocument.Parse(bytes);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() != 6 ||
            root[0].ValueKind != JsonValueKind.Number || !root[0].TryGetInt32(out int version) || version != ShareVersion)
            throw new InvalidDataException("战报摘要链接格式或版本不受支持。");

        bool? won = root[1].ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.Null => null, _ => throw new InvalidDataException("战报摘要胜负字段无效。") };
        int? diff = ReadNonNegIntOrNull(root[2], "难度");
        int? duration = ReadNonNegMeasureOrNull(root[3], "时长");
        int selected = ReadNonNegInt(root[4], "选中队员");
        var rows = root[5];
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() is < 1 or > 10)
            throw new InvalidDataException("战报摘要队员数量无效。");

        var players = new List<MatchPlayer>();
        var slots = new HashSet<int>();
        foreach (var row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() != 9)
                throw new InvalidDataException("战报摘要队员数据结构无效。");
            int slot = ReadNonNegInt(row[0], "槽位");
            if (slot > 255 || !slots.Add(slot)) throw new InvalidDataException("战报摘要包含无效或重复的玩家槽位。");
            int heroId = ReadNonNegInt(row[1], "英雄编号");
            players.Add(new MatchPlayer
            {
                Slot = slot,
                HeroId = heroId,
                Level = ReadNonNegIntOrNull(row[2], "等级"),
                HeroDamage = ReadNonNegLongOrNull(row[3], "本体伤害"),
                UnitDamage = ReadNonNegLongOrNull(row[4], "单位伤害"),
                BossDamage = ReadNonNegLongOrNull(row[5], "首领伤害"),
                Healing = ReadNonNegLongOrNull(row[6], "治疗"),
                DamageTaken = ReadNonNegLongOrNull(row[7], "承伤"),
                Deaths = ReadNonNegIntOrNull(row[8], "死亡"),
            });
        }
        if (!slots.Contains(selected)) throw new InvalidDataException("战报摘要未包含所选队员。");

        return (new MatchReport
        {
            MatchId = 0,
            Source = ReportSource.SavedJson,
            Coverage = ReportCoverage.Basic,
            IsConfirmedMidway = true,
            Won = won,
            AscensionLevel = diff,
            DurationSeconds = duration,
            Players = players.OrderBy(p => p.Slot).ToArray(),
            DetailNotice = "此链接为战报队伍摘要（不含比赛号、装备词条和逐关明细）。",
        }, selected);
    }

    internal static string ExtractCode(string input, string paramKey)
    {
        string trimmed = (input ?? "").Trim();
        if (trimmed.Length == 0) throw new InvalidDataException("请粘贴完整的分享链接或分享码。");
        int hash = trimmed.IndexOf('#');
        string query = hash >= 0 ? trimmed[(hash + 1)..] : trimmed;
        if (query.Contains('=', StringComparison.Ordinal))
        {
            foreach (string part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.IndexOf('=');
                if (eq > 0 && part[..eq].Equals(paramKey, StringComparison.OrdinalIgnoreCase))
                    return Uri.UnescapeDataString(part[(eq + 1)..]).Trim();
            }
            throw new InvalidDataException($"链接中未找到 {paramKey}= 分享参数。");
        }
        return trimmed;
    }

    internal static string ToBase64Url(byte[] bytes)
        => Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    internal static byte[] DecodeShareCode(string code)
    {
        if (code.Length == 0 || code.Length > MaxShareCodeLength || !Base64UrlRegex().IsMatch(code))
            throw new InvalidDataException("分享码为空、过长或包含非法字符。");
        string padded = code.Replace('-', '+').Replace('_', '/');
        int mod = padded.Length % 4;
        if (mod == 1) throw new InvalidDataException("分享码长度无效，请重新复制整条链接。");
        if (mod > 0) padded += new string('=', 4 - mod);
        try
        {
            byte[] raw = Convert.FromBase64String(padded);
            // 严格 UTF-8 校验，防止截断字节
            _ = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(raw);
            return raw;
        }
        catch (Exception e) when (e is FormatException or DecoderFallbackException)
        {
            throw new InvalidDataException("分享码不完整或已损坏，请重新复制整条链接。", e);
        }
    }

    private static void WriteSources(Utf8JsonWriter w, string name, MatchStatSource[]? list)
    {
        w.WritePropertyName(name);
        w.WriteStartArray();
        foreach (var s in list ?? [])
        {
            w.WriteStartObject();
            w.WriteString("unit", CleanKey(s.UnitKey));
            w.WriteString("ability", CleanKey(s.AbilityKey));
            WriteNullableBool(w, "is_hero", s.IsHero);
            w.WriteNumber("value", s.Value);
            w.WriteEndObject();
        }
        w.WriteEndArray();
    }

    private static void WriteRewardEntries(Utf8JsonWriter w, string propName, MatchAbility[]? entries, string? singleKey)
    {
        w.WritePropertyName(propName);
        w.WriteStartObject();
        var list = entries is { Length: > 0 } ? entries : (!string.IsNullOrEmpty(singleKey) ? [new MatchAbility(singleKey, null)] : Array.Empty<MatchAbility>());
        int i = 1;
        foreach (var entry in list)
        {
            w.WritePropertyName(i.ToString(CultureInfo.InvariantCulture));
            w.WriteStartObject();
            w.WriteString("name", CleanKey(entry.Key));
            WriteNullableInt(w, "level", entry.Level);
            w.WriteEndObject();
            i++;
        }
        w.WriteEndObject();
    }

    private static MatchStatSource[] ReadSources(JsonElement el)
    {
        if (el.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return [];
        if (el.ValueKind != JsonValueKind.Array) throw new InvalidDataException("战报中的统计来源列表格式无效。");
        var list = new List<MatchStatSource>();
        foreach (var item in el.EnumerateArray())
        {
            long val = ReadNonNegLongOrNull(item.Prop("value"), "来源数值") ?? throw new InvalidDataException("统计来源缺少数值。");
            list.Add(new MatchStatSource(item.Text("unit") ?? "", item.Text("ability") ?? "", item.Flag("is_hero"), val));
        }
        return list.ToArray();
    }

    private static MatchAbility[] ReadRewardMap(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object) return [];
        var list = new List<MatchAbility>();
        foreach (var kv in el.EnumerateObject())
        {
            if (kv.Value.ValueKind != JsonValueKind.Object) continue;
            string key = kv.Value.Text("name") ?? "";
            if (key.Length > 0) list.Add(new MatchAbility(key, kv.Value.Int("level")));
        }
        return list.ToArray();
    }

    private static void WriteNullableBool(Utf8JsonWriter w, string prop, bool? value)
    {
        if (value.HasValue) w.WriteBoolean(prop, value.Value); else w.WriteNull(prop);
    }
    private static void WriteNullableInt(Utf8JsonWriter w, string prop, int? value)
    {
        if (value.HasValue) w.WriteNumber(prop, value.Value); else w.WriteNull(prop);
    }
    private static void WriteNullableLong(Utf8JsonWriter w, string prop, long? value)
    {
        if (value.HasValue) w.WriteNumber(prop, value.Value); else w.WriteNull(prop);
    }
    private static void WriteNullableDouble(Utf8JsonWriter w, string prop, double? value)
    {
        if (value.HasValue && double.IsFinite(value.Value)) w.WriteNumber(prop, value.Value); else w.WriteNull(prop);
    }
    private static void WriteRawNullable(Utf8JsonWriter w, long? value)
    {
        if (value.HasValue) w.WriteNumberValue(value.Value); else w.WriteNullValue();
    }
    private static int ReadNonNegInt(JsonElement el, string field)
    {
        if (el.ValueKind != JsonValueKind.Number || !el.TryGetInt32(out int v) || v < 0)
            throw new InvalidDataException($"战报摘要的「{field}」字段无效。");
        return v;
    }
    private static int? ReadNonNegIntOrNull(JsonElement el, string field)
        => el.ValueKind == JsonValueKind.Null ? null : ReadNonNegInt(el, field);
    private static long? ReadNonNegLongOrNull(JsonElement el, string field)
    {
        if (el.ValueKind == JsonValueKind.Null) return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out double d) && d is >= 0 and <= 9_007_199_254_740_991d) return (long)Math.Round(d);
        throw new InvalidDataException($"战报摘要的「{field}」字段无效。");
    }
    private static int? ReadNonNegMeasureOrNull(JsonElement el, string field)
    {
        if (el.ValueKind == JsonValueKind.Null) return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out double d) && double.IsFinite(d) && d >= 0 && d <= int.MaxValue)
            return (int)Math.Round(d);
        throw new InvalidDataException($"战报摘要的「{field}」字段无效。");
    }
}

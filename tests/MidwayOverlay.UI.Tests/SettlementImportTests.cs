using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MidwayOverlay.Models;
using MidwayOverlay.Services;

namespace MidwayOverlay.UI.Tests;

public sealed class SettlementImportTests
{
    private const ulong Sample = 9124305336;
    private static byte[] Fixture(string name)
    {
        var a = typeof(SettlementImportTests).Assembly;
        using var stream = a.GetManifestResourceStream(a.GetManifestResourceNames().Single(n => n.EndsWith("." + name, StringComparison.Ordinal)))!;
        using var mem = new MemoryStream();
        if (name.EndsWith(".gz", StringComparison.Ordinal))
        {
            using var unpack = new GZipStream(stream, CompressionMode.Decompress);
            unpack.CopyTo(mem);
        }
        else stream.CopyTo(mem);
        return mem.ToArray();
    }

    [Theory]
    [InlineData(9124305336L, 24, 9, 71, 16, 17)]
    [InlineData(9121351792L, 25, 14, 57, 0, 9)]
    [InlineData(9125464960L, 23, 10, 59, 13, 8)]
    public async Task RealPublicTablesKeepAllInstancesWithoutAReplayParse(long id, int gear, int relics, int affixes, int extra, int amplified)
    {
        using var http = new HttpClient();
        var r = await new MatchSettlementSource(http).ImportAsync(new MemoryStream(Fixture($"{id}.json.gz")), "match.json", default);
        Assert.Equal((ulong)id, r.MatchId);
        Assert.Equal(ReportCoverage.Detailed, r.Coverage);
        Assert.Equal(ReportSource.SavedJson, r.Source);
        Assert.Equal(3, r.MetadataVersion);
        Assert.Equal(54, r.EventId);
        Assert.Equal(4, r.Players.Length);
        Assert.True(r.Won);
        var items = r.Players.SelectMany(p => p.Items).ToArray();
        Assert.Equal(gear, items.Count(i => !i.IsSouvenir));
        Assert.Equal(relics, items.Count(i => i.IsSouvenir && i.Slot == -1));
        var mods = items.SelectMany(i => i.Affixes ?? []).ToArray();
        Assert.Equal(affixes, mods.Length);
        Assert.Equal(extra, mods.Count(a => a.EldritchKey is not null));
        Assert.Equal(amplified, mods.Count(a => a.BonusPct > 0));
        Assert.All(mods, a => Assert.Null(a.PhysicalSocketIndex));
        if (id == 9121351792L)
        {
            Assert.True((BinaryPrimitives.ReadUInt32LittleEndian(r.ActivityTable.AsSpan(4)) & 0x80000000u) != 0);
            Assert.Contains(items, i => i is { Slot: 6, Key: "item_force_staff" });
        }
    }

    [Fact]
    public async Task RecordedOnlineAndDemoAgreeWithScreenshotAndAffixCarriers()
    {
        var body = Fixture($"{Sample}.json.gz");
        using var client = Environment.GetEnvironmentVariable("MIDWAY_TEST_LIVE_9124305336") == "1" ? new HttpClient() : new HttpClient(new Handler(req =>
        {
            Assert.Equal(HttpMethod.Get, req.Method);
            Assert.Equal($"https://api.opendota.com/api/matches/{Sample}?meta=1", req.RequestUri?.AbsoluteUri);
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };
        }));
        var source = new MatchSettlementSource(client);
        var online = await source.FetchAsync(Sample, default);
        using Stream replay = Environment.GetEnvironmentVariable("MIDWAY_TEST_DEM_9124305336") is { Length: > 0 } path
            ? File.OpenRead(path) : new MemoryStream(Fixture($"{Sample}-sanitized.dem"));
        var demo = await source.ImportAsync(replay, "local.dem", default);
        Assert.Equal(ReportSource.Replay, demo.Source);
        Assert.Equal(ReportSource.OpenDota, online.Source);
        Assert.Equal(online.ActivityTable, demo.ActivityTable);
        Assert.Equal((2244, 2, true), (demo.DurationSeconds, demo.AscensionLevel, demo.Won));
        Assert.Equal(25755, demo.ActivityTable!.Length);
        var expected = new (int hero, long damage, int kills, long boss, long healing, long taken, int deaths)[]
        {
            (128,740954,994,30002,21168,37769,5), (40,1133636,1200,95306,69534,66123,3),
            (126,688202,893,24001,30457,60759,5), (25,482553,494,108304,20025,34667,5)
        };
        foreach (var r in new[] { online, demo })
        {
            for (int i=0;i<expected.Length;i++)
            {
                var o = r.Players[i]; var e = expected[i];
                Assert.Equal((i,e.hero,26,48), (o.Slot,o.HeroId,o.Level,o.Cogs));
                Assert.Equal((e.damage,e.kills,e.boss,e.healing,e.taken,e.deaths),
                    (o.TotalDamage,o.EnemyKills,o.BossDamage,o.Healing,o.DamageTaken,o.Deaths));
            }
            var venom = r.Players[1];
            Assert.Equal((953530L,180106L), (venom.HeroDamage, venom.UnitDamage));
            Assert.Contains(venom.DamageSources, s => s is { IsHero: false, AbilityKey: "attack", Value: 180102 });
            Assert.Contains(venom.HealingSources,s => s is { AbilityKey: "item_caduceus", Value: 600 });
            Assert.Contains(venom.BossSources,s => s is { UnitKey: "npc_dota_boss_cogliacci", Value: 78940 });
            Assert.Equal(14,r.Rounds.Length);
            var rnd = r.Rounds.Single(v=>v.Number==3);
            Assert.Equal((1823L,7704L), (rnd.PlayerGold[1], rnd.TeamGold));
            Assert.Equal(4,rnd.Rewards.Length);
            var rewards8 = r.Rounds.Single(v=>v.Number==8).Rewards;
            Assert.Contains(rewards8.SelectMany(x=>x.ItemRewards), a=>a is { Key:"item_dark_carnival_socket_tool_upgrade", Level:1 });
            Assert.Contains(rewards8.SelectMany(x=>x.AugmentRewards), a=>a is { Key:"item_dark_carnival_affix_snapfire_scatterblast_AbilityCastRange", Level:2 });
            Assert.Contains(r.Accolades,v=>v is { PlayerSlot:1, Key:"most_damage" });
            var boots=venom.Items.Single(i=>!i.IsSouvenir && i.Slot==1);
            Assert.Equal("item_dc_boots_of_bearing",boots.Key);
            Assert.Equal(7, boots.Affixes!.Length);
            Assert.Equal(Enumerable.Range(1,7),boots.Affixes.Select(a=>a.RecordIndex));
            Assert.Equal("item_dark_carnival_affix_relic_serpent_locket_burst_damage_pct",boots.Affixes[4].Key);
            Assert.Equal(boots.Affixes[4].Key,boots.Affixes[5].Key);
            Assert.Equal((4,25,"item_dark_carnival_affix_eldritch_max_mana"),(boots.Affixes[4].Level,boots.Affixes[4].BonusPct,boots.Affixes[4].EldritchKey));
            Assert.Equal((3,25,(string?)null),(boots.Affixes[5].Level,boots.Affixes[5].BonusPct,boots.Affixes[5].EldritchKey));
            Assert.All(venom.Items.Where(s=>s.IsSouvenir),i=>Assert.Null(i.Affixes));
        }
    }

    [Theory]
    [InlineData("meta.zst", "renamed.meta.bz2")]
    [InlineData("meta.bz2", "compressed.meta")]
    public async Task MetadataCompressionIsIdentifiedByMagicAndDoesNotInventHeroIds(string suffix, string filename)
    {
        using var http = new HttpClient();
        var report = await new MatchSettlementSource(http).ImportAsync(new MemoryStream(Fixture($"{Sample}.{suffix}")), filename, default);
        Assert.Equal(ReportSource.Metadata, report.Source);
        Assert.Equal(Sample, report.MatchId);
        Assert.Equal(71, report.Players.SelectMany(p=>p.Items).Sum(i=>i.Affixes?.Length??0));
        Assert.All(report.Players,p=>Assert.Equal(0,p.HeroId));
    }

    [Theory(Timeout = 60000)]
    [InlineData(9124305336L)]
    [InlineData(9121351792L)]
    [InlineData(9125464960L)]
    public async Task MetadataWithoutRosterMatchesRecordedOpenDotaBySlot(long match)
    {
        var body = Fixture($"{match}.json.gz");
        using var http = new HttpClient(new Handler(_ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }));
        var source = new MatchSettlementSource(http);
        var known = await source.FetchAsync((ulong)match, default);
        var metadata = ActivityTable.Complete(new MatchReport { MatchId = known.MatchId, Source = ReportSource.Metadata },
            known.MetadataVersion!.Value, known.EventId!.Value, known.ActivityTable!);
        await using var journal = new MatchJournal(source, null);
        Assert.True(await journal.ImportPostGameCacheAsync(metadata, default));
        var saved = Assert.Single(journal.Runs);
        Assert.Equal(RunPhase.Reference, saved.Phase);
        Assert.Null(saved.LocalPlayerSlot);
        Assert.Equal(known.Players.Select(p => (p.Slot, p.HeroId)), saved.Report!.Players.Select(p => (p.Slot, p.HeroId)));
        Assert.Equal(saved.Id, (await journal.RefreshAsync(known.MatchId, default)).Id);
    }

    [Fact(Timeout = 60000)]
    public async Task ImportingLegacyCaptureJsonDoesNotDuplicateTheRecordedHero()
    {
        using var http = new HttpClient();
        var source = new MatchSettlementSource(http);
        var raw = await source.ImportAsync(new MemoryStream(Fixture($"{Sample}.meta.zst")), "local.meta", default);
        var legacy = raw with { CaptureRunId = Guid.NewGuid(),
            Players = raw.Players.Select(p => p.Slot == 3 ? p with { HeroId = 40 } : p).ToArray() };
        using var input = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(legacy, OverlayJsonContext.Default.MatchReport));
        await using var journal = new MatchJournal(source, null);
        var saved = await journal.ImportAsync(input, "report.json", default);
        Assert.Equal(new[] { 128, 40, 126, 25 }, saved.Report!.Players.Select(p => p.HeroId));
        Assert.Equal(RunPhase.Reference, saved.Phase);
    }

    [Fact]
    public async Task MissingMetadataKeepsOnlyVerifiableBasicFieldsAndSpecifiesHowToComplete()
    {
        var root = JsonNode.Parse(Fixture($"{Sample}.json.gz"))!;
        root["metadata"] = new JsonObject { ["data"] = null, ["error"]="no gcdata" };
        root["od_data"] = new JsonObject { ["has_parsed"]=false };
        using var http = new HttpClient();
        var report = await new MatchSettlementSource(http).ImportAsync(new MemoryStream(Encoding.UTF8.GetBytes(root.ToJsonString())), "open.json", default);
        Assert.Equal(ReportCoverage.Basic,report.Coverage);
        Assert.Contains(".dem",report.DetailNotice);
        Assert.Contains("录像定位",report.DetailNotice);
        Assert.Equal(4,report.Players.Length);
        Assert.True(report.Won); Assert.Equal(2244,report.DurationSeconds);
        Assert.All(report.Players,p=> {Assert.Null(p.HeroDamage);Assert.Null(p.Healing);Assert.Null(p.EnemyKills);Assert.Null(p.Cogs);});
        var items = report.Players.SelectMany(p=>p.Items).ToArray();
        Assert.Equal(24,items.Length); Assert.DoesNotContain(items,i=>i.ItemId==12422);
        Assert.All(items,i=>Assert.Null(i.Affixes));
        foreach (var player in root["players"]!.AsArray()) player!["item_neutral"]=0;
        var unconfirmed=await new MatchSettlementSource(http).ImportAsync(new MemoryStream(Encoding.UTF8.GetBytes(root.ToJsonString())), "candidate.json", default);
        Assert.Null(unconfirmed.Won);
        Assert.Contains("尚未确认",unconfirmed.DetailNotice);
    }

    [Fact]
    public async Task CorruptTablesUnknownVersionAndWrongIdsAreNotAnEmptyBuild()
    {
        var root=JsonNode.Parse(Fixture($"{Sample}.json.gz"))!;
        var env=root["metadata"]!["data"]!;
        var m=env["metadata"]!;
        var original=Convert.FromBase64String(m["event_game_custom_table"]!.GetValue<string>());
        using var http=new HttpClient();
        var source=new MatchSettlementSource(http);
        Task<MatchReport> Read() => source.ImportAsync(new MemoryStream(Encoding.UTF8.GetBytes(root.ToJsonString())),"match.json",default);
        env["match_id"]="1";
        await Assert.ThrowsAsync<InvalidDataException>(Read);
        env["match_id"]=Sample.ToString();
        env["version"]=42;
        await Assert.ThrowsAsync<NotSupportedException>(Read);
        env["version"]=3;
        original[^3]^=64;
        m["event_game_custom_table"]=Convert.ToBase64String(original);
        Assert.Contains("CRC", (await Assert.ThrowsAsync<InvalidDataException>(Read)).Message);
        var dem=Fixture($"{Sample}-sanitized.dem");
        await Assert.ThrowsAsync<InvalidDataException>(()=>source.ImportAsync(new MemoryStream(dem[..^12]),"short.dem",default));
        await Assert.ThrowsAsync<InvalidDataException>(()=>source.ImportAsync(new MemoryStream(dem[..8]),"header.dem",default));
    }

    [Fact]
    public async Task RateLimitsAreReportedWithoutSendingParseJobsOrRepeatingTheRequest()
    {
        int requests=0;
        using var http=new HttpClient(new Handler(_=>
        {
            requests++;
            var response=new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter=new RetryConditionHeaderValue(TimeSpan.FromSeconds(36));
            return response;
        }));
        var source=new MatchSettlementSource(http);
        var failure=await Assert.ThrowsAsync<HttpRequestException>(()=>source.FetchAsync(Sample,default));
        Assert.Equal(HttpStatusCode.TooManyRequests,failure.StatusCode);Assert.Contains("36",failure.Message);
        Assert.Equal(1,requests);
        using var c=new CancellationTokenSource(); c.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>source.ImportAsync(Stream.Null,"unused.dem",c.Token));
    }

    private sealed class Handler(Func<HttpRequestMessage,HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken) =>
            Task.FromResult(reply(request));
    }
}

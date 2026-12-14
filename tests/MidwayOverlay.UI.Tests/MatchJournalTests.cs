using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Net;
using System.Text;
using System.Text.Json;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using MidwayOverlay.Services;

namespace MidwayOverlay.UI.Tests;

public sealed class MatchJournalTests
{
    private const ulong First = 9124305336, Next = 9124305337;
    private const string Hero = "npc_dota_hero_venomancer", Play = "DOTA_GAMERULES_STATE_GAME_IN_PROGRESS",
        End = "DOTA_GAMERULES_STATE_POST_GAME";

    private static GameLiveSnapshot Frame(ulong? match = First, string phase = Play) =>
        new(true, Hero, null, 1200, ["item_boots"], 120)
        {
            HasMidwayEvidence = true, CustomGameName = "dark_carnival", IsLocalParticipant = true,
            MatchId = match, HeroId = 40, PlayerSlot = 1, GameState = phase,
            InventorySlots = [new("slot0","item_boots")]
        };

    private static MatchReport Report(ulong match = First, ReportCoverage coverage = ReportCoverage.Detailed, int hero = 40) =>
        new() { MatchId = match, Coverage = coverage, Won = coverage == ReportCoverage.Detailed ? true : null,
            DurationSeconds = 2244, Players = [new() { Slot = 1, HeroId = hero, Level = 26 }],
            DetailNotice = coverage == ReportCoverage.Basic ? "无活动结算，可使用本地 .dem 文件补全。" : "" };

    private sealed class Source : IMatchSettlementSource
    {
        internal ConcurrentQueue<ulong> Queries { get; } = new();
        internal Func<ulong,CancellationToken,Task<MatchReport>> Get { get; set; } = (id,_) => Task.FromResult(Report(id));
        internal MatchReport File { get; set; } = Report();
        public Task<MatchReport> FetchAsync(ulong id,CancellationToken ct) { Queries.Enqueue(id); return Get(id,ct); }
        public Task<MatchReport> ImportAsync(Stream _,string name,CancellationToken ct) => Task.FromResult(File);
    }

    private sealed class Store : IDisposable
    {
        internal string Directory { get; } = System.IO.Directory.CreateTempSubdirectory("midway-journal-").FullName;
        public void Dispose() => System.IO.Directory.Delete(Directory, true);
    }

    private static BuildPlan Plan(int revision) => new("plan",revision,"剧毒参考",Hero,
        [new(BuildGoalKind.Equipment, ImmutableArray.Create("item_boots"))]);

    [Fact(Timeout = 60000)]
    public async Task CancellingEndLookupKeepsRecordingAndAllowsManualRefresh()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var source = new Source { Get = async (id, ct) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return Report(id);
        }};
        await using var journal = new MatchJournal(source, null);
        using var enabled = new CancellationTokenSource();
        await journal.ObserveAsync(Frame(), null, true, enabled.Token);
        var ending = journal.ObserveAsync(Frame(phase: End), null, true, enabled.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        enabled.Cancel();
        await ending.WaitAsync(TimeSpan.FromSeconds(5));
        var run = Assert.Single(journal.Runs);
        Assert.Equal(RunPhase.Ended, run.Phase);
        Assert.Null(run.Report);
        source.Get = (id,_) => Task.FromResult(Report(id));
        var refreshed = await journal.RefreshAsync(First, default);
        Assert.Equal(run.Id, refreshed.Id);
        Assert.Equal(ReportCoverage.Detailed, refreshed.Report!.Coverage);
        await journal.ObserveAsync(Frame(Next, End), null, true, enabled.Token);
        Assert.DoesNotContain(Next, source.Queries);
        Assert.Contains(journal.Runs, r => r.MatchId == Next && r.Phase == RunPhase.Ended);
    }

    [Fact(Timeout = 60000)]
    public async Task OnlyConfirmedParticipantStartsAndEqualHeartbeatsDoNotRewriteInventory()
    {
        var service = new Source();
        using var store = new Store();
        await using var journal = new MatchJournal(service,store.Directory);
        var frame = Frame();
        await journal.ObserveAsync(GameLiveSnapshot.Disconnected,null,true);
        await journal.ObserveAsync(frame with { HasMidwayEvidence=false, CustomGameName=null },null,true);
        await journal.ObserveAsync(frame with { IsLocalParticipant=false },null,true);
        await journal.ObserveAsync(frame with { IsLocalParticipant=null },null,true);
        await journal.ObserveAsync(frame with { GameState="DOTA_GAMERULES_STATE_INIT" },null,true);
        Assert.Empty(journal.Runs);
        await journal.ObserveAsync(frame,null,false);
        var first = Assert.Single(journal.Runs);
        Assert.Equal((First,1,40,RunPhase.Recording),(first.MatchId,first.LocalPlayerSlot,first.LocalHeroId,first.Phase));
        var path = Assert.Single(Directory.GetFiles(Path.Combine(store.Directory,"matches")));
        var writeTime=File.GetLastWriteTimeUtc(path);
        await journal.ObserveAsync(frame with { GameTimeSeconds=241,CurrentGold=3500 },null,false);
        Assert.Same(first,Assert.Single(journal.Runs));
        Assert.Equal(writeTime,File.GetLastWriteTimeUtc(path));
        await journal.ObserveAsync(frame with { PlayerSlot=2,HeroId=25,HeroInternalName="npc_dota_hero_lina",
            InventorySlots=[new("slot8","item_blink")] },null,false);
        Assert.Same(first,Assert.Single(journal.Runs));
        await journal.ObserveAsync(frame with { HasInventoryData=false, InventorySlots=null },null,false);
        await journal.ObserveAsync(frame with { HasInventoryData=false, InventorySlots=null },null,false);
        var gap=Assert.Single(journal.Runs);
        Assert.Single(gap.Timeline,t=>t.Kind=="gap");
        Assert.Equal(new LiveInventorySlot("slot0","item_boots"),Assert.Single(gap.Timeline.Single(t=>t.Inventory is not null).Inventory!));
        await journal.ObserveAsync(frame with { InventorySlots=[new("slot8","item_boots")] },null,false);
        await journal.ObserveAsync(frame with { InventorySlots=[], OwnedItemKeys=[] },null,false);
        var inventories=Assert.Single(journal.Runs).Timeline.Where(t=>t.Inventory is not null).Select(t=>t.Inventory!).ToArray();
        Assert.Equal(3,inventories.Length);
        Assert.Equal(new("slot8","item_boots"),Assert.Single(inventories[1])); Assert.Empty(inventories[2]);
        Assert.Empty(service.Queries);
    }

    [Fact(Timeout = 60000)]
    public async Task InterruptedRunResumesAfterRestartAndNewOrDuplicateFinalsDoNotInterruptOtherRun()
    {
        var source = new Source();
        using var store = new Store();
        Guid id;
        await using(var previous=new MatchJournal(source,store.Directory))
        {
            await previous.ObserveAsync(Frame(),Plan(1),false);
            await previous.ReferenceChangedAsync(Plan(2));
            await previous.ObserveAsync(Frame() with { GameTimeSeconds=300 },Plan(2),false);
            id=Assert.Single(previous.Runs).Id;
        }
        await using var journal = new MatchJournal(source,store.Directory);
        await journal.Ready;
        var recovered=Assert.Single(journal.Runs);
        Assert.Equal(RunPhase.Interrupted,recovered.Phase);
        Assert.Equal([1,2],recovered.Timeline.Where(t=>t.ReferencePlan is not null).Select(t=>t.ReferencePlan!.Revision));
        await journal.ObserveAsync(Frame() with { HasMidwayEvidence=false,CustomGameName=null },Plan(2),false);
        Assert.Equal(RunPhase.Recording,Assert.Single(journal.Runs).Phase);
        Assert.Contains(journal.Runs[0].Timeline,t=>t.Kind=="resume");
        await journal.ObserveAsync(Frame(Next),null,false);
        Assert.Equal(RunPhase.Interrupted,journal.Runs.Single(r=>r.Id==id).Phase);
        await journal.ObserveAsync(Frame(First,End),null,true);
        await journal.ObserveAsync(Frame(First,End),null,true);
        Assert.Equal([First],source.Queries);
        Assert.Equal(RunPhase.Ended,journal.Runs.Single(r=>r.Id==id).Phase);
        Assert.Equal(RunPhase.Recording,journal.Runs.Single(r=>r.MatchId==Next).Phase);
        await journal.ObserveAsync(GameLiveSnapshot.Disconnected,null,false);
        Assert.Equal(RunPhase.Interrupted,journal.Runs.Single(r=>r.MatchId==Next).Phase);
        Assert.Null(journal.Runs.Single(r=>r.MatchId==Next).Report);
    }

    [Fact(Timeout = 60000)]
    public async Task AnonymousDraftAdoptsNumberOnceAndMergesWithManualReferenceWithoutDoubleCounting()
    {
        var source = new Source { File=Report(coverage:ReportCoverage.Basic) };
        using var store = new Store();
        Guid canonical;
        await using (var journal = new MatchJournal(source,store.Directory))
        {
            var reference=await journal.ImportAsync(Stream.Null,"fixture.json",default);
            canonical=reference.Id;
            Assert.Equal(RunPhase.Reference,reference.Phase);
            await journal.ObserveAsync(Frame(null),Plan(1),false);
            var draft=journal.Runs.Single(r=>r.MatchId is null);
            Assert.NotEqual(reference.Id,draft.Id);
            await journal.ObserveAsync(Frame(),Plan(1),false);
            var merged=Assert.Single(journal.Runs);
            Assert.Equal((canonical,RunPhase.Recording,ReportCoverage.Basic),(merged.Id,merged.Phase,merged.Report!.Coverage));
            Assert.Equal(1,merged.ReferencePlan!.Revision);
            Assert.Single(Directory.GetFiles(Path.Combine(store.Directory,"matches"),"*.json"));
            await journal.ObserveAsync(Frame(First,End),Plan(1),true);
            var ended=Assert.Single(journal.Runs); Assert.Equal(RunPhase.Ended,ended.Phase);
            Assert.Equal(ReportCoverage.Detailed,ended.Report!.Coverage);
        }
        await using var after=new MatchJournal(source,store.Directory);
        await after.Ready;
        Assert.Equal(canonical,Assert.Single(after.Runs).Id);
        await after.ObserveAsync(Frame(First,End),null,true);
        Assert.Single(after.Runs); Assert.Equal([First],source.Queries);
    }

    [Fact(Timeout = 60000)]
    public async Task AbsentIdIsNotGuessedAcrossDisconnectOrDifferentHero()
    {
        await using var journal=new MatchJournal(new Source(),null);
        await journal.ObserveAsync(Frame(null),null,false);
        await journal.ObserveAsync(GameLiveSnapshot.Disconnected,null,false);
        await journal.ObserveAsync(Frame(null) with { HeroInternalName="npc_dota_hero_lina", HeroId=25,PlayerSlot=2 },null,false);
        await journal.ObserveAsync(Frame(),null,false);
        Assert.Equal(2,journal.Runs.Count(r=>r.MatchId is null && r.Phase==RunPhase.Interrupted));
        Assert.Equal(Hero,journal.Runs.Single(r=>r.MatchId==First).HeroKey);
        Assert.Single(journal.Runs.Single(r=>r.MatchId==First).Timeline,t=>t.Kind=="hero");
    }

    [Fact(Timeout = 60000)]
    public async Task RepeatedAnonymousEndWaitsForIdWithoutMakingMultipleRuns()
    {
        var source=new Source();
        await using var journal=new MatchJournal(source,null);
        await journal.ObserveAsync(Frame(null),null,true);
        await journal.ObserveAsync(Frame(null,End),null,true);
        await journal.ObserveAsync(new GameLiveSnapshot(true,null,null,null,[],0) { HasInventoryData=false },null,true);
        await journal.ObserveAsync(Frame(null,End),null,true);
        var first=Assert.Single(journal.Runs);Assert.Equal(RunPhase.Ended,first.Phase);Assert.Empty(source.Queries);
        await journal.ObserveAsync(Frame(First,End),null,true);
        Assert.Equal(first.Id,Assert.Single(journal.Runs).Id);
        Assert.Equal([First],source.Queries);
    }

    [Fact(Timeout = 60000)]
    public async Task OtherMatchPostGameDoesNotInterruptCurrentOrClaimReferenceAsPersonal()
    {
        var source = new Source { File=Report(First) };
        await using var journal = new MatchJournal(source,null);
        var reference = await journal.ImportAsync(Stream.Null,"old.dem",default);
        await journal.ObserveAsync(Frame(Next),Plan(1),true);
        var current=journal.Runs.Single(r=>r.MatchId==Next);
        await journal.ObserveAsync(Frame(First, End),null,true);
        await journal.ObserveAsync(Frame(Next+1, End),null,true);
        await journal.ObserveAsync(Frame(Next+1, End) with { IsLocalParticipant=false, HasMidwayEvidence=false, CustomGameName="other" },null,true);
        Assert.Same(reference,journal.Runs.Single(r=>r.MatchId==First));
        Assert.Same(current,journal.Runs.Single(r=>r.MatchId==Next));
        Assert.Equal(RunPhase.Recording,current.Phase);
        Assert.Equal(2,journal.Runs.Count);
        Assert.Empty(source.Queries);
    }

    [Fact(Timeout = 60000)]
    public async Task FailedLookupKeepsPersonalEvidenceAndMissingDetailsCanBeCompletedButNotDowngraded()
    {
        var source=new Source { Get=(_,_)=>throw new HttpRequestException("离线") };
        await using var journal=new MatchJournal(source,null);
        await journal.ObserveAsync(Frame(),null,true);
        await journal.ObserveAsync(Frame(First,End),null,true);
        await journal.ObserveAsync(Frame(First,End),null,true);
        var saved=Assert.Single(journal.Runs);
        Assert.Equal(RunPhase.Ended,saved.Phase);Assert.Null(saved.Report);Assert.Contains(".dem",saved.Notice);Assert.Equal([First],source.Queries);
        source.Get=(id,_)=>Task.FromResult(Report(id,ReportCoverage.Basic));
        var pending=await journal.RefreshAsync(First,default);Assert.Equal(ReportCoverage.Basic,pending.Report!.Coverage);
        source.File=Report(hero:0) with { Source=ReportSource.Metadata };
        var detailed=await journal.ImportForMatchAsync(First,Stream.Null,"a.meta",default);
        Assert.Equal(saved.Id,detailed.Id);
        Assert.Equal(40,Assert.Single(detailed.Report!.Players).HeroId);
        var late=await journal.RefreshAsync(First,default);
        Assert.Equal(ReportCoverage.Detailed,late.Report!.Coverage);Assert.Equal(ReportSource.Metadata,late.Report.Source);
        source.File=Report(hero:25);
        await Assert.ThrowsAsync<InvalidDataException>(()=>journal.ImportAsync(Stream.Null,"wrong-slot.dem",default));
        Assert.Same(late,Assert.Single(journal.Runs));
        source.File=Report(Next);
        await Assert.ThrowsAsync<InvalidDataException>(()=>journal.ImportForMatchAsync(First,Stream.Null,"other.dem",default));
        Assert.Same(late,Assert.Single(journal.Runs));
    }

    [Theory(Timeout = 60000)]
    [InlineData(1, 74)]
    [InlineData(3, null)]
    public async Task RefreshExistingRunUsesUniqueHeroAndPersistsCorrectSlot(int recordedSlot, int? heroId)
    {
        using var store = new Store();
        var source = new Source { Get = (id, _) => Task.FromResult(Report(id, ReportCoverage.Basic) with {
            Players = [new() { Slot = 1, HeroId = 2 }, new() { Slot = 2, HeroId = 74 }] }) };
        Guid original;
        await using (var writer = new MatchJournal(source, store.Directory))
        {
            await writer.ObserveAsync(Frame(First, End) with {
                HeroInternalName = "npc_dota_hero_invoker", HeroId = heroId, PlayerSlot = recordedSlot }, null, false);
            original = Assert.Single(writer.Runs).Id;
        }
        await using (var reader = new MatchJournal(source, store.Directory))
        {
            await reader.Ready;
            var before = Assert.Single(reader.Runs);
            var refreshed = await reader.RefreshAsync(First, default);
            Assert.Equal(original, refreshed.Id);
            Assert.Equal(2, refreshed.LocalPlayerSlot);
            Assert.Equal(before.Timeline, refreshed.Timeline);
            Assert.Equal(2, refreshed.Report!.Players.Length);
        }
        await using var reopened = new MatchJournal(source, store.Directory);
        await reopened.Ready;
        var saved = Assert.Single(reopened.Runs);
        Assert.Equal((original, (int?)2, (int?)74), (saved.Id, saved.LocalPlayerSlot, saved.LocalHeroId));
    }

    [Theory(Timeout = 60000)]
    [InlineData(74, 74)]
    [InlineData(2, 40)]
    public async Task RefreshWrongSlotWithoutUniqueHeroLeavesHistoryUntouched(int firstHero, int secondHero)
    {
        using var store = new Store();
        var source = new Source { Get = (id, _) => Task.FromResult(Report(id) with {
            Players = [new() { Slot = 1, HeroId = firstHero }, new() { Slot = 2, HeroId = secondHero }] }) };
        await using var journal = new MatchJournal(source, store.Directory);
        await journal.ObserveAsync(Frame(First, End) with {
            HeroInternalName = "npc_dota_hero_invoker", HeroId = 74, PlayerSlot = 3 }, null, false);
        var before = Assert.Single(journal.Runs);
        var path = Path.Combine(store.Directory, "matches", before.Id.ToString("N") + ".json");
        var json = File.ReadAllText(path);
        await Assert.ThrowsAsync<InvalidDataException>(() => journal.RefreshAsync(First, default));
        Assert.Same(before, Assert.Single(journal.Runs));
        Assert.Equal(json, File.ReadAllText(path));
    }

    [Theory(Timeout = 60000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LegacyMetadataReopensAndRepeatedRefreshKeepsDamageOnItsOriginalSlot(bool hasSources)
    {
        const string muerta = "npc_dota_hero_muerta", spirit = "npc_dota_hero_void_spirit";
        using var store = new Store();
        // 旧版把实况槽位 3 直接写成琼英碧灵，另外三人的英雄编号为空。
        var legacy = new MatchRun
        {
            MatchId = Next, Phase = RunPhase.Ended, LocalHeroId = 138, HeroKey = muerta, LocalPlayerSlot = 3,
            Timeline = [new(DateTimeOffset.UnixEpoch, 0, "hero", HeroKey: muerta)],
            Report = new MatchReport
            {
                MatchId = Next, Source = ReportSource.Metadata, Coverage = ReportCoverage.Detailed, IsConfirmedMidway = true,
                Players = [
                    new() { Slot = 0 },
                    new() { Slot = 1, HeroDamage = 842351, UnitDamage = 0, Abilities = [new("muerta_gunslinger", 4)],
                        DamageSources = hasSources ? [new(muerta, "muerta_gunslinger", true, 220509)] : [] },
                    new() { Slot = 2 },
                    new() { Slot = 3, HeroId = 138, HeroDamage = 1001262, UnitDamage = 0, Abilities = [new("void_spirit_aether_remnant_dc", 4)],
                        DamageSources = hasSources ? [new(spirit, "void_spirit_aether_remnant_dc", true, 309804)] : [] }
                ]
            }
        };
        var dir = Directory.CreateDirectory(Path.Combine(store.Directory, "matches"));
        var path = Path.Combine(dir.FullName, legacy.Id.ToString("N") + ".json");
        await File.WriteAllBytesAsync(path, JsonSerializer.SerializeToUtf8Bytes(legacy, OverlayJsonContext.Default.MatchRun));
        var source = new Source { Get = (id, _) => Task.FromResult(Report(id, ReportCoverage.Basic) with {
            Players = [new() { Slot = 0, HeroId = 2 }, new() { Slot = 1, HeroId = 138 },
                new() { Slot = 2, HeroId = 25 }, new() { Slot = 3, HeroId = 126 }] }) };
        void Check(MatchRun run)
        {
            Assert.Equal(legacy.Id, run.Id);
            Assert.Equal(legacy.Timeline, run.Timeline);
            Assert.Equal(1, run.LocalPlayerSlot);
            Assert.Equal(ReportCoverage.Detailed, run.Report!.Coverage);
            var one = run.Report.Players.Single(p => p.Slot == 1);
            var three = run.Report.Players.Single(p => p.Slot == 3);
            Assert.Equal((138, 842351L, "muerta_gunslinger"), (one.HeroId, one.TotalDamage, one.Abilities.Single().Key));
            Assert.Equal((126, 1001262L, "void_spirit_aether_remnant_dc"), (three.HeroId, three.TotalDamage, three.Abilities.Single().Key));
        }
        await using (var journal = new MatchJournal(source, store.Directory))
        {
            await journal.Ready;
            var offline = Assert.Single(journal.Runs);
            if (hasSources) Check(offline);
            else
            {
                Assert.Null(offline.LocalPlayerSlot);
                Assert.All(offline.Report!.Players, p => Assert.Equal(0, p.HeroId));
            }
            Check(await journal.RefreshAsync(Next, default));
            var refreshed = await journal.RefreshAsync(Next, default);
            Check(refreshed);
            // 真实名单的冲突仍须拒绝，不能通过删除同槽校验来规避旧版误报。
            source.Get = (id, _) => Task.FromResult(Report(id, ReportCoverage.Basic) with {
                Players = [new() { Slot = 1, HeroId = 138 }, new() { Slot = 3, HeroId = 74 }] });
            await Assert.ThrowsAsync<InvalidDataException>(() => journal.RefreshAsync(Next, default));
            Assert.Same(refreshed, Assert.Single(journal.Runs));
        }
        await using var reopened = new MatchJournal(source, store.Directory);
        await reopened.Ready;
        Check(Assert.Single(reopened.Runs));
    }

    [Fact(Timeout = 60000)]
    public async Task MetadataUsesOnlyUnambiguousHeroSourcesAndPreservesExplicitIds()
    {
        var source = new Source { File = Report() with { Source = ReportSource.Metadata, Players = [
            new() { Slot = 0, DamageSources = [new(Hero,"attack",false,9)], HealingSources = [new("npc_dota_hero_lina","item_caduceus",true,4)] },
            new() { Slot = 1, DamageSources = [new(Hero,"attack",true,9)], HealingSources = [new("npc_dota_hero_lina","attack",true,4)] },
            new() { Slot = 2, DamageSources = [new("item_blink","attack",true,1)], BossSources = [new(Hero,"",true,2)] },
            new() { Slot = 3, HeroId = 40 }
        ] } };
        await using var journal = new MatchJournal(source, null);
        var run = await journal.ImportAsync(Stream.Null, "sample.meta", default);
        Assert.Equal(new[] { 25, 0, 0, 40 }, run.Report!.Players.Select(p => p.HeroId));
        Assert.Null(run.LocalPlayerSlot);
    }

    [Fact(Timeout = 60000)]
    public async Task ImportedDetailedReportRemainsReferenceUntilARealParticipantMatchesItsRoster()
    {
        var source = new Source();
        await using var journal = new MatchJournal(source, null, "27192093");
        var reference = await journal.ImportAsync(Stream.Null,"local.dem",default);
        Assert.Equal("27192093", reference.Report!.CatalogBuildAtImport);
        await journal.ObserveAsync(Frame() with { IsLocalParticipant=false }, null, true);
        Assert.Same(reference,Assert.Single(journal.Runs));
        await Assert.ThrowsAsync<InvalidDataException>(()=>journal.ObserveAsync(
            Frame() with { HeroId=25, HeroInternalName="npc_dota_hero_lina" },null,true));
        Assert.Same(reference,Assert.Single(journal.Runs));
        await journal.ObserveAsync(Frame() with { PlayerSlot=null },null,true);
        var personal=Assert.Single(journal.Runs);
        Assert.Equal(reference.Id,personal.Id);
        Assert.Equal(RunPhase.Ended,personal.Phase); // 已有可信终局，不因迟到的“进行中”帧退回。
        Assert.Equal(1,personal.LocalPlayerSlot); // 同场结算中唯一的剧毒术士。
        Assert.Empty(source.Queries);
        source.File=Report(coverage:ReportCoverage.Basic) with { CatalogBuildAtImport="旧版本" };
        var stillDetailed=await journal.ImportAsync(Stream.Null,"older.json",default);
        Assert.Equal("27192093",stillDetailed.Report!.CatalogBuildAtImport);
        Assert.Equal(ReportCoverage.Detailed,stillDetailed.Report.Coverage);
        source.File=Report() with {Won=false};
        await Assert.ThrowsAsync<InvalidDataException>(()=>journal.ImportAsync(Stream.Null,"contradictory.json",default));
        Assert.Same(stillDetailed,Assert.Single(journal.Runs));
    }

    [Fact(Timeout = 60000)]
    public async Task UnreadableHistoryIsPreservedAndOtherMatchesStillLoad()
    {
        using var store=new Store();
        var source=new Source();
        await using(var writer=new MatchJournal(source,store.Directory))
            await writer.ImportAsync(Stream.Null,"old.dem",default);
        var invalid=Path.Combine(store.Directory,"matches",Guid.NewGuid().ToString("N")+".json");
        File.WriteAllText(invalid,"{broken");
        await using var reader=new MatchJournal(source,store.Directory);
        await reader.Ready;
        Assert.Equal(First,Assert.Single(reader.Runs).MatchId);
        Assert.Contains("原文件已保留",reader.StartupNotice);
        Assert.Equal("{broken",File.ReadAllText(invalid));
    }

    [Fact(Timeout = 60000)]
    public async Task ClosingCancelsLookupAfterFlushingRecordingAndWaitsForSourceToExit()
    {
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var source=new Source { Get=async (id,ct)=>
        {
            started.TrySetResult();
            try { await Task.Delay(Timeout.Infinite,ct); }
            catch(OperationCanceledException) { cancelled.TrySetResult();await release.Task;throw; }
            return Report(id);
        }};
        using var store=new Store();
        var journal=new MatchJournal(source,store.Directory);
        await journal.ObserveAsync(Frame(),null,true);
        var end=journal.ObserveAsync(Frame(First,End),null,true);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(4));
        await journal.ObserveAsync(Frame(Next),null,false).WaitAsync(TimeSpan.FromSeconds(4));
        var stopping=journal.DisposeAsync().AsTask();
        try
        {
            await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(4));
            Assert.False(stopping.IsCompleted);
        }
        finally {release.TrySetResult();}
        await Task.WhenAll(stopping,end).WaitAsync(TimeSpan.FromSeconds(4));
        await using var reopened=new MatchJournal(new Source(),store.Directory);
        await reopened.Ready;
        Assert.Equal(2,reopened.Runs.Count);
        Assert.Equal(RunPhase.Ended,reopened.Runs.Single(r=>r.MatchId==First).Phase);
        Assert.Equal(RunPhase.Interrupted,reopened.Runs.Single(r=>r.MatchId==Next).Phase);
    }

    [Fact(Timeout = 60000)]
    public async Task LoopbackReadsLocalIdentifiersWithoutPersistingSteamIdentity()
    {
        using var store=new Store();
        await using var feed=new LocalHttpGsiStateFeed("journal-fixture",0);
        await using var journal=new MatchJournal(new Source(),store.Directory);
        await feed.StartAsync();
        using var http=new HttpClient(new HttpClientHandler { UseProxy=false }) { BaseAddress=new Uri($"http://127.0.0.1:{feed.Port}/") };
        async Task Post(string player,string map,string hero,string items,string provider="{}")
        {
            var body = $$"""{"auth":{"token":"journal-fixture"},"player":{{player}},"map":{{map}},"hero":{{hero}},"items":{{items}},"provider":{{provider}}}""";
            using var reply=await http.PostAsync("/",new StringContent(body,Encoding.UTF8,"application/json"));
            Assert.Equal(HttpStatusCode.OK,reply.StatusCode);
            await journal.ObserveAsync(feed.CurrentSnapshot,null,false);
        }
        const string hero="""{"id":40,"name":"npc_dota_hero_venomancer","aghanims_scepter":false,"aghanims_shard":true}""";
        const string map="""{"game_state":"DOTA_GAMERULES_STATE_GAME_IN_PROGRESS","matchid":"9124305336","game_time":600}""";
        const string item="""{"neutral0":{"name":"item_dark_carnival_souvenir_activator"},"slot8":{"name":"item_boots"}}""";
        const string self="""{"steamid":76561198000000001}""";
        await Post("""{"steamid":"76561198000000001","activity":"menu"}""",map,hero,item,self);
        await Post("""{"steamid":"76561198000000002","activity":"playing"}""",map,hero,item,self);
        await Post("""{"team2":{"player0":{}}}""",map,hero,item);
        Assert.Empty(journal.Runs);
        await Post("""{"steamid":"76561198000000001","playerid":1}""",map,hero,item);
        var s=feed.CurrentSnapshot;
        Assert.Equal((First,1,40,true,true),(s.MatchId,s.PlayerSlot,s.HeroId,s.HasMidwayEvidence,s.IsLocalParticipant));
        Assert.Equal((false,true),(s.HasScepter,s.HasShard));
        var run=Assert.Single(journal.Runs);
        Assert.Contains(run.Timeline,t=>t.Inventory?.Any(i=>i.Slot=="slot8" && i.Key=="item_boots")==true);
        var file=File.ReadAllText(Assert.Single(Directory.GetFiles(Path.Combine(store.Directory,"matches"))));
        Assert.DoesNotContain("76561198000000001",file);Assert.DoesNotContain("journal-fixture",file);
        await Post("""{"player_slot":1,"activity":"playing"}""",
            """{"customgamename":"dark_carnival","game_state":"DOTA_GAMERULES_STATE_POST_GAME","matchid":9124305336}""",hero,"{}");
        Assert.Equal(RunPhase.Ended,Assert.Single(journal.Runs).Phase);
    }
}


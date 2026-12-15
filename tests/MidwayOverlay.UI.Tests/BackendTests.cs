using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.UI.Tests;

public sealed class BackendTests
{
    [Fact]
    public void GuideUsesGameBadgeNumbersForEncounterThresholds()
    {
        var pack = new EmbeddedFullPackDataProvider().LoadPack();
        var finale = pack.Bosses.Single(b => b.Key == "combat_15_cogliacci");
        var encore = pack.Bosses.Single(b => b.Key == "combat_16_cogliacci_transformed");
        Assert.Contains(finale.Mechanics, m => m.Contains("难度 1～3") && m.Contains("花衣小丑（难度 4）"));
        Assert.Contains("难度 4（花衣小丑）", encore.UnlockNote);
        Assert.Contains(encore.Mechanics, m => m.Contains("花衣小丑（难度 4）"));
        var egg = pack.NpcDeals.Single(n => n.Name == "蛋叔");
        Assert.Contains("难度 2 起", egg.Penalty);
    }

    [Fact]
    public void FullPackContainsOnlyReferencedWebpsAndResolvesEveryRecipe()
    {
        var provider = new EmbeddedFullPackDataProvider();
        var pack = provider.LoadPack();
        Assert.Same(pack, provider.LoadPack());
        var activity = new ActivityCatalog(pack);
        Assert.True(EmbeddedFullPackDataProvider.MatchesGuide(pack, activity));
        Assert.Equal(OverlayDataPack.CurrentSchemaVersion, pack.SchemaVersion);
        Assert.Equal(24, pack.DataRevision.Length);
        Assert.Equal(830, activity.Entries.Count(e => e.Kind == "affix"));
        Assert.Equal(184, activity.Entries.Count(e => e.Kind == "souvenir"));
        Assert.Equal(4, activity.Entries.Count(e => e.Kind == "historicalAffix"));
        Assert.Contains(pack.PackKind, new[] { "full", "full-local-art" });
        Assert.Equal((31, 209, 6, 9, 16, 36), (pack.Heroes.Count, pack.Equipment.Count,
            pack.BonusRounds.Count, pack.Bosses.Count, pack.RoundTimeline.Count, pack.NpcDeals.Count));

        // Schema v2 全量图鉴覆盖校验
        Assert.Equal(184, pack.Souvenirs!.Count);
        Assert.Equal(28, pack.Achievements!.Count);
        Assert.Equal(8, pack.BlessingsTree!.Tracks.Count);
        Assert.Equal(64, pack.BlessingsTree.Tracks.Sum(t => t.Nodes.Count));
        Assert.Equal(146, pack.BlessingsTree.TotalCost);
        Assert.Equal(20, pack.Mechanics!.Elites.Count);
        Assert.Equal(36, pack.Stages!.Count);
        Assert.Equal(52, pack.EnemyUnits!.Count);
        Assert.True(pack.AssetManifest!.Count >= 870);
        string probeSvg = pack.SvgAssets is { Count: > 0 } && pack.SvgAssets.TryGetValue("blessing:starting_gold", out var embeddedSvg)
            ? embeddedSvg
            : "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\"><path d=\"M12 2L22 12L12 22L2 12Z\"/></svg>";
        using var svgProbe = SvgIconRasterizer.RenderToSkBitmap(probeSvg, 48, 48);
        Assert.NotNull(svgProbe);

        var keys = pack.Equipment.Select(e => e.Key).ToHashSet();
        var icons = pack.Heroes.Select(h => h.IconKey)
            .Concat(pack.Heroes.SelectMany(h => (h.BaseAbilities ?? []).Select(a => a.IconKey)))
            .Concat(pack.Equipment.Select(e => e.IconKey))
            .Concat(pack.Bosses.Select(b => b.IconKey))
            .Concat(pack.BonusRounds.SelectMany(b => b.Skills.Select(s => s.IconKey)))
            .Concat(pack.NpcDeals.Select(n => n.IconKey))
            .Concat(pack.WebAffixes!.Select(a => a.IconKey))
            .Concat(pack.Souvenirs.Select(s => s.IconKey))
            .Concat(pack.BlessingsTree.Tracks.SelectMany(t => t.Nodes.Select(n => n.IconKey)))
            .Concat(pack.Mechanics.SocketTools.Select(t => t.IconKey))
            .Concat(pack.Maps!.Values.Select(m => m.IconKey))
            .Concat(pack.EnemyUnits.Values.SelectMany(u => u.Abilities.Select(a => a.IconKey)))
            .Concat((pack.StageMechanicsCards ?? []).Select(c => c.IconKey))
            .Concat((pack.AllBosses ?? []).Select(b => b.IconKey))
            .Concat((pack.AllBonusRounds ?? []).SelectMany(b => b.Skills.Select(s => s.IconKey).Prepend(b.IconKey)))
            .Concat((pack.Intermission?.OptionalObjectives.Types ?? []).Select(t => t.IconKey))
            .Concat((pack.Intermission?.AirlockNpcs ?? []).Select(n => n.IconKey))
            .Concat((pack.Intermission?.VipNpcs ?? []).Select(v => v.IconKey))
            .Concat((pack.GameUpdates ?? []).SelectMany(u => u.Heroes.Select(h => h.IconKey).Concat(u.Sections.SelectMany(s => s.Objects.Select(o => o.IconKey)))))
            .Concat(activity.Entries.Select(e => e.IconKey))
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .ToHashSet(StringComparer.Ordinal);
        if (pack.UsesLocalArt)
        {
            Assert.Empty(pack.WebpAssets);
            Assert.Empty(pack.SvgAssets ?? new Dictionary<string, string>());
            Assert.Empty(icons.Except(pack.AssetManifest.Keys).Except(ActivityCatalog.ExtraIcons.Keys));
        }
        else
        {
            var availableAssets = pack.WebpAssets.Keys.Concat(pack.SvgAssets!.Keys).ToHashSet(StringComparer.Ordinal);
            Assert.Empty(icons.Except(availableAssets).Except(ActivityCatalog.ExtraIcons.Keys));
            Assert.All(pack.WebpAssets.Keys, k => Assert.Contains(k, pack.AssetManifest.Keys));
            Assert.All(pack.SvgAssets.Keys, k => Assert.Contains(k, pack.AssetManifest.Keys));
            foreach (string data in pack.WebpAssets.Values)
            {
                var bytes = Convert.FromBase64String(data);
                Assert.True(bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8));
            }
        }
        Assert.All(pack.Equipment, e => Assert.True(e.BuildsInto.Concat(e.Recipe?.Components ?? []).All(keys.Contains)));
        Assert.Equal(128, pack.Equipment.Count(e => e.Recipe is not null));
        var extras = pack.Equipment.Where(e => e.Kind == "antique_extra").ToArray();
        Assert.Equal(28, extras.Length);
        Assert.Equal(7, extras.Count(e => e.AntiqueAvailability == "recipe" && e.Recipe is not null));
        Assert.Equal(20, extras.Count(e => e.AntiqueAvailability == "unconfirmed" && e.Recipe is null));
        var obsolete = Assert.Single(extras, e => e.AntiqueAvailability == "disabled");
        Assert.Equal("item_dc_imp_claw", obsolete.Key);
        Assert.Null(obsolete.Recipe);
        Assert.Equal("配置标价 2,300 金", obsolete.FormatCost());
        Assert.All(pack.Heroes, hero => Assert.DoesNotContain(hero.ExtraAntiques, e => e.Key == obsolete.Key));
        Assert.Equal(9, pack.Equipment.Sum(e => e.Recipe?.AlternativeRoutes?.Count ?? 0));
        int expectedLtoAntiques = pack.SourceBuildId == "27273056" ? 125 : 123;
        Assert.Equal(expectedLtoAntiques, pack.Heroes.Sum(h => h.LtoAntiques?.Count ?? 0));
        Assert.Equal(27, pack.Equipment.Count(e => e.IsLto && e.IsEquippable));
        int expectedLtoComponents = pack.SourceBuildId == "27273056" ? 15 : 17;
        Assert.Equal(expectedLtoComponents, pack.Equipment.Count(e => e.Kind == "component" && e.IsLto && e.IsEquippable));
        Assert.Contains("qiqiuzhe", pack.Heroes.Single(h => h.Name == "祈求者").SearchKey);
        Assert.Contains("170点生命值", pack.Equipment.Single(e => e.Key == "item_soul_ring").Abilities[0].Body);
        Assert.DoesNotMatch(@"<[^>]+>|%[A-Za-z_]\w*%", JsonSerializer.Serialize(
            pack with { WebpAssets = new Dictionary<string, string>(), SvgAssets = new Dictionary<string, string>() },
            OverlayJsonContext.Default.OverlayDataPack).Replace("\\u003C", "<").Replace("\\u003E", ">"));
        Assert.Equal([2,3,6,7,8,11,12,13], pack.RoundTimeline.Where(r => r.HasVipWindow).Select(r => r.Round));
        Assert.Equal([5,10,14,15,16], pack.RoundTimeline.Where(r => !r.HasShrine).Select(r => r.Round));
        Assert.Equal("商店花费降低 10%", pack.NpcDeals.Single(n => n.Key == "ev-18").Benefit);
        // 客户端配置为力量 +10、智力 -5（旧版选项说明曾误写为 -10，Build 27397758 已对齐配置）。
        Assert.Contains("智力 -5", pack.NpcDeals.Single(n => n.Key == "ev-13").Penalty);
        Assert.Equal(20, pack.NpcDeals.Count(n => n.Key.StartsWith("ev-", StringComparison.Ordinal)));
        Assert.DoesNotContain(pack.BonusRounds, b => b.Key == "bonus_chicken");
        Assert.Contains(pack.Bosses, b => b.Key == "combat_15_aghanim" && b.Name == "法师之巅");
    }

    [AvaloniaFact]
    public void HeroSpecificOffersAndAlternativeRoutesUseTheActualMaterials()
    {
        using var windows = new NoOpWindowOverlayService();
        var feed = new NoOpGsiStateFeed();
        using var vm = CreateVm(windows, feed, new InMemoryPreferencesStore());
        vm.SelectHero("祈求者");
        Assert.Contains(vm.FilteredEquipment, e => e.Key == "item_dc_minotaur_horn" && e.SourceBadge == "特惠材料可合");
        var trident = vm.FilteredEquipment.Single(e => e.Key == "item_dc_trident");
        var snapshot = new GameLiveSnapshot(true, "npc_dota_hero_invoker", null, 1200,
            ["item_kaya_and_sange", "item_yasha"], 100);
        feed.PushSnapshot(snapshot);
        Assert.Contains(trident.Components, c => c.Key == "item_kaya_and_sange" && c.IsOwned);
        Assert.Equal(1000, trident.RemainingGold);
        vm.CycleRecipeCommand.Execute(trident);
        Assert.Contains(trident.Components, c => c.Key == "item_sange_and_yasha");
        vm.ToggleReverseLookupComponent("item_yasha_and_kaya");
        Assert.Contains(trident, vm.FilteredEquipment);
        Assert.Contains(trident.Components, c => c.Key == "item_yasha_and_kaya");
        vm.TogglePinEquipment(trident);
        feed.PushSnapshot(snapshot with { HeroInternalName = "npc_dota_hero_hoodwink" });
        Assert.DoesNotContain(vm.FilteredEquipment, e => e.Key == "item_dc_minotaur_horn" || e.Key == trident.Key);
        var pinned = Assert.Single(vm.PinnedHud.PinnedRecipes);
        Assert.Equal(trident.Key, pinned.Key);
        Assert.Contains(pinned.Components, c => c.Key == "item_kaya_and_sange" && c.IsOwned);
        Assert.Equal("还差 1,000 金", pinned.RemainingGoldText);
    }

    [Theory]
    [InlineData("{broken")]
    [InlineData("{}")]
    [InlineData("null")]
    public void CorruptPreferencesArePreservedBeforeReturningDefaults(string broken)
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "user_prefs.json");
        File.WriteAllText(path, broken);
        var store = new FileUserPreferencesStore(path);
        Assert.Equal(UserOverlayPrefs.Default, store.Load());
        Assert.Equal(broken, File.ReadAllText(Assert.Single(Directory.GetFiles(temp.Path, "*.corrupt-*"))));
        store.Save(UserOverlayPrefs.Default with { SelectedHeroName = "斧王" });
        Assert.Equal("斧王", new FileUserPreferencesStore(path).Load().SelectedHeroName);
        Assert.Empty(Directory.GetFiles(temp.Path, "*.tmp"));
    }

    [Fact]
    public void InstallerFollowsSecondaryLibraryAndDoesNotOverwriteEditedConfig()
    {
        using var temp = new TempDirectory();
        var steam = Path.Combine(temp.Path, "Steam");
        Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
        var lib = Path.Combine(temp.Path, "游戏库");
        var dota = Path.Combine(lib, "steamapps", "common", "dota 2 beta", "game", "dota");
        Directory.CreateDirectory(dota);
        File.WriteAllText(Path.Combine(dota, "gameinfo.gi"), "fixture");
        File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
            $"\"libraryfolders\"\n{{\n \"1\"\n {{\n  \"path\" \"{lib.Replace("\\", "\\\\")}\"\n }}\n}}");
        Assert.Equal(dota, GsiConfigInstaller.FindDotaDirectory(steam));
        Assert.False(Directory.Exists(Path.Combine(dota, "cfg")));
        var token = GsiConfigInstaller.GetOrCreateToken(temp.Path);
        Assert.Equal(token, GsiConfigInstaller.GetOrCreateToken(temp.Path));
        var path = GsiConfigInstaller.Install(dota, token);
        Assert.Equal(path, GsiConfigInstaller.Install(dota, token));
        string cfg = File.ReadAllText(path);
        Assert.Contains("http://127.0.0.1:41955/", cfg);
        Assert.Contains($"\"token\" \"{token}\"", cfg);
        Assert.Contains("\"heartbeat\" \"5.0\"", cfg);
        File.WriteAllText(path, "existing user config");
        Assert.Throws<IOException>(() => GsiConfigInstaller.Install(dota, token));
        Assert.Equal("existing user config", File.ReadAllText(path));
    }

    [AvaloniaFact]
    public async Task LocalPostUpdatesHeroGoldAndCountsEachInventorySlot()
    {
        await using var feed = new LocalHttpGsiStateFeed("fixture", 0);
        using var windows = new NoOpWindowOverlayService();
        using var vm = CreateVm(windows, feed, new InMemoryPreferencesStore());
        await feed.StartAsync();
        using var http = Client(feed);
        const string game = """
            {"auth":{"token":"fixture"},"hero":{"name":"npc_dota_hero_crystal_maiden"},"player":{"gold":2600},
             "map":{"game_time":-12},"items":{"slot0":{"name":"item_boots"},"slot6":{"name":"item_mithril_hammer"},
             "slot7":{"name":"item_gauntlets"},"slot8":{"name":"item_ring_of_protection"},
             "stash5":{"name":"item_gauntlets"},"neutral0":{"name":"item_dc_telescope"},
             "slot2":{"name":"empty"},"slot9":{"name":"ignored"},"stash6":{"name":"ignored"},
             "previously":{"name":"ignored"}}}
            """;
        Assert.Equal(HttpStatusCode.OK, await Post(http, game));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("水晶室女", vm.SelectedHero?.Name);
        Assert.Equal(2600, vm.CurrentGold);
        Assert.False(vm.HasActiveShopShelf);
        Assert.Equal(0, vm.ShopPaidRerollCount);
        Assert.Equal(-12, feed.CurrentSnapshot.GameTimeSeconds);
        Assert.Equal(["item_boots", "item_dc_telescope", "item_gauntlets", "item_gauntlets",
            "item_mithril_hammer", "item_ring_of_protection"], feed.CurrentSnapshot.OwnedItemKeys.Order(StringComparer.Ordinal));
        var ring = vm.FilteredEquipment.Single(e => e.Key == "item_soul_ring");
        Assert.Equal(3, ring.OwnedComponentCount);
        Assert.Equal(350, ring.RemainingGold);
        Assert.Equal(2450, vm.FilteredEquipment.Single(e => e.Key == "item_black_king_bar").RemainingGold);
        Assert.True(ring.CanAffordNow);
        vm.IsHeroPickerOpen = true;
        Assert.Equal(HttpStatusCode.OK, await Post(http, game));
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.IsHeroPickerOpen);
        Assert.Equal(HttpStatusCode.OK, await Post(http, """{"auth":{"token":"fixture"},"hero":null,"player":{"gold":null},"items":null}"""));
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.IsGsiConnected);
        Assert.Null(vm.CurrentGold);
        Assert.Empty(feed.CurrentSnapshot.OwnedItemKeys);
        Assert.Equal(0, ring.OwnedComponentCount);
        Assert.Equal("水晶室女", vm.SelectedHero?.Name);
    }

    [AvaloniaFact]
    public async Task ReceivedPushNeedsRecognizedHeroGoldAndInventoryToReportSync()
    {
        await using var feed = new LocalHttpGsiStateFeed("fixture", 0);
        using var windows = new NoOpWindowOverlayService();
        using var vm = CreateVm(windows, feed, new InMemoryPreferencesStore());
        await feed.StartAsync();
        using var http = Client(feed);
        async Task Check(string fields, string expected)
        {
            Assert.Equal(HttpStatusCode.OK, await Post(http, """{"auth":{"token":"fixture"}""" + fields + "}"));
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.IsGsiConnected);
            Assert.Equal(expected, vm.GsiStatusText);
        }

        const string hero = ""","hero":{"name":"npc_dota_hero_crystal_maiden"}""";
        const string gold = ""","player":{"gold":0}""";
        const string emptyInventory = ""","items":{"slot8":{"name":"empty"}}""";
        Assert.Equal("手动模式", vm.GsiStatusText);
        await Check("", "已收到推送");
        await Check(hero + gold, "已收到推送");
        await Check(hero + emptyInventory, "已收到推送");
        await Check(gold + emptyInventory, "已收到推送");
        await Check(hero + gold + emptyInventory, "数据已同步");
        Assert.Equal(0, vm.CurrentGold);
        // 即使上次的英雄仍在界面上，也不能用它补齐本次推送。
        await Check(""","hero":{"name":"unknown_hero"}""" + gold + emptyInventory, "已收到推送");
        Assert.Equal("水晶室女", vm.SelectedHero?.Name);
        foreach (string invalidItems in new[] { "null", "[]", """{"team2":{"player0":{}}}""", """{"slot0":{}}""" })
            await Check(hero + gold + ""","items":""" + invalidItems, "已收到推送");
        await Check(hero + gold + ""","items":{}""", "数据已同步");
        await feed.StopAsync();
        Dispatcher.UIThread.RunJobs();
        Assert.False(vm.IsGsiConnected);
        Assert.Equal("手动模式", vm.GsiStatusText);
    }

    [AvaloniaFact]
    public async Task LiveInventoryReplacesManualMarksAndSoldMaterialsStayRemoved()
    {
        await using var feed = new LocalHttpGsiStateFeed("fixture", 0);
        using var windows = new NoOpWindowOverlayService();
        using var vm = CreateVm(windows, feed, new InMemoryPreferencesStore());
        await feed.StartAsync();
        using var http = Client(feed);
        const string hammer = "item_mithril_hammer";
        vm.SelectHero("水晶室女");
        var bkb = vm.FilteredEquipment.Single(e => e.Key == "item_black_king_bar");
        vm.TogglePinEquipment(bkb);
        void CheckCost(int missing, bool owned)
        {
            Assert.Equal(missing, bkb.RemainingGold);
            Assert.Equal(owned, bkb.Components.Single(c => c.Key == hammer).IsOwned);
            var pinned = Assert.Single(vm.PinnedHud.PinnedRecipes);
            Assert.Equal(bkb.RemainingGoldText, pinned.RemainingGoldText);
            Assert.Equal(owned, pinned.Components.Single(c => c.Key == hammer).IsOwned);
        }
        async Task Push(string fields)
        {
            Assert.Equal(HttpStatusCode.OK, await Post(http, """{"auth":{"token":"fixture"}""" + fields + "}"));
            Dispatcher.UIThread.RunJobs();
        }

        vm.ToggleComponentOwnedManual(hammer);
        await Push("");
        Assert.True(vm.ToggleComponentOwnedManualCommand.CanExecute(hammer));
        CheckCost(2450, true);
        // 背包先到时，即使玩家原来手动勾选的秘银锤确实在包里，也要改用实际数量。
        await Push(""","items":{"slot0":{"name":"item_mithril_hammer"},"slot1":{"name":"item_boots"}}""");
        Assert.False(vm.ToggleComponentOwnedManualCommand.CanExecute(hammer));
        vm.ToggleComponentOwnedManual("item_ogre_axe");
        CheckCost(2450, true);
        await Push(""","items":{"slot0":{"name":"empty"},"slot1":{"name":"item_boots"},"slot8":{"name":"item_mithril_hammer"}}""");
        CheckCost(2450, true);
        await Push(""","items":{"slot1":{"name":"item_boots"},"slot8":{"name":"empty"}}""");
        CheckCost(4050, false);
        await Push("");
        Assert.True(vm.ToggleComponentOwnedManualCommand.CanExecute(hammer));
        CheckCost(4050, false);
        vm.ToggleComponentOwnedManual(hammer);
        CheckCost(2450, true);
        await Push(""","items":{}""");
        Assert.False(vm.ToggleComponentOwnedManualCommand.CanExecute(hammer));
        CheckCost(4050, false);
        await feed.StopAsync();
        Dispatcher.UIThread.RunJobs();
        CheckCost(4050, false);
        vm.ToggleComponentOwnedManual(hammer);
        CheckCost(2450, true);
    }

    [Fact]
    public async Task ListenerRejectsForeignRequestsAndExpiresOnlyValidHeartbeats()
    {
        await using var feed = new LocalHttpGsiStateFeed("fixture", 0, TimeSpan.FromMilliseconds(200));
        await feed.StartAsync();
        using var http = Client(feed);
        var expired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        feed.SnapshotReceived += (_, s) => { if (!s.IsConnected) expired.TrySetResult(); };
        using (var get = await http.GetAsync("/")) Assert.Equal(HttpStatusCode.MethodNotAllowed, get.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, await Post(http, """{"auth":{"token":"wrong"}}"""));
        Assert.Equal(HttpStatusCode.OK, await Post(http, "{"));
        Assert.False(feed.CurrentSnapshot.IsConnected);
        Assert.Equal(HttpStatusCode.OK, await Post(http, """{"auth":{"token":"fixture"}}"""));
        Assert.True(feed.CurrentSnapshot.IsConnected);
        using var incomplete = new TcpClient();
        await incomplete.ConnectAsync(IPAddress.Loopback, feed.Port);
        await incomplete.GetStream().WriteAsync("POST / HTTP/1.1\r\n"u8.ToArray());
        await expired.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(feed.CurrentSnapshot.IsConnected);
        await feed.StopAsync().WaitAsync(TimeSpan.FromSeconds(3));
        await feed.StartAsync();
        using var resumed = Client(feed);
        Assert.Equal(HttpStatusCode.OK, await Post(resumed, """{"auth":{"token":"fixture"}}"""));
        Assert.True(feed.CurrentSnapshot.IsConnected);
    }

    [AvaloniaFact]
    public void ForegroundRestoresOnlyRequestedWindowsAndPrefsKeepDragPosition()
    {
        using var temp = new TempDirectory();
        var store = new FileUserPreferencesStore(Path.Combine(temp.Path, "prefs.json"));
        using var windows = new NoOpWindowOverlayService();
        using var vm = CreateVm(windows, new NoOpGsiStateFeed(), store);
        var session = new OverlayWindowSession(vm, windows);
        session.Drawer.Show();
        vm.RememberHudPosition(new(-1400, 110));
        vm.SelectHero("斧王");
        vm.AnchorSide = OverlayAnchorSide.TopLeft;
        vm.TogglePinBonusRound(vm.BonusRounds[0]);
        Assert.True(session.Hud.IsVisible);
        windows.RaiseToggleDrawerForTest();
        Assert.False(session.Drawer.IsVisible);
        windows.RaiseGameWindowChangedForTest(new(false, default));
        Assert.False(session.Hud.IsVisible);
        windows.RaiseGameWindowChangedForTest(new(true, new(-1920, 0, 1920, 1080)));
        Assert.True(session.Hud.IsVisible);
        Assert.False(session.Drawer.IsVisible);
        windows.RaiseTogglePassThroughForTest();
        Assert.True(session.Hud.IsHitTestVisible);
        var saved = store.Load();
        Assert.Equal((-1400, 110, "斧王", OverlayAnchorSide.TopLeft, false),
            (saved.PinnedHudX, saved.PinnedHudY, saved.SelectedHeroName, saved.AnchorSide, saved.IsClickThroughLocked));
        Assert.Equal(vm.BonusRounds[0].Key, saved.PinnedBonusRoundKey);
        session.Hud.Close();
        session.Drawer.Close();
    }

    [Fact]
    public void DockingUsesPhysicalPixelsOnScaledAndNegativeOriginScreens()
    {
        var game = new PixelRect(-2560, -200, 2560, 1440);
        var size = new PixelSize(636, 1110);
        Assert.Equal(new PixelPoint(-2536, -104), OverlayPlacement.Drawer(game, size, 1.5));
        Assert.Equal(new PixelPoint(0, 680), OverlayPlacement.Clamp(new(-4000, 9000), new(292, 400), new(0, 0, 1920, 1080)));
    }

    [AvaloniaFact]
    public void StartupSearchAndFilteringNeverSelectAHeroOrItemImplicitly()
    {
        var prefs = new InMemoryPreferencesStore();
        prefs.Save(UserOverlayPrefs.Default with {SelectedHeroName = "水晶室女", PinnedEquipmentKeys = ["item_black_king_bar"]});
        using var windows = new NoOpWindowOverlayService();
        using var vm = CreateVm(windows, new NoOpGsiStateFeed(), prefs);
        Assert.Null(vm.SelectedHero);
        Assert.Null(vm.SelectedEquipment);
        Assert.Single(vm.PinnedHud.PinnedRecipes);
        var roster = vm.FilteredHeroes.Select(h => h.Profile).ToArray();
        var expected = ("axe crystal_maiden dark_seer gyrocopter hoodwink kunkka " +
            "legion_commander lina shredder sniper venomancer void_spirit " +
            "kez largo marci mirana muerta snapfire techies troll_warlord bex " +
            "arc_warden dazzle invoker keeper_of_the_light mars oracle spirit_breaker ursa windrunner dawnbreaker").Split(' ');
        Assert.Equal(expected, roster.Select(h => h.Slug));
        Assert.Equal(21, roster.TakeWhile(h => !h.RequiresChapter2).Count());
        Assert.All(roster.Skip(21), h => Assert.True(h.RequiresChapter2));
        vm.HeroPickerQuery = "智力";
        Assert.Equal(roster.Where(h => h.PrimaryAttr == "智力"), vm.FilteredHeroes.Select(h => h.Profile));
        vm.HeroPickerQuery = "";
        Assert.Equal(roster, vm.FilteredHeroes.Select(h => h.Profile));
        vm.SelectHero("水晶室女");
        vm.EquipmentQuery = "bkb";
        Assert.Null(vm.SelectedEquipment);
        var bkb = Assert.Single(vm.FilteredEquipment, e => e.Key == "item_black_king_bar");
        vm.ToggleEquipmentDetailCommand.Execute(bkb);
        Assert.Same(bkb, vm.SelectedEquipment);
        vm.ToggleEquipmentDetailCommand.Execute(bkb);
        Assert.Null(vm.SelectedEquipment);
        vm.SelectEquipment(bkb);
        vm.EquipmentQuery = "无此装备";
        vm.EquipmentQuery = "";
        Assert.Null(vm.SelectedEquipment);
        vm.SelectHero(null);
        Assert.Null(vm.SelectedHero);
        Assert.Equal(209, vm.FilteredEquipment.Count);
        Assert.Single(vm.PinnedHud.PinnedRecipes);
    }

    [AvaloniaFact]
    public void SizeAndAppearanceRoundTripWithoutSavingAnIncidentalResize()
    {
        using var temp = new TempDirectory();
        var store = new FileUserPreferencesStore(Path.Combine(temp.Path, "prefs.json"));
        using var service = new NoOpWindowOverlayService();
        using var vm = CreateVm(service, new NoOpGsiStateFeed(), store);
        var session = new OverlayWindowSession(vm, service);
        session.Drawer.Show();
        try
        {
            vm.SwitchSectionCommand.Execute("Options");
            var o = vm.Options;
            o.DrawerWidth = "30"; o.HudWidth = "0";
            o.SaveCommand.Execute(null);
            Assert.True(o.IsError); Assert.Equal(424, session.Drawer.Width);
            o.DrawerWidth = "500"; o.AutoDrawerHeight = false; o.DrawerHeight = "0"; o.HudWidth = "320";
            Assert.False(o.CanSave);
            o.DrawerHeight = "620";
            o.AutoHudHeight = false; o.HudHeight = "0";
            Assert.False(o.CanSave);
            o.HudHeight = "160";
            o.ThemeName = "奥术紫"; o.DrawerOpacity = 72; o.HudOpacity = 42; o.ScalePercent = 110;
            o.SharpCorners = true; o.CompactHud = true; o.SaveCommand.Execute(null);
            Assert.False(o.IsError);
            Assert.Equal((500d, 620d, 320d, 160d), (session.Drawer.Width, session.Drawer.Height, session.Hud.Width, session.Hud.Height));
            Assert.Equal(Avalonia.Controls.SizeToContent.Manual, session.Hud.SizeToContent);
            Assert.True(vm.PinnedHud.Compact);
            Assert.Equal((byte)184, ((Avalonia.Media.SolidColorBrush)session.Drawer.Resources["Brush.Paper"]!).Color.A);
            Assert.Equal((byte)107, ((Avalonia.Media.SolidColorBrush)session.Hud.Resources["Brush.HudBg"]!).Color.A);
            session.Drawer.Width = 552;
            Dispatcher.UIThread.RunJobs();
            session.Drawer.UpdateLayout();
            Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(552, session.Drawer.ClientSize.Width);
            vm.Options.UseCurrentSizesCommand.Execute(null);
            Assert.Equal("552", o.DrawerWidth);
            vm.RememberHudPosition(new(-17, 40));
            var read = store.Load();
            Assert.Equal(new OverlayWindowSizes(500, 620, 320, 160), read.WindowSizes);
            Assert.Equal(vm.Appearance, read.Style);
            using var next = CreateVm(service, new NoOpGsiStateFeed(), store);
            var reopened = new OverlayWindowSession(next, service);
            Assert.Equal((500d, 620d), (reopened.Drawer.Width, reopened.Drawer.Height));
            Assert.Equal("奥术紫", next.Options.ThemeName);
            next.Options.RestoreDefaultsCommand.Execute(null);
            next.Options.SaveCommand.Execute(null);
            Assert.Equal(Avalonia.Controls.SizeToContent.Height, reopened.Hud.SizeToContent);
            Assert.Equal(OverlayWindowSizes.Default, store.Load().WindowSizes);
            reopened.Hud.Close(); reopened.Drawer.Close();
        }
        finally { session.Hud.Close(); session.Drawer.Close(); }
    }

    [AvaloniaFact]
    public void LegacyPrefsAdoptBracketDefaultsAndKeepOtherSettingsOnSaveAndRestart()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "user_prefs.json");
        File.WriteAllText(path, """
            {"selectedHeroName":"斧王","anchorSide":1,"isClickThroughLocked":false,
             "craftedAntiqueKeys":["item_dc_trident"],"pinnedEquipmentKeys":["item_black_king_bar"],
             "pinnedBonusRoundKey":"bonus_mystery_box","pinnedHudX":-800,"pinnedHudY":60}
            """);
        var store = new FileUserPreferencesStore(path);
        using var windows = new NoOpWindowOverlayService();
        using var vm = CreateVm(windows, new NoOpGsiStateFeed(), store);
        Assert.Equal(("Alt+[", "Alt+]"), (vm.Shortcuts.Drawer.ToString(), vm.Shortcuts.Hud.ToString()));
        Assert.Equal("/", vm.Shortcuts.EffectiveSearch.ToString());
        vm.SwitchSectionCommand.Execute("Options");
        var o = vm.Options;
        o.DrawerModifier = "Ctrl+Shift"; o.DrawerKey = "F8";
        o.HudModifier = "Alt+Shift"; o.HudKey = "H";
        o.EnableSlashSearch = false;
        o.SaveCommand.Execute(null);
        Assert.False(o.IsError);
        vm.SelectHero("水晶室女"); // 后续普通的偏好写入也不能覆盖新键位。
        var saved = store.Load();
        Assert.Equal((vm.Shortcuts, -800, 60, OverlayAnchorSide.TopLeft, false),
            (saved.Shortcuts, saved.PinnedHudX, saved.PinnedHudY, saved.AnchorSide, saved.IsClickThroughLocked));
        Assert.Equal(["item_dc_trident"], saved.CraftedAntiqueKeys);
        Assert.Equal(["item_black_king_bar"], saved.PinnedEquipmentKeys);
        Assert.Equal("bonus_mystery_box", saved.PinnedBonusRoundKey);
        using var restarted = CreateVm(windows, new NoOpGsiStateFeed(), new FileUserPreferencesStore(path));
        Assert.Null(restarted.SelectedHero);
        Assert.Null(restarted.SelectedEquipment);
        Assert.Equal(new OverlayShortcuts(new("Ctrl+Shift", "F8"), new("Alt+Shift", "H"), false), restarted.Shortcuts);
        restarted.Options.EnableSlashSearch = true;
        restarted.Options.RecordCommand.Execute("Search");
        Assert.True(restarted.Options.Capture(new("无", ";")));
        restarted.Options.SaveCommand.Execute(null);
        Assert.Equal(";", new FileUserPreferencesStore(path).Load().Shortcuts!.EffectiveSearch.ToString());
        Assert.Contains("Alt+Shift+H", restarted.PinnedHud.LockStatusText);
        restarted.Options.RestoreDefaultsCommand.Execute(null);
        Assert.NotEqual(OverlayShortcuts.Default, store.Load().Shortcuts);
        restarted.Options.SaveCommand.Execute(null);
        Assert.Equal(OverlayShortcuts.Default, store.Load().Shortcuts);
        Assert.Equal(-800, store.Load().PinnedHudX);
    }

    [AvaloniaFact]
    public void InvalidSavedChordPreservesHeroAndFailedSaveDoesNotApplyDraft()
    {
        var bad = UserOverlayPrefs.Default with { SelectedHeroName = "斧王",
            Shortcuts = new(new("Alt", "["), new("Alt", "[")) };
        using var windows = new NoOpWindowOverlayService();
        using var vm = CreateVm(windows, new NoOpGsiStateFeed(), new UnwritablePrefs(bad));
        Assert.Null(vm.SelectedHero);
        Assert.Equal(OverlayShortcuts.Default, vm.Shortcuts);
        Assert.Contains("默认键位", vm.OperationNotice);
        vm.SwitchSectionCommand.Execute("Options");
        vm.Options.DrawerKey = "K";
        vm.Options.SelectDockCommand.Execute("TopLeft");
        vm.Options.SaveCommand.Execute(null);
        Assert.True(vm.Options.IsError);
        Assert.Contains("未能保存", vm.Options.Feedback);
        Assert.Equal(OverlayShortcuts.Default, vm.Shortcuts);
        Assert.Equal(UserOverlayPrefs.Default.AnchorSide, vm.AnchorSide);

        var writable = new InMemoryPreferencesStore();
        writable.Save(bad);
        using var repaired = CreateVm(windows, new NoOpGsiStateFeed(), writable);
        repaired.Options.DrawerKey = "F9";
        repaired.Options.SaveCommand.Execute(null);
        Assert.Equal("", repaired.OperationNotice);
        Assert.Equal("Alt+F9", writable.Load().Shortcuts!.Drawer.ToString());
        Assert.Equal("斧王", writable.Load().SelectedHeroName);
    }

    private sealed class UnwritablePrefs(UserOverlayPrefs prefs) : IUserPreferencesStore
    {
        public UserOverlayPrefs Load() => prefs;
        public void Save(UserOverlayPrefs value) => throw new IOException("fixture");
    }

    private static MainOverlayViewModel CreateVm(IWindowOverlayService windows, IGsiStateFeed feed, IUserPreferencesStore prefs)
    {
        var data = new EmbeddedFullPackDataProvider();
        var pack = data.LoadPack();
        return new(data, new SkiaIconCatalog(pack.WebpAssets, pack.SvgAssets), windows, feed, prefs);
    }

    private static HttpClient Client(LocalHttpGsiStateFeed feed) => new(new HttpClientHandler { UseProxy = false })
        { BaseAddress = new Uri($"http://127.0.0.1:{feed.Port}/"), Timeout = TimeSpan.FromSeconds(5) };
    private static async Task<HttpStatusCode> Post(HttpClient client, string json)
    {
        using var body = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync("/", body);
        return response.StatusCode;
    }

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("MidwayOverlay-test-").FullName;
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}

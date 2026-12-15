using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.UI.Tests;

public sealed class GuideSyncAndNewViewsTests
{
    private static byte[] CompressPack(OverlayDataPack pack)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
            JsonSerializer.Serialize(gz, pack, OverlayJsonContext.Default.OverlayDataPack);
        return ms.ToArray();
    }

    private static void RenderFrame(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(count: 2);
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
    }

    [AvaloniaFact]
    public async Task GuideDataSyncStagesVerifiedBundleShowsRestartBannerAndLoadsOnNextStartup()
    {
        var tmp = Directory.CreateTempSubdirectory("midway-sync-");
        try
        {
            var basePack = EmbeddedFullPackDataProvider.ReadEmbedded();
            const string newRev = "abcdef0123456789abcdef01";
            var updatedPack = basePack with
            {
                DataRevision = newRev,
                PublishedAt = "2099-01-01T00:00:00Z",
                WebpAssets = new Dictionary<string, string>(),
                SvgAssets = new Dictionary<string, string>(),
                PackKind = "full-local-art",
            };
            byte[] gzBytes = CompressPack(updatedPack);
            string sha = Convert.ToHexString(SHA256.HashData(gzBytes)).ToLowerInvariant();
            string bundlePath = $"data/guide-bundle.{newRev}.json.gz";

            var validManifest = new GuideLatestManifest(
                OverlayDataPack.CurrentSchemaVersion,
                newRev,
                updatedPack.SourceBuildId,
                updatedPack.PublishedAt,
                bundlePath,
                sha,
                gzBytes.Length);
            var tamperedManifest = validManifest with { Sha256 = new string('0', 64) };
            var incompatibleManifest = validManifest with { SchemaVersion = OverlayDataPack.CurrentSchemaVersion + 10 };

            string activeMode = "valid";
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            using var cts = new CancellationTokenSource();
            Task server = Task.Run(async () =>
            {
                while (!cts.IsCancellationRequested)
                {
                    TcpClient client;
                    try { client = await listener.AcceptTcpClientAsync(cts.Token); }
                    catch (OperationCanceledException) { break; }
                    catch (ObjectDisposedException) { break; }
                    _ = Task.Run(async () =>
                    {
                        using (client)
                        {
                            using var stream = client.GetStream();
                            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
                            string? reqLine = await reader.ReadLineAsync();
                            while (!string.IsNullOrEmpty(await reader.ReadLineAsync())) { }
                            string path = reqLine?.Split(' ') is { Length: >= 2 } p ? p[1] : "/";
                            byte[]? payload = path switch
                            {
                                "/data/latest.json" => JsonSerializer.SerializeToUtf8Bytes(
                                    activeMode switch
                                    {
                                        "tampered" => tamperedManifest,
                                        "incompatible" => incompatibleManifest,
                                        _ => validManifest,
                                    }, OverlayJsonContext.Default.GuideLatestManifest),
                                _ when path == "/" + bundlePath => gzBytes,
                                _ => null,
                            };
                            if (payload is not null)
                            {
                                string head = $"HTTP/1.1 200 OK\r\nContent-Length: {payload.Length}\r\nConnection: close\r\n\r\n";
                                await stream.WriteAsync(Encoding.ASCII.GetBytes(head));
                                await stream.WriteAsync(payload);
                            }
                            else
                            {
                                await stream.WriteAsync("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray());
                            }
                        }
                    });
                }
            });

            try
            {
                using var http = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false });
                var store = new GuideDataStore(tmp.FullName);
                var sync = new GuideDataSyncService(http, store, new Uri($"http://127.0.0.1:{port}/"));

                // 1. 篡改 SHA-256 应被拒绝且不落盘
                activeMode = "tampered";
                await Assert.ThrowsAsync<InvalidDataException>(() => sync.CheckAndStageAsync(basePack, default));
                Assert.False(File.Exists(Path.Combine(tmp.FullName, "GuideData", "active.json")));

                // 2. 不兼容高 SchemaVersion 应提示升级客户端且不落盘
                activeMode = "incompatible";
                var incompat = await sync.CheckAndStageAsync(basePack, default);
                Assert.False(incompat.HasPendingRestart);
                Assert.Contains("客户端", incompat.Status);

                // 3. 合法新版本应下载、校验并落盘，触发底栏「重启以更新」按钮显示
                activeMode = "valid";
                var staged = await sync.CheckAndStageAsync(basePack, default);
                Assert.True(staged.HasPendingRestart);
                Assert.Equal(newRev, staged.PendingRevision);
                Assert.True(File.Exists(Path.Combine(tmp.FullName, "GuideData", "active.json")));

                using var windows = new NoOpWindowOverlayService();
                using var vm = new MainOverlayViewModel(
                    new EmbeddedFullPackDataProvider(),
                    new SkiaIconCatalog(basePack.WebpAssets, basePack.SvgAssets),
                    windows,
                    new NoOpGsiStateFeed(),
                    new InMemoryPreferencesStore());
                var drawer = new OverlayDrawerWindow(vm, windows) { Width = 424, Height = 740 };
                try
                {
                    drawer.Show();
                    var restartBtn = drawer.FindControl<Button>("RestartForGuideUpdateButton")!;
                    Assert.False(restartBtn.IsEffectivelyVisible);

                    vm.NotifyPendingGuideUpdate(staged.PendingBuildId!, staged.PendingRevision!);
                    RenderFrame(drawer);
                    Assert.True(vm.ShowGuideUpdateBanner);
                    Assert.True(restartBtn.IsEffectivelyVisible);

                    bool restartFired = false;
                    vm.RestartForGuideUpdateRequested += () => restartFired = true;
                    vm.RestartForGuideUpdateCommand.Execute(null);
                    Assert.True(restartFired);
                }
                finally { drawer.Close(); }

                // 4. 下次启动直接载入已落盘缓存
                var nextStartup = new EmbeddedFullPackDataProvider(tmp.FullName);
                var loaded = nextStartup.LoadPack();
                Assert.True(nextStartup.LoadedFromLocalCache);
                Assert.Equal(newRev, loaded.DataRevision);
                Assert.True(loaded.UsesLocalArt);

                // 5. 缓存文件损坏时自动回退到内置包
                File.WriteAllText(Path.Combine(tmp.FullName, "GuideData", $"guide-bundle.{newRev}.json.gz"), "corrupt");
                var fallbackProvider = new EmbeddedFullPackDataProvider(tmp.FullName);
                var fallbackPack = fallbackProvider.LoadPack();
                Assert.False(fallbackProvider.LoadedFromLocalCache);
                Assert.Equal(basePack.DataRevision, fallbackPack.DataRevision);
            }
            finally
            {
                cts.Cancel();
                listener.Stop();
                await server;
            }
        }
        finally { tmp.Delete(true); }
    }

    [AvaloniaFact]
    public void SouvenirsBlessingsAchievementsEncountersWorkAcrossNarrowAndWideLayoutsAndPersistProgress()
    {
        var tmp = Directory.CreateTempSubdirectory("midway-views-");
        try
        {
            string prefsPath = Path.Combine(tmp.FullName, "prefs.json");
            var prefs = new FileUserPreferencesStore(prefsPath);
            var data = new EmbeddedFullPackDataProvider();
            var pack = data.LoadPack();
            using var windows = new NoOpWindowOverlayService();
            using var vm = new MainOverlayViewModel(data, new SkiaIconCatalog(pack.WebpAssets, pack.SvgAssets), windows, new NoOpGsiStateFeed(), prefs);
            var session = new OverlayWindowSession(vm, windows);
            var drawer = session.Drawer;

            try
            {
                drawer.Show();
                drawer.Width = 376;
                drawer.Height = 640;

                // 1. 纪念品页：英雄池联动 + 详情与镶嵌词条
                vm.SwitchSectionCommand.Execute("Souvenirs");
                Assert.True(vm.IsSouvenirsTab);
                Assert.Equal(184, vm.Souvenirs.FilteredSouvenirs.Count);
                vm.SelectHero("祈求者");
                Assert.True(vm.Souvenirs.FilteredSouvenirs.Count > 0 && vm.Souvenirs.FilteredSouvenirs.Count < 184);
                vm.Souvenirs.ToggleSelectSouvenirCommand.Execute(vm.Souvenirs.FilteredSouvenirs[0]);
                Assert.NotNull(vm.Souvenirs.SelectedSouvenir);
                RenderFrame(drawer);

                // 2. 英雄总览：1–30 级裸装面板 + 基础技能改动 + 1 级大招纪念品跳转
                vm.SwitchSectionCommand.Execute("Codex:Heroes");
                Assert.True(vm.IsCodexTab && vm.Codex.IsHeroesTab);
                vm.Codex.SelectHeroByName("祈求者");
                string lv1Hp = vm.Codex.SelectedHeroStats!.HpText;
                vm.Codex.HeroPreviewLevel = 30;
                Assert.NotEqual(lv1Hp, vm.Codex.SelectedHeroStats!.HpText);
                Assert.NotEmpty(vm.Codex.SelectedHero!.BaseAbilities);
                RenderFrame(drawer);

                // 3. 永久升级：8×8 技能树点击、自动前置、退点、重置与持久化
                vm.SwitchSectionCommand.Execute("Codex:Blessings");
                Assert.True(vm.Codex.IsBlessingsTab);
                Assert.Equal(8, vm.Codex.BlessingTracks.Count);
                var firstTrack = vm.Codex.BlessingTracks[0];
                vm.Codex.ToggleBlessingNodeCommand.Execute(firstTrack.Nodes[2]); // 点第 3 级
                Assert.Equal(3, firstTrack.Depth);
                Assert.True(firstTrack.Nodes[0].IsUnlocked && firstTrack.Nodes[1].IsUnlocked && firstTrack.Nodes[2].IsUnlocked);
                Assert.Equal(firstTrack.Nodes.Take(3).Sum(n => n.Cost), vm.Codex.SpentBlessingCogs);
                Assert.Equal("1 点", firstTrack.Nodes[0].CostText);
                Assert.Equal("3/8 阶 · 3/18 点", firstTrack.ProgressText);
                Assert.Contains("3 / 146 点", vm.Codex.BlessingProgressText);
                vm.Codex.ToggleBlessingNodeCommand.Execute(firstTrack.Nodes[2]); // 再点第 3 级退点至 2
                Assert.Equal(2, firstTrack.Depth);
                RenderFrame(drawer);

                // 4. 成就页：勾选、清空+撤销、古董 22/33 联动与「查看未打造古董」跳转
                vm.SwitchSectionCommand.Execute("Codex:Achievements");
                Assert.True(vm.Codex.IsAchievementsTab);
                Assert.Equal(28, vm.Codex.TotalAchievementCount);
                var firstAch = vm.Codex.FilteredAchievements[0];
                vm.Codex.ToggleAchievementCommand.Execute(firstAch);
                Assert.Equal(1, vm.Codex.CompletedAchievementCount);
                vm.Codex.ClearAchievementsCommand.Execute(null);
                Assert.Equal(0, vm.Codex.CompletedAchievementCount);
                Assert.True(vm.Codex.CanUndoClearAchievements);
                vm.Codex.UndoClearAchievementsCommand.Execute(null);
                Assert.Equal(1, vm.Codex.CompletedAchievementCount);
                RenderFrame(drawer);

                vm.Codex.OpenUncraftedAntiquesCommand.Execute(null);
                Assert.True(vm.IsShopTab);
                Assert.True(vm.IsFilterUncraftedAntique);
                Assert.NotEmpty(vm.FilteredEquipment);
                var sampleAntique = vm.FilteredEquipment[0];
                vm.ToggleCraftedAntique(sampleAntique);
                Assert.Contains("已打造古董 1 /", vm.Codex.CraftedAntiqueSummary);

                // 5. 机制与更新页
                vm.SwitchSectionCommand.Execute("Codex:Mechanics");
                Assert.Equal(20, vm.Codex.FilteredElites.Count);
                RenderFrame(drawer);
                vm.SwitchSectionCommand.Execute("Codex:Updates");
                Assert.Contains(vm.Codex.UpdateEntries, u => u.Build == "27273056");
                Assert.True(vm.Codex.HasVisibleUpdateSections);
                RenderFrame(drawer);

                // 6. 关卡 4 视图（普通关 + 怪物弹窗 Esc 关闭 / 首领安可与隐藏路线 / 奖励关钉住 / 关底事件 4 场景）
                vm.ToggleWideModeCommand.Execute(null);
                drawer.Width = 1120;
                drawer.Height = 760;

                vm.SwitchSectionCommand.Execute("Stages");
                Assert.True(vm.IsStagesTab && vm.Encounters.IsStagesMode);
                Assert.NotEmpty(vm.Encounters.StageGroups);
                var firstUnit = vm.Encounters.StageGroups.SelectMany(g => g.Stages).SelectMany(s => s.Units).First();
                vm.Encounters.InspectUnitCommand.Execute(firstUnit.Key);
                Assert.True(vm.Encounters.HasInspectedUnit);
                RenderFrame(drawer);
                drawer.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                Assert.False(vm.Encounters.HasModalOpen);

                vm.SwitchSectionCommand.Execute("Bosses");
                Assert.True(vm.IsBossesTab && vm.Encounters.IsBossesMode);
                var agh = vm.Encounters.FilteredBosses.Single(b => b.Key == "combat_15_aghanim");
                Assert.True(agh.HasEntryRoute);
                var encore = vm.Encounters.FilteredBosses.Single(b => b.Key == "combat_16_cogliacci_transformed");
                Assert.NotEmpty(encore.PhaseChangedSkills);
                vm.Encounters.SelectBossCommand.Execute(encore);
                RenderFrame(drawer);

                vm.SwitchSectionCommand.Execute("Bonus");
                Assert.True(vm.IsBonusTab && vm.Encounters.IsBonusMode);
                var firstBonus = vm.Encounters.FilteredBonuses[0];
                vm.Encounters.TogglePinBonusCommand.Execute(firstBonus);
                Assert.True(firstBonus.IsPinned);
                Assert.NotNull(vm.PinnedHud.PinnedBonus);
                RenderFrame(drawer);

                vm.SwitchSectionCommand.Execute("Intermission");
                Assert.True(vm.IsIntermissionTab && vm.Encounters.IsIntermissionMode);
                Assert.True(vm.Encounters.HasEggKeeper);
                foreach (string tab in new[] { "vips", "flow", "npcs", "schedule" })
                {
                    vm.Encounters.SetIntermissionTabCommand.Execute(tab);
                    RenderFrame(drawer);
                }
            }
            finally
            {
                session.Hud.Close();
                drawer.Close();
            }

            // 验证永久升级深度与成就完成态均已持久化并在下次启动恢复
            using var restarted = new MainOverlayViewModel(
                data,
                new SkiaIconCatalog(pack.WebpAssets, pack.SvgAssets),
                windows,
                new NoOpGsiStateFeed(),
                new FileUserPreferencesStore(prefsPath));
            Assert.Equal(2, restarted.Codex.BlessingTracks[0].Depth);
            Assert.Equal(1, restarted.Codex.CompletedAchievementCount);
            Assert.Contains("已打造古董 1 /", restarted.Codex.CraftedAntiqueSummary);
        }
        finally { tmp.Delete(true); }
    }
}

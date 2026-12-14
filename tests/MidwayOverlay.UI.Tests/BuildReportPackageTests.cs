using Avalonia.Headless.XUnit;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MidwayOverlay.Views;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;

namespace MidwayOverlay.UI.Tests;

public class BuildReportPackageTests
{
    [AvaloniaFact]
    public async Task SharedReportOpensOfflineAndCleanCopyDropsCostsAndMatchIdentity()
    {
        var root=Directory.CreateTempSubdirectory("midway-package-");
        var data=new EmbeddedFullPackDataProvider();
        var pack=data.LoadPack();
        static SkiaIconCatalog CreateTestIcons(OverlayDataPack p) => p.WebpAssets.Count > 0
            ? new(p.WebpAssets, p.SvgAssets)
            : new(new Dictionary<string, string>(), (p.AssetManifest ?? new Dictionary<string, AssetSourceEntry>())
                .Keys.ToDictionary(k => k, _ => "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\"><path d=\"M12 2L22 12L12 22L2 12Z\"/></svg>", StringComparer.Ordinal));
        MainOverlayViewModel App(string place)=>new(data,CreateTestIcons(pack),new NoOpWindowOverlayService(),
            new NoOpGsiStateFeed(),new InMemoryPreferencesStore(),Path.Combine(root.FullName,place));
        try
        {
            byte[] package; ulong id; int total; int slot;
            using(var sender=App("sender"))
            {
                var asm=typeof(BuildReportPackageTests).Assembly;
                using Stream original=Environment.GetEnvironmentVariable("MIDWAY_TEST_VERIFIED_REPORT") is {Length:>0} path
                    ? File.OpenRead(path) : asm.GetManifestResourceStream(asm.GetManifestResourceNames().Single(n=>n.EndsWith("9124305336-sanitized.dem")))!;
                await sender.Reports.ImportFileAsync(original,original is FileStream ? "verified.json" : "sample.dem");
                var player=sender.Reports.Current!.Players.Single(p=>p.Player.HeroId==40);
                var report=sender.Reports.Current.Run.Report!;
                slot=player.Player.Slot; id=report.MatchId; total=report.Players.SelectMany(p=>p.Items).Sum(i=>i.Affixes?.Length??0);
                sender.Reports.PickPlayerCommand.Execute(player);
                sender.Reports.SaveAsBuildCommand.Execute(null); sender.Builds.SavePlan();
                var row=Assert.Single(sender.Builds.Plans);
                Assert.True(row.HasReport);
                sender.Builds.ToggleReferenceCommand.Execute(row); row=Assert.Single(sender.Builds.Plans);
                Assert.Equal("取消参考",row.ReferenceAction);sender.Builds.ToggleReferenceCommand.Execute(row);
                Assert.Null(sender.Builds.ActivePlan);
                package=sender.Builds.ExportPackage(row.Plan);
            }
            using(var reopened=App("sender")) { Assert.Null(reopened.Builds.ActivePlan); Assert.True(Assert.Single(reopened.Builds.Plans).HasReport); }
            using(var receiver=App("receiver"))
            {
                receiver.Builds.ImportPackage(package);
                var linked=Assert.Single(receiver.Builds.Plans);
                var before=receiver.Builds.ExportPackage(linked.Plan);
                Assert.True(linked.HasReport);
                await receiver.Builds.ReviewSourceCommand.ExecuteAsync(linked);
                Assert.True(receiver.IsReportsTab && receiver.Reports.ShowDetail);
                Assert.Equal(id,receiver.Reports.Current!.Run.MatchId);
                Assert.Equal(slot,receiver.Reports.SelectedPlayer!.Player.Slot);
                var report=receiver.Reports.Current.Run.Report!;
                Assert.Equal(4,report.Players.Length);Assert.Equal(total,report.Players.SelectMany(p=>p.Items).Sum(i=>i.Affixes?.Length??0));
                Assert.NotEmpty(report.Rounds);Assert.NotEmpty(report.Players.SelectMany(p=>p.DamageSources));
                receiver.Builds.ExtractCleanCommand.Execute(linked);
                var clean=receiver.Builds.Plans.Single(p=>!p.HasReport);
                var costs=pack.NpcDeals.Where(x=>!string.IsNullOrEmpty(x.Penalty)).Select(x=>x.Key).ToHashSet();
                var bad=(pack.WebAffixes??[]).Where(a=>a.Category=="eldritch" || a.Category=="event"&&costs.Contains(a.Id)).ToArray();
                var badIds=bad.Select(a=>a.Id).ToHashSet();
                var badKeys=bad.SelectMany(a=>a.ActivityKeys??[]).ToHashSet();
                Assert.Contains(linked.Plan.Goals,g=>g.Keys.Any(badKeys.Contains));
                Assert.DoesNotContain(clean.Plan.Goals,g=>g.Keys.Any(badKeys.Contains));
                Assert.NotNull(clean.Plan.Loadout);
                Assert.Equal(linked.Plan.Loadout!.Slots.Select(s=>s?.ItemKey),clean.Plan.Loadout!.Slots.Select(s=>s?.ItemKey));
                Assert.DoesNotContain(clean.Plan.Loadout.Slots.OfType<BuildSlotConfig>().SelectMany(s=>s.Sockets).OfType<BuildSocketEntry>(),a=>badIds.Contains(a.AffixId));
                Assert.DoesNotContain(id.ToString(),System.Text.Encoding.UTF8.GetString(receiver.Builds.ExportPackage(clean.Plan)));
                Assert.Equal(before,receiver.Builds.ExportPackage(Assert.Single(receiver.Builds.Plans,p=>p.HasReport).Plan));
                if(Environment.GetEnvironmentVariable("MIDWAY_TEST_PACKAGE_OUTPUT") is {Length:>0} dest)
                {
                    Directory.CreateDirectory(dest);
                    File.WriteAllBytes(Path.Combine(dest,$"{id}-剧毒-方案和战报.midway.json"),package);
                    File.WriteAllBytes(Path.Combine(dest,"剧毒-纯净方案.midway.json"),receiver.Builds.ExportPackage(clean.Plan));
                    var card=receiver.Reports.SelectedPlayer!;
                    var boots=card.MainItems.Single(i=>i.Item.Slot==1 && i.Item.Key is "item_dc_boots_of_bearing" or "item_boots_of_bearing");
                    Assert.All(boots.Affixes,a=>Assert.True(a.HasIcon,a.Title));
                    receiver.Reports.IsWideLayout=true;
                    var view=new ReportsView {DataContext=receiver.Reports};
                    var window=new Window {Width=940,Height=700,Content=view,Background=Avalonia.Media.Brush.Parse("#080e18")};
                    try
                    {
                        window.Show(); Dispatcher.UIThread.RunJobs(); window.UpdateLayout();
                        receiver.Reports.ToggleItemCommand.Execute(boots);
                        void Shot(string name,string anchor)
                        {
                            Dispatcher.UIThread.RunJobs();window.UpdateLayout();
                            var pane=view.FindControl<StackPanel>(anchor)!;
                            pane.GetVisualDescendants().OfType<Control>().First(c=>c.IsEffectivelyVisible).BringIntoView();
                            Dispatcher.UIThread.RunJobs();window.UpdateLayout();AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
                            using var frame=window.CaptureRenderedFrame(); Assert.NotNull(frame);frame.Save(Path.Combine(dest,name+".png"));
                        }
                        Shot("装备明细","CarrierPane");
                        receiver.Reports.PickGroupingCommand.Execute("Effect"); Shot("效果总览","OverviewPane");
                    }
                    finally {window.Close();}
                }
            }
        }
        finally {root.Delete(true);}
    }
}

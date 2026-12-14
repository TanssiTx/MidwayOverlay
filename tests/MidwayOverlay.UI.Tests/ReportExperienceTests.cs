using System.IO.Compression;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay.UI.Tests;

public sealed class ReportExperienceTests
{
    private static readonly string Screens = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","..","..","..","..","artifacts","screenshots"));
    private static SkiaIconCatalog CreateTestIcons(OverlayDataPack pack) => pack.WebpAssets.Count > 0
        ? new(pack.WebpAssets, pack.SvgAssets)
        : new(new Dictionary<string, string>(), (pack.AssetManifest ?? new Dictionary<string, AssetSourceEntry>())
            .Keys.ToDictionary(k => k, _ => "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\"><path d=\"M12 2L22 12L12 22L2 12Z\"/></svg>", StringComparer.Ordinal));
    private static async Task<MatchReport> Sample()
    {
        var asm=typeof(ReportExperienceTests).Assembly;
        using var input=asm.GetManifestResourceStream(asm.GetManifestResourceNames().Single(n=>n.EndsWith("9124305336.json.gz",StringComparison.Ordinal)))!;
        using var gzip=new GZipStream(input,CompressionMode.Decompress);
        using var http=new HttpClient();
        return await new MatchSettlementSource(http).ImportAsync(gzip,"sample.json",default);
    }
    private sealed class Journal(MatchReport report) : IMatchJournal
    {
        private readonly Guid _id=Guid.NewGuid();
        public IReadOnlyList<MatchRun> Runs { get; private set; } = [];
        public event Action? Changed;
        public int? LocalSlot { get; set; }
        public Func<CancellationToken,Task>? BeforeQuery {get;set;}
        public async Task<MatchRun> RefreshAsync(ulong id,CancellationToken ct)
        {
            if(BeforeQuery is not null)await BeforeQuery(ct);
            Assert.Equal(report.MatchId,id);return Publish(report);
        }
        public MatchRun Publish(MatchReport value)
        {
            var run=new MatchRun{Id=_id,MatchId=value.MatchId,Report=value,Phase=RunPhase.Reference,LocalPlayerSlot=LocalSlot,StartedAt=DateTimeOffset.UnixEpoch};
            Runs=[run];Changed?.Invoke();return run;
        }
        public Task<MatchRun> ImportAsync(Stream s,string n,CancellationToken ct)=>Task.FromResult(Publish(report));
        public Task<MatchRun> ImportForMatchAsync(ulong expectedId,Stream s,string n,CancellationToken ct)
        {
            if(expectedId!=report.MatchId)throw new InvalidDataException("所选文件不是当前这场比赛。");
            return ImportAsync(s,n,ct);
        }
    }
    private static void Layout(Window window)
    {
        Dispatcher.UIThread.RunJobs();window.UpdateLayout();AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);Dispatcher.UIThread.RunJobs();
    }
    private static void Click(Window window, Control control)
    {
        control.BringIntoView();Layout(window);
        var pos=control.TranslatePoint(new Point(control.Bounds.Width/2,control.Bounds.Height/2),window)!.Value;
        window.MouseDown(pos,MouseButton.Left);window.MouseUp(pos,MouseButton.Left);Layout(window);
    }
    private static void Capture(Window window,string name)
    {
        Layout(window);using var frame=window.CaptureRenderedFrame();Assert.NotNull(frame);frame!.Save(Path.Combine(Screens,name));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RefreshFollowsCorrectedSelfButKeepsAnExplicitTeammate(bool inspectingTeammate)
    {
        var report = await Sample();
        var journal = new Journal(report) { LocalSlot = 0 };
        journal.Publish(report);
        var pack = new EmbeddedFullPackDataProvider().LoadPack();
        using var icons = new SkiaIconCatalog(pack.WebpAssets);
        using var vm = new ReportsViewModel(journal, new ActivityCatalog(pack), icons, (_, _) => {});
        Assert.Equal(0, vm.SelectedPlayer!.Player.Slot);
        if (inspectingTeammate) vm.PickPlayerCommand.Execute(vm.Current!.Players.Single(p => p.Player.Slot == 2));
        journal.LocalSlot = 1;
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(inspectingTeammate ? 2 : 1, vm.SelectedPlayer!.Player.Slot);
    }

    [AvaloniaFact]
    public async Task NarrowReportShowsEveryAffixOnItsCarrierAndOnItsTarget()
    {
        Directory.CreateDirectory(Screens);
        var report=await Sample();var journal=new Journal(report);
        var pack=new EmbeddedFullPackDataProvider().LoadPack();var cat=new ActivityCatalog(pack);
        Assert.Contains("花衣小丑（难度 4）", cat.Find("dark_carnival_cogliacci_passive")!.Description);
        using var icons=CreateTestIcons(pack);
        MatchPlayer? copied=null;
        using var vm=new ReportsViewModel(journal,cat,icons,(p,_)=>copied=p);
        var view=new ReportsView{DataContext=vm};
        var window=new Window{Width=376,Height=520,Background=Avalonia.Media.Brush.Parse("#080e18"),Content=view};
        try
        {
            window.Show();Layout(window);
            Assert.True(vm.ShowImport);vm.MatchNumber="9124305336";await vm.QueryCommand.ExecuteAsync(null);Layout(window);
            Assert.True(vm.ShowDetail);Assert.Equal("参考对局",vm.Current!.Attribution);Assert.Equal("37:24",vm.Current.Duration);
            Assert.Equal(2, report.AscensionLevel);
            Assert.Equal("难度 3 · 宫廷小丑", vm.Current.Difficulty);
            var venom=vm.Current.Players.Single(p=>p.Player.HeroId==40);
            Click(window,view.GetVisualDescendants().OfType<Button>().Single(b=>ReferenceEquals(b.CommandParameter,venom)&&b.IsEffectivelyVisible));
            Assert.Same(venom,vm.SelectedPlayer);
            var boots=venom.Items.Single(i=>i.Item.Key=="item_dc_boots_of_bearing");
            Click(window,view.GetVisualDescendants().OfType<Button>().Single(b=>ReferenceEquals(b.CommandParameter,boots)&&b.IsEffectivelyVisible));
            Assert.True(boots.Expanded);Assert.Equal(7,boots.Affixes.Length);
            var a=boots.Affixes[4];var b=boots.Affixes[5];Assert.Equal(a.Title,b.Title);Assert.True(a.HasExtra);Assert.False(b.HasExtra);
            Assert.Equal((4,25,3,25),(a.Fact.Level,a.Fact.BonusPct,b.Fact.Level,b.Fact.BonusPct));Assert.Equal("条目 5",a.Position);
            Assert.Contains("最大魔法值",a.Extra);Assert.Contains("30",a.BaseValues);Assert.Contains("15",b.BaseValues);
            Assert.Contains(venom.Effects,g=>g.Rows.Any(x=>ReferenceEquals(x,a))&&g.Rows.Any(x=>ReferenceEquals(x,b)));
            Assert.DoesNotContain(boots.Affixes,r=>r.Title.Contains("item_"));
            Assert.Equal("1,133,636",venom.Metrics[0].Value);Assert.Contains("953,530",venom.DamageSplit);
            Assert.Contains(venom.Rounds,r=>r.PersonalGold=="1,823"&&r.TeamGold=="7,704");Assert.NotEmpty(venom.DamageSources);
            Capture(window,"report-9124305336-narrow.png");
            Assert.True(a.HasIcon);
            var liveDetail=view.GetVisualDescendants().OfType<TextBlock>().First(t=>t.IsEffectivelyVisible&&ReferenceEquals(t.DataContext,a)&&t.Text==a.Extra);
            liveDetail.BringIntoView();Capture(window,"report-9124305336-affixes.png");
            vm.PickGroupingCommand.Execute("Effect");Layout(window);
            var group=venom.Effects.Single(g=>g.Name=="毒蛇挂坠");
            var expander=view.GetVisualDescendants().OfType<Expander>().Single(e=>ReferenceEquals(e.DataContext,group));
            expander.IsExpanded=true;Layout(window);
            Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(),t=>t.IsEffectivelyVisible && ReferenceEquals(t.DataContext,a) && t.Text==a.Carrier+" · 条目 5");
            Assert.Contains(view.GetVisualDescendants().OfType<Image>(),i=>i.IsEffectivelyVisible && ReferenceEquals(i.Source,a.Icon));
            vm.SaveAsBuildCommand.Execute(null);Assert.Same(venom.Player,copied);
            await Task.Run(()=>journal.Publish(report));Layout(window);
            Assert.Equal(1,vm.SelectedPlayer!.Player.Slot);Assert.True(vm.SelectedPlayer.Items.Single(i=>i.Item.Key==boots.Item.Key).Expanded);
            vm.OpenHistoryCommand.Execute(null);Assert.True(vm.ShowHistory);vm.SelectHistoryCommand.Execute(Assert.Single(vm.History));Assert.True(vm.ShowDetail);
        }
        finally{window.Close();}
    }

    [AvaloniaFact]
    public async Task PngSharingIsAnonymousByDefaultPaginatesAndCopiesABitmapToHeadlessClipboard()
    {
        Directory.CreateDirectory(Screens);
        var report=await Sample();var journal=new Journal(report);journal.Publish(report);
        var pack=new EmbeddedFullPackDataProvider().LoadPack();using var icons=new SkiaIconCatalog(pack.WebpAssets);
        using var vm=new ReportsViewModel(journal,new ActivityCatalog(pack),icons,(_,_)=>{});
        var view=new ReportsView{DataContext=vm};var window=new Window{Width=376,Height=520,Background=Avalonia.Media.Brush.Parse("#080e18"),Content=view};
        try
        {
            window.Show();vm.PickPlayerCommand.Execute(vm.Current!.Players.Single(p=>p.Player.HeroId==40));
            await vm.OpenShareCommand.ExecuteAsync(null);Layout(window);Assert.True(vm.CanExport);Assert.False(vm.IncludeMatchId);
            Assert.DoesNotContain("9124305336",vm.SuggestedFileName);
            byte[] team=vm.CurrentPng!;using var bmp=new Bitmap(new MemoryStream(team));Assert.Equal(864,bmp.PixelSize.Width);
            Assert.True(bmp.PixelSize.Height>600);await ReportShareOutput.SaveAsync(Path.Combine(Screens,"report-9124305336-team.png"),team);
            Capture(window,"report-9124305336-share.png");
            // Only the Avalonia Headless test clipboard is used; no desktop user clipboard is touched.
            var clipboard=window.Clipboard;
            Assert.NotNull(clipboard);
            using var sender=new ReportClipboard();await sender.CopyAsync(clipboard!,team);
            var stored=await clipboard!.TryGetBitmapAsync();Assert.NotNull(stored);Assert.Equal(bmp.PixelSize,stored!.PixelSize);
            await vm.PickImageScopeCommand.ExecuteAsync("Player");Assert.True(vm.PageCount>1);Assert.True(vm.CanNextPage);
            var first=vm.CurrentPng!;Assert.False(vm.CanPreviousPage);await vm.NextPageCommand.ExecuteAsync(null);
            Assert.True(vm.CanPreviousPage);Assert.NotEqual(first,vm.CurrentPng);
            using var doc=vm.CreateImageDocument();
            var folder=Path.GetTempPath();string set=await ReportShareOutput.SavePagesAsync(folder,doc);
            try { var files=Directory.GetFiles(set,"*.png");Assert.Equal(vm.PageCount,files.Length);
                File.Copy(Path.Combine(set,"01.png"),Path.Combine(Screens,"report-9124305336-player.png"),true); }
            finally{foreach(var file in Directory.GetFiles(set))File.Delete(file);Directory.Delete(set);}
            await vm.PickImageScopeCommand.ExecuteAsync("Rounds");Assert.True(vm.PageCount>1);
            await ReportShareOutput.SaveAsync(Path.Combine(Screens,"report-9124305336-rounds.png"),vm.CurrentPng!);
        }
        finally{window.Close();}
    }

    [AvaloniaFact]
    public async Task MissingDataFailuresAndCancellationKeepTheReferenceAndOfferLocalImport()
    {
        var report=await Sample();var journal=new Journal(report);
        journal.Publish(report with {Coverage=ReportCoverage.Basic,DetailNotice="尚无详细结算，请导入 .dem 录像。",
            Players=report.Players.Select(p=>p with {HeroId=0,Items=p.Items.Where(i=>!i.IsSouvenir).Select(i=>i with {Affixes=null}).ToArray()}).ToArray()});
        var pack=new EmbeddedFullPackDataProvider().LoadPack();using var icons=new SkiaIconCatalog(pack.WebpAssets);
        using var vm=new ReportsViewModel(journal,new ActivityCatalog(pack),icons,(_,_)=>{});
        Assert.True(vm.NeedsDetail);Assert.Contains(".dem",vm.PendingNotice);
        Assert.All(vm.Current!.Players,p=>{Assert.Contains("纪念品待补全",p.LoadoutSummary);Assert.Equal($"玩家槽位 {p.Player.Slot}",p.Name);});
        Assert.All(vm.Current!.Players.SelectMany(p=>p.Items),i=>Assert.Equal("未取得强化详情",i.AffixCount));
        vm.OpenImportCommand.Execute(null);vm.MatchNumber="-1";await vm.QueryCommand.ExecuteAsync(null);Assert.True(vm.FeedbackIsError);
        vm.MatchNumber="9124305336";journal.BeforeQuery=ct=>Task.Delay(Timeout.Infinite,ct);var job=vm.QueryCommand.ExecuteAsync(null);
        Assert.True(vm.Busy);vm.CancelJobCommand.Execute(null);await job.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.False(vm.Busy);Assert.Contains("取消",vm.Feedback);
        journal.BeforeQuery=_=>throw new TimeoutException();await vm.QueryCommand.ExecuteAsync(null);Assert.Contains("超时",vm.Feedback);
        Assert.True(vm.NeedsDetail);Assert.Single(vm.History);
        await vm.ImportFileAsync(Stream.Null,"other.dem",9124305337);Assert.True(vm.FeedbackIsError);Assert.True(vm.NeedsDetail);Assert.Single(vm.History);
        await vm.ImportFileAsync(Stream.Null,"match.dem",9124305336);Assert.False(vm.NeedsDetail);Assert.Single(vm.History);Assert.True(vm.ShowDetail);
    }
}

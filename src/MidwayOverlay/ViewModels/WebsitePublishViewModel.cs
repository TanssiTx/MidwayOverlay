using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using System.Security.Cryptography;
using System.Text.Json;

namespace MidwayOverlay.ViewModels;

public sealed record WebsiteOwnedRow(string Key,string Title,string Status,string? Url,bool CanUnlist);
public sealed record WebsitePlayerChoice(int Slot,string Label) { public override string ToString()=>Label; }

public sealed partial class WebsitePublishViewModel : ObservableObject,IDisposable
{
    private readonly WebsitePublicationService _service;
    private readonly ActivityCatalog _catalog;
    private readonly OverlayDataPack _pack;
    private readonly CancellationTokenSource _life=new();
    private BuildPlan? _plan;
    private MatchReport? _report;
    private int? _originSlot;
    private WebsitePublication? _preview;
    private WebsiteOwnedRow? _revoke;
    private const string Both="方案和来源战报",OnlyBuild="仅 Build",OnlyReport="仅战报";
    public bool CanExtract => _plan is not null;
    public bool HasSource => PlayerChoices.Length>0 && Scope!=OnlyBuild;
    public bool CanChooseSource => Scope==OnlyReport;
    partial void OnScopeChanged(string value)
    {
        if(value==Both && _originSlot.HasValue)Player=PlayerChoices.FirstOrDefault(p=>p.Slot==_originSlot);
        OnPropertyChanged(nameof(CanChooseSource));
    }
    public bool IsEditor=>Page=="edit";
    public bool IsPreview=>Page=="preview";
    public bool IsManager=>Page=="manage";
    public bool CanEdit=>!Busy;
    public string Destination=>_service.HostLabel;
    public string ConfirmLabel=>SubmitToPlaza?"确认提交到广场":"确认生成分享链接";
    public string Audience=>SubmitToPlaza?"审核前仅凭链接可读，通过后将在广场展示。":"仅凭链接查看，不在广场展示；收到链接的人可以转发。";
    public string RevokePrompt=>_revoke is null?"":$"撤回「{_revoke.Title}」？阅读和下载链接将对所有人失效。";
    public bool HasRevoke=>_revoke is not null;
    public bool HasReceipts=>Owned.Length>0;
    public bool HasDraft=>_plan is not null||_report is not null;
    [ObservableProperty,NotifyPropertyChangedFor(nameof(IsEditor),nameof(IsPreview),nameof(IsManager))] private string _page="edit";
    [ObservableProperty,NotifyPropertyChangedFor(nameof(CanEdit))] private bool _busy;
    [ObservableProperty] private string _title="";
    [ObservableProperty] private string _description="";
    [ObservableProperty] private string _author="";
    [ObservableProperty,NotifyPropertyChangedFor(nameof(Audience),nameof(ConfirmLabel))] private bool _submitToPlaza;
    [ObservableProperty,NotifyPropertyChangedFor(nameof(HasSource))] private string _scope=OnlyBuild;
    [ObservableProperty] private string[] _scopes=[];
    [ObservableProperty] private WebsitePlayerChoice[] _playerChoices=[];
    [ObservableProperty] private WebsitePlayerChoice? _player;
    [ObservableProperty] private string _summary="";
    [ObservableProperty] private string _message="";
    [ObservableProperty,NotifyPropertyChangedFor(nameof(HasReceipts))] private WebsiteOwnedRow[] _owned=[];
    [ObservableProperty] private string _publicJson="";
    internal WebsitePublishViewModel(WebsitePublicationService service,ActivityCatalog catalog,OverlayDataPack pack,
        BuildPlan? plan,MatchReport? report,int? slot)
    {
        _service=service;_catalog=catalog;_pack=pack;_plan=plan;
        _report=plan?.Origin is {} o?WebsitePublicationCodec.OriginReport(o):report;
        _originSlot=plan?.Origin?.PlayerSlot;
        if(_report is {} r)
        {
            PlayerChoices=r.Players.Select(p=>new WebsitePlayerChoice(p.Slot,p.HeroId>0?_catalog.HeroName(p.HeroId):$"玩家槽位 {p.Slot}")).ToArray();
            Player=PlayerChoices.FirstOrDefault(p=>p.Slot==(plan?.Origin?.PlayerSlot??slot))??PlayerChoices.FirstOrDefault();
        }
        Title=plan?.Name??(Player?.Label+" · 对局战报");
        Scopes=plan is not null && _report is not null?[Both,OnlyBuild,OnlyReport]:plan is not null?[OnlyBuild]:[OnlyReport];
        Scope=Scopes[0];
        if(!HasDraft)Manage();
    }
    [RelayCommand] private void Derive()
    {
        if(_report is null || Player is null)return;
        var p=_report.Players.Single(x=>x.Slot==Player.Slot);
        var derived=BuildShareCodec.PlanFromReport(_pack,_catalog,p,_catalog.HeroKey(p.HeroId),Player.Label+"结算方案",out _);
        if(derived.Goals.IsDefaultOrEmpty){Message="这名队员没有可提取的目标。";return;}
        _plan=derived;_originSlot=Player.Slot;Title=derived.Name;Scopes=[Both,OnlyBuild,OnlyReport];Scope=Both;
        OnPropertyChanged(nameof(CanExtract));Message="已带上所选队员的 Build。";
    }
    [RelayCommand] private void ExtractClean()
    {
        if(_plan is null)return;
        try {_plan=BuildShareCodec.CleanPlan(_pack,_catalog,_plan);_report=null;PlayerChoices=[];Player=null;
            Title=_plan.Name;Description="";Scopes=[OnlyBuild];Scope=OnlyBuild;Message="已提取纯净草稿，不附来源。原方案未改动。";}
        catch(InvalidDataException ex){Message=ex.Message;}
    }
    [RelayCommand] private void Preview()
    {
        try
        {
            var b=Scope!=OnlyReport && _plan is {} p?WebsitePublicationCodec.ProjectBuild(p):null;
            var r=Scope!=OnlyBuild && _report is not null && Player is not null?
                WebsitePublicationCodec.ProjectReport(_report,Player.Slot,_catalog):(JsonElement?)null;
            var pub=new WebsitePublication(WebsitePublicationCodec.Format,Title.Trim(),Description.Trim().ReplaceLineEndings("\n"),Author.Trim(),
                b is null ? BuildShareCodec.CurrentRevision(_pack) : _plan!.CatalogRevision??"unknown",b,r);
            var bytes=WebsitePublicationCodec.Request(pub,SubmitToPlaza);_preview=pub;
            PublicJson=System.Text.Encoding.UTF8.GetString(bytes);
            Summary=string.Join("\n",new[]{b is null?null:$"{(b.HeroKey is null?"通用方案":_catalog.Label(b.HeroKey))} · {b.Goals.Length} 项购买目标",
                b?.Loadout is {} l?string.Join("、",l.Slots.OfType<BuildSlotConfig>().Select(s=>_catalog.Label(s.ItemKey))):null,
                r.HasValue?$"{_report!.Players.Length} 人{(_report.Coverage==ReportCoverage.Detailed?"详细战报":"基础战绩")} · 默认展示{Player!.Label}":"不附战报",
                $"{bytes.Length:N0} 字节 · 无固定到期日，可主动撤回"} .Where(x=>x is not null));
            Page="preview";Message="";
        }
        catch(Exception ex) when(Known(ex)){Message=Reason(ex);}
    }
    [RelayCommand] private void Edit(){if(!Busy&&HasDraft){Page="edit";Message="";}}
    [RelayCommand] private Task ConfirmAsync()=>ExecuteAsync(async()=>{
        if(Page!="preview" || _preview is null)return;
        var rec=await _service.PublishAsync(_preview,SubmitToPlaza,_life.Token);
        Manage();Message=rec.State switch {"pending"=>"链接已生成，投稿待审核。","blocked"=>"这份作品已下架。",_=>"分享链接已生成。"};
    });
    [RelayCommand] private void Manage()
    {
        Page="manage";_revoke=null;OnPropertyChanged(nameof(HasRevoke));Message="";
        try {Reload();}catch(Exception ex)when(Known(ex)){Message=Reason(ex);}
    }
    private void Reload()=>Owned=_service.List().Select(r=>new WebsiteOwnedRow(r.Key,r.Title,r.State switch {
        "listed"=>"已在广场展示","pending"=>"待审核","blocked"=>"已下架","link"=>"仅凭链接查看",_=>"待检查回执"
    },_service.Link(r)?.AbsoluteUri,r.State is "pending" or "listed")).ToArray();
    private PublicationReceipt Receipt(WebsiteOwnedRow row)=>_service.List().FirstOrDefault(r=>r.Key==row.Key)??throw new IOException("本机没有该作品的回执。");
    [RelayCommand] private Task RefreshAsync(WebsiteOwnedRow row)=>ExecuteAsync(async()=>{await _service.RefreshAsync(Receipt(row),_life.Token);Reload();Message="状态已更新。";});
    [RelayCommand] private Task UnlistAsync(WebsiteOwnedRow row)=>ExecuteAsync(async()=>{await _service.UnlistAsync(Receipt(row),_life.Token);Reload();Message="已退出广场，原链接仍可读。";});
    [RelayCommand] private void RequestRevoke(WebsiteOwnedRow row){_revoke=row;OnPropertyChanged(nameof(HasRevoke));OnPropertyChanged(nameof(RevokePrompt));}
    [RelayCommand] private void CancelRevoke(){_revoke=null;OnPropertyChanged(nameof(HasRevoke));}
    [RelayCommand] private Task RevokeAsync()=>ExecuteAsync(async()=>{if(_revoke is not {} row)return;
        await _service.RevokeAsync(Receipt(row),_life.Token);CancelRevoke();Reload();Message="已撤回，原链接不可再读。";});
    private async Task ExecuteAsync(Func<Task> task)
    {
        if(Busy)return;Busy=true;Message="正在连接…";
        try{await task();}catch(Exception ex)when(Known(ex)){Message=Reason(ex);}finally{Busy=false;}
    }
    private static bool Known(Exception ex)=>ex is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or CryptographicException or InvalidOperationException or JsonException or FormatException or InvalidDataException;
    private static string Reason(Exception ex)=>ex switch {
        OperationCanceledException=>"连接超时或操作已取消。请检查回执，或用原草稿重试。",CryptographicException=>"当前 Windows 用户无法保管或读取管理凭据。",
        JsonException or FormatException=>"作品或本机回执格式无效。",HttpRequestException {StatusCode:null}=>"无法连接作品服务，草稿保留。",
        _=>ex.Message};
    public void Dispose(){_life.Cancel();_life.Dispose();}
}

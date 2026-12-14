using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MidwayOverlay.Contracts;
using MidwayOverlay.Services;

namespace MidwayOverlay.ViewModels;

public sealed partial class UpdatesViewModel : ObservableObject, IDisposable
{
    private ReleaseIdentity identity = ReleaseIdentity.Current;
    private ReleaseOffer? offer;
    private IReleaseSource? source;
    private Action? quit;
    private string? stateDir;
    private bool opened;
    private readonly CancellationTokenSource lifetime = new();
    public string CurrentTag => identity.Tag;
    public bool Published => ReleaseOffer.Number(CurrentTag) is not null;
    [ObservableProperty] private bool autoCheck;
    [ObservableProperty] private bool busy;
    [ObservableProperty] private bool dialogOpen;
    [ObservableProperty] private bool showingOffer;
    [ObservableProperty] private bool hasUpdate;
    [ObservableProperty] private string heading = "";
    [ObservableProperty] private string notes = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DialogStatus))] private string status = "";
    public string DialogStatus => offer is not null && Status == $"有新版本 {offer.Tag}"
        ? (Published ? $"当前版本：{CurrentTag}" : "当前构建不支持自动安装，可从发行页下载正式版。") : Status;
    internal void Connect(IReleaseSource releases, string directory, Action shutdown, ReleaseIdentity? installed = null)
    {
        identity = installed ?? ReleaseIdentity.Current;
        source = releases; quit = shutdown; stateDir = directory;
        AutoCheck = Published && !File.Exists(Path.Combine(directory,"updates.disabled"));
        OnPropertyChanged(nameof(CurrentTag)); OnPropertyChanged(nameof(Published));
    }
    internal async Task OnFirstOpenAsync()
    {
        if (opened) return;
        opened = true;
        try
        {
            if (Published && stateDir is not null)
            {
                var seen = Path.Combine(stateDir,"release-seen.txt");
                if (!File.Exists(seen) || File.ReadAllText(seen) != CurrentTag) ShowCurrent();
            }
        }
        catch (Exception e) when (Expected(e)) { Status = "无法读取日志显示记录：" + e.Message; }
        if (AutoCheck) await CheckAsync(false);
    }
    [RelayCommand] private void ToggleAuto()
    {
        if (stateDir is null || !Published) return;
        try
        {
            Directory.CreateDirectory(stateDir);
            string path = Path.Combine(stateDir,"updates.disabled");
            if (AutoCheck) File.WriteAllText(path,""); else File.Delete(path);
            AutoCheck = !AutoCheck;
        }
        catch (Exception e) when (Expected(e)) { Status = "无法保存启动检查设置：" + e.Message; }
    }
    [RelayCommand] private void ShowCurrent()
    {
        Heading = CurrentTag; Notes = identity.Notes; ShowingOffer = false; DialogOpen = true;
    }
    [RelayCommand] private void ShowNew()
    {
        if (offer is null) return;
        Heading = offer.Tag; Notes = offer.Notes; ShowingOffer = true; DialogOpen = true;
    }
    [RelayCommand] private void Dismiss()
    {
        if (!DialogOpen) return;
        if (!ShowingOffer && Published && stateDir is not null)
            try { Directory.CreateDirectory(stateDir); File.WriteAllText(Path.Combine(stateDir,"release-seen.txt"),CurrentTag); }
            catch (Exception e) when (Expected(e)) { Status = "无法保存日志阅读记录：" + e.Message; }
        DialogOpen = false;
        DismissedByUser?.Invoke();
    }
    internal event Action? DismissedByUser;
    [RelayCommand] private Task Check() => CheckAsync(true);
    internal async Task CheckAsync(bool show)
    {
        if (Busy || source is null) return;
        Busy = true; Status = "正在检查 GitHub 版本…"; HasUpdate = false; offer = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            (offer, Status) = await source.CheckAsync(CurrentTag,timeout.Token);
            HasUpdate = offer is not null;
            if (HasUpdate && show) ShowNew();
        }
        catch (Exception e) when (Expected(e)) { Status = "未能检查更新：" + e.Message; }
        finally { Busy = false; }
    }
    [RelayCommand] private async Task Install()
    {
        if (Busy || !ShowingOffer || !Published || offer is null || source is null) return;
        Busy = true; Status = "正在下载并校验，完成后将重启…";
        string? stage = null;
        try
        {
            stage = PortableUpdate.NewStage(AppContext.BaseDirectory);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromMinutes(10));
            var download = offer;
            var directory = stage;
            await Task.Run(() => source.DownloadAsync(download, directory, timeout.Token), timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            PortableUpdate.HandOff(stage,offer.Tag);
            stage = null;
            quit!();
        }
        catch (Exception e) when (Expected(e)) { Status = "更新未安装：" + e.Message + " 可从发行页手动下载。"; }
        finally
        {
            if (stage is not null)
                try { PortableUpdate.Clean(stage); }
                catch (Exception e) when (Expected(e)) { Status += " 临时文件保留在 " + stage; }
            Busy = false;
        }
    }
    [RelayCommand] private void OpenReleases()
    {
        try { Process.Start(new ProcessStartInfo("https://github.com/" + ReleaseOffer.Repo + "/releases") { UseShellExecute = true }); }
        catch (Exception e) when (Expected(e)) { Status = "无法打开发行页：" + e.Message; }
    }
    private static bool Expected(Exception e) => e is IOException or InvalidDataException or HttpRequestException or UnauthorizedAccessException or
        OperationCanceledException or JsonException or InvalidOperationException or Win32Exception;
    public void Dispose() { lifetime.Cancel(); lifetime.Dispose(); }
}

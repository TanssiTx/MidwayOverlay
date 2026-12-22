using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using MidwayOverlay.Contracts;
using MidwayOverlay.Services;
using MidwayOverlay.ViewModels;
using MidwayOverlay.Views;

namespace MidwayOverlay;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) StartDesktop(desktop);
        base.OnFrameworkInitializationCompleted();
    }

    static partial void SelectLocalPreview(string[]? args, ref bool enabled);

    private void StartDesktop(IClassicDesktopStyleApplicationLifetime desktop)
    {
        bool smoke = desktop.Args?.Contains("--smoke-gui", StringComparer.OrdinalIgnoreCase) == true;
        ServiceEndpoints endpoints;
        try { endpoints = ServiceEndpoints.Current; }
        catch (InvalidDataException ex)
        {
            Console.Error.WriteLine(ex.Message);
            if (smoke) { desktop.Shutdown(2); return; }
            desktop.MainWindow = new Window
            {
                Title = "奇境工具箱 · 服务地址有误", Width = 440, SizeToContent = SizeToContent.Height,
                Content = new TextBlock { Text = ex.Message + "\n\n请修正或移除该环境变量后重新启动。",
                    Margin = new Thickness(20), TextWrapping = Avalonia.Media.TextWrapping.Wrap }
            };
            return;
        }
        bool webPreview = false;
        SelectLocalPreview(desktop.Args, ref webPreview);
        string? workspace=smoke ? null : webPreview ? Path.Combine(FileUserPreferencesStore.AppDirectory,"website-preview") : FileUserPreferencesStore.AppDirectory;
        string? guideWorkspace = workspace is null ? null : endpoints.GuideWorkspace(workspace);
        var data = new EmbeddedFullPackDataProvider(guideWorkspace);
        var pack = data.LoadPack();
        var art = pack.UsesLocalArt && pack.AssetManifest is { Count: > 0 } manifest
            ? new LocalGameArt(Path.Combine(guideWorkspace ?? FileUserPreferencesStore.AppDirectory, "GameArt"), pack.SourceBuildId, manifest)
            : null;
        var localIcons = art is null ? null : new LocalIconCatalog(art);
        IIconCatalog icons = (IIconCatalog?)localIcons ?? new SkiaIconCatalog(pack.WebpAssets, pack.SvgAssets);
        IWindowOverlayService windows = OperatingSystem.IsWindows() && !webPreview
            ? new Win32WindowOverlayService() : new NoOpWindowOverlayService();
        IUserPreferencesStore prefs = smoke ? new InMemoryPreferencesStore() : new FileUserPreferencesStore(webPreview?Path.Combine(workspace!,"user_prefs.json"):null);
        if (smoke) prefs.Save(Models.UserOverlayPrefs.Default with { NormalWindow = true });
        string? token = null, gsiNotice = null;
        IGsiStateFeed feed;
        try
        {
            if(webPreview)
            {
                feed=new NoOpGsiStateFeed();
                gsiNotice="本机网站预览使用独立档案，不监听游戏。";
            }
            else
            {
                token = smoke ? Convert.ToHexString(RandomNumberGenerator.GetBytes(32)) :
                    GsiConfigInstaller.GetOrCreateToken(FileUserPreferencesStore.AppDirectory);
                feed = new LocalHttpGsiStateFeed(token, smoke ? 0 : LocalHttpGsiStateFeed.DefaultPort);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            gsiNotice = $"游戏联动未启用：{e.Message}";
            feed = new NoOpGsiStateFeed();
        }
        var logbook = workspace is null ? null : new CaptureLog(Path.Combine(workspace,"logs"));
        logbook?.Write("启动",ReleaseIdentity.Current.Tag + " · 采集诊断。");
        if (feed is LocalHttpGsiStateFeed diagnosticFeed)
            diagnosticFeed.RequestRejected += reason => logbook?.Write("拒收",reason,true);
        var catalog = new ActivityCatalog(pack);
        var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        var journal = new MatchJournal(new MatchSettlementSource(http), workspace, catalog: catalog);
        // 端口先试绑定；偏好加载完成前不将任何一帧误投给个人战报。
        if (!smoke && feed is LocalHttpGsiStateFeed initializing) initializing.RouteReplayFrame = _ => true;
        string? listenError = null;
        for (int bindAttempt = 0; ; bindAttempt++)
        {
            try { feed.StartAsync().GetAwaiter().GetResult(); break; }
            catch (SocketException e) when (bindAttempt < 8 && e.SocketErrorCode == SocketError.AddressAlreadyInUse)
            {
                Thread.Sleep(250);
            }
            catch (SocketException e)
            {
                Trace.TraceWarning($"无法监听本机 GSI 端口：{e.SocketErrorCode}");
                listenError = $"端口 {LocalHttpGsiStateFeed.DefaultPort} 被占用（{e.SocketErrorCode}），继续手动查询。";
                gsiNotice = listenError;
                break;
            }
        }
        var capture = workspace is not null && feed is LocalHttpGsiStateFeed && listenError is null
            ? new LiveMatchCapture(workspace, journal, http, catalog) { Logbook = logbook } : null;
        logbook?.Write("监听",capture is not null ? "已监听 127.0.0.1:41955，等待游戏推送。" :
            listenError ?? gsiNotice ?? "无法初始化 GSI 令牌。请检查本机工具箱目录。");
        if (feed is LocalHttpGsiStateFeed receiver && capture is not null) receiver.AuthenticatedFrame += capture.Observe;
        var verifier = capture is null ? null : new ReplayGsiVerifier(workspace!,new MatchSettlementSource(http), () =>
            GsiConfigInstaller.FindSteamRoot() is { } root && GsiConfigInstaller.FindDotaDirectory(root) is { } dota ? Path.Combine(dota,"replays") : null,logbook!,journal);
        Contracts.IScreenFrameSource frameSource = OperatingSystem.IsWindows() && !webPreview && !smoke
            ? new GdiDesktopFrameCapture()
            : new NoOpScreenFrameSource();
        var vm = new MainOverlayViewModel(data, icons, windows, feed, prefs, workspace, journal, capture, catalog,
            webPreview ? new Uri("http://127.0.0.1:18732/") : endpoints.Publications,
            screenFrameSource: frameSource);
        var collector = new PostGameCollector(
            journal,
            PostGameCollector.DefaultDirectory,
            tryDelegateToCapture: id => capture?.TryWakeOrPromoteForCache(id) == true,
            onImported: id => capture?.NotifyCacheBackfilled(id));
        CancellationTokenSource? postGameSession = null;
        Task postGameWorker = Task.CompletedTask;
        void EnablePostGame(bool enabled)
        {
            if (postGameSession is { } old)
            {
                old.Cancel();
                _ = postGameWorker.ContinueWith(_ => old.Dispose(), TaskScheduler.Default);
            }
            postGameSession = null;
            if (!enabled) return;
            if (webPreview || smoke) { vm.PostGameStatus = "预览模式不读取 Steam 缓存。"; return; }
            var sessionToken = postGameSession = new CancellationTokenSource();
            var ct = sessionToken.Token;
            var previous = postGameWorker;
            void Status(string message) => Dispatcher.UIThread.Post(() =>
            {
                if (postGameSession == sessionToken) vm.PostGameStatus = message;
            });
            postGameWorker = Task.Run(async () =>
            {
                try
                {
                    await previous.ConfigureAwait(false);
                    await collector.RunAsync(Status, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
                catch (Exception e) { Trace.TraceError($"赛后采集停止：{e}"); Status("赛后采集已停止：" + e.Message); }
            });
        }
        vm.PostGameSettingChanged += EnablePostGame;
        EnablePostGame(vm.IsSteamCacheCollectorActive);
        if (verifier is not null && feed is LocalHttpGsiStateFeed replayFeed)
            ConnectReplayReceiver(vm, replayFeed, verifier);
        else if (!smoke) vm.Options.ReplayStatus = listenError ?? "未能启动 GSI 接收器。";
        vm.Options.ReplayFolderRequested += () =>
        {
            string? dir = workspace is null ? null : Path.Combine(workspace,"replay-verification");
            if (!Directory.Exists(dir)) { vm.OperationNotice = "还没有已采集的录像战报。"; return; }
            try { Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { vm.OperationNotice = "无法打开录像采集目录：" + dir; }
        };
        logbook?.Write("设置",vm.Options.CaptureActive ? "已保存开启自动采集。" : "自动采集开关未开启。");
        vm.Options.CaptureFolderRequested += () =>
        {
            if (capture is null)
            {
                vm.OperationNotice = listenError ?? gsiNotice ?? "当前未启用本机采集。";
                return;
            }
            string targetDir = Directory.Exists(capture.DirectoryPath) ? capture.DirectoryPath : FileUserPreferencesStore.AppDirectory;
            if (!Directory.Exists(targetDir))
            {
                vm.OperationNotice = "尚未生成采集目录，启用采集或完成一场对局后会自动创建。";
                return;
            }
            try { Process.Start(new ProcessStartInfo(targetDir) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { vm.OperationNotice = "无法打开采集目录：" + targetDir; }
        };
        EventHandler<string>? diagnosticHandler = null;
        if (feed is LocalHttpGsiStateFeed httpFeed)
        {
            diagnosticHandler = (_, msg) => vm.UpdateGsiDiagnostic(msg);
            httpFeed.DiagnosticNotice += diagnosticHandler;
        }
        void CheckReadiness(GsiConfigState state)
        {
            if (token is null || smoke) return;
            bool? launch = null;
            try { launch = GsiConfigInstaller.InspectLaunchOption(GsiConfigInstaller.FindSteamRoot(), GsiConfigInstaller.ActiveSteamAccount()); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Security.SecurityException)
            { Trace.TraceWarning($"无法读取 Dota 2 启动选项：{ex.GetType().Name}"); }
            vm.RefreshGsiReadiness(state, launch);
            logbook?.Write("配置", (state == GsiConfigState.Installed ? "联动配置已安装。" : "联动配置未就绪，请检查或重新安装。") +
                (launch == true ? "已找到启动参数。" : launch == false ? "未找到启动参数。" : "无法确认启动参数。"),true);
            if (listenError is not null)
            {
                vm.Options.CaptureReadiness = listenError;
                return;
            }
            string cfg = state switch { GsiConfigState.Installed => "联动配置已安装。", GsiConfigState.DotaNotFound => "未找到 Dota 2 游戏目录。",
                GsiConfigState.TokenMismatch or GsiConfigState.NeedsUpgrade => "请重新安装联动配置。", _ => "请先安装联动配置。" };
            vm.Options.CaptureReadiness = cfg + (launch == true ? "已找到启动参数；重启游戏后以收到推送为准。"
                : (launch == false ? "未找到启动参数。" : "未能确认启动参数。") + "请在 Steam → Dota 2 → 属性的原有启动选项后添加下方参数，再重启游戏。");
        }
        if (token is not null && !smoke)
        {
            var gsiState = GsiConfigInstaller.InspectStatus(token);
            CheckReadiness(gsiState);
            if (gsiState == GsiConfigState.TokenMismatch)
                gsiNotice ??= "检测到 Dota 2 联动配置令牌不一致，请重新点击「安装 Dota 2 联动配置」并重启 Dota 2。";
            else if (gsiState == GsiConfigState.NeedsUpgrade)
                gsiNotice ??= "联动配置的接收地址或推送字段不完整。请重新安装 Dota 2 联动配置并重启游戏。";
        }
        vm.Options.GameArt=smoke?null:art;
        var session = new OverlayWindowSession(vm, windows);
        vm.SetShopShelfDrawerHooks(session.TryGetDrawerScreenBounds, session.RunWithTemporaryDrawerHideAsync);
        if(!smoke) session.PrepareForLaunch();
        if (windows is Win32WindowOverlayService native)
        {
            HashSet<string> seenNotices = new(StringComparer.Ordinal);
            native.Notice += message =>
            {
                if (string.IsNullOrWhiteSpace(message) || !seenNotices.Add(message)) return;
                vm.PlatformNotice = string.Join(" ", seenNotices);
            };
            native.ShortcutNoticeChanged += message => vm.ShortcutNotice = message;
            native.SearchRequested += session.Drawer.BeginEquipmentSearch;
            native.CaptureRegisteredShortcut = session.Drawer.CaptureRegisteredShortcut;
            native.Connect(session.Drawer);
        }
        desktop.MainWindow = session.Drawer;
        Program.Launch?.Listen(session.OpenFromTray);
        desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
        var artLifetime = new CancellationTokenSource();
        var guideSyncLifetime = new CancellationTokenSource();
        var updateHttp = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        if (art != null && localIcons != null && !smoke)
        {
            async Task LoadArt(string? choice, bool retry)
            {
                if (vm.Options.ArtBusy) return;
                vm.Options.ArtBusy = true;
                vm.Options.ArtStatus = "正在查找 Dota 2 并准备本机图片…";
                var ct = artLifetime.Token;
                CancellationToken automatic = default;
                var progress = new Progress<string>(s => { if (vm.Options.ArtBusy && !ct.IsCancellationRequested) vm.Options.ArtStatus = s; });
                try
                {
                    if (!retry && art.Active is null && await Task.Run(art.Restore, ct) is { } saved && !ct.IsCancellationRequested)
                    { art.Activate(saved); localIcons.Refresh(desktop.Windows); vm.NotifyGameArtReloaded(); }
                    var result = await Task.Run(() =>
                    {
                        if (choice != null) art.Remember(choice);
                        return art.Prepare(choice ?? art.FindInstall(), retry, ((IProgress<string>)progress).Report, ct);
                    }, ct);
                    ct.ThrowIfCancellationRequested();
                    if (result.Snapshot != art.Active) { art.Activate(result.Snapshot); localIcons.Refresh(desktop.Windows); vm.NotifyGameArtReloaded(); }
                    vm.Options.ArtStatus = result.Status;

                    if ((result.Snapshot?.Available ?? 0) < art.Entries.Count)
                    {
                        automatic = vm.AutomaticGuideToken;
                        if (webPreview || automatic.IsCancellationRequested)
                        {
                            vm.Options.ArtStatus = result.Status + " 已关闭联网补图。";
                            return;
                        }
                        vm.Options.ArtStatus = "本机素材不完整，正在联网补齐缺失图片…";
                        using var download = CancellationTokenSource.CreateLinkedTokenSource(automatic, ct);
                        var webResult = await art.DownloadMissingFromWebAsync(updateHttp,
                            endpoints.Guide, ((IProgress<string>)progress).Report, download.Token);
                        download.Token.ThrowIfCancellationRequested();
                        if (webResult.Snapshot is not null && (webResult.Snapshot != art.Active || webResult.Downloaded > 0))
                        {
                            art.Activate(webResult.Snapshot);
                            localIcons.Refresh(desktop.Windows);
                            vm.NotifyGameArtReloaded();
                        }
                        vm.Options.ArtStatus = webResult.Status;
                        if ((webResult.Snapshot?.Available ?? 0) < art.Entries.Count)
                            vm.OperationNotice = webResult.Status + " 选项 → 更新可重新读取。";
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
                catch (OperationCanceledException) when (automatic.IsCancellationRequested)
                { vm.Options.ArtStatus = "已停止联网补图，本机图片仍可使用。"; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or HttpRequestException)
                { vm.OperationNotice = vm.Options.ArtStatus = "素材图片加载失败：" + e.Message + " 可在选项 → 更新重试。"; }
                finally { vm.Options.ArtBusy = false; }
            }
            vm.Options.LoadArt = path => LoadArt(path, true);
            Dispatcher.UIThread.Post(async () => await LoadArt(null, false));
        }

        string shortRev = pack.DataRevision.Length >= 8 ? pack.DataRevision[..8] : "builtin";
        vm.Options.GuideDataVersionText = $"Build {pack.SourceBuildId} · {shortRev}（{(data.LoadedFromLocalCache ? "本机同步缓存" : "随包内置")}）";
        vm.Options.ToggleGuideAutoSyncAction = vm.ToggleGuideAutoSync;
        if (!smoke && !webPreview && workspace is not null && guideWorkspace is not null)
        {
            var guideStore = new GuideDataStore(guideWorkspace);
            var guideSync = new GuideDataSyncService(updateHttp, guideStore, endpoints.Guide);
            async Task CheckGuideSyncAsync(bool manual)
            {
                if (vm.Options.GuideSyncBusy) return;
                var ct = manual ? guideSyncLifetime.Token : vm.AutomaticGuideToken;
                if (ct.IsCancellationRequested) return;
                vm.Options.GuideSyncBusy = true;
                if (manual) vm.Options.GuideSyncStatus = "正在检查线上图鉴资料…";
                try
                {
                    var res = await guideSync.CheckAndStageAsync(pack, ct);
                    ct.ThrowIfCancellationRequested();
                    vm.Options.GuideSyncStatus = res.Status;
                    if (res.HasPendingRestart && res.PendingBuildId is not null && res.PendingRevision is not null)
                        vm.NotifyPendingGuideUpdate(res.PendingBuildId, res.PendingRevision);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                { vm.Options.GuideSyncStatus = "已停止后台检查，仍可手动检查资料更新。"; }
                catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException or JsonException or TaskCanceledException)
                {
                    Trace.TraceWarning($"线上图鉴资料检查失败：{ex.Message}");
                    vm.Options.GuideSyncStatus = manual ? $"检查失败：{ex.Message}" : "后台检查线上资料暂不可用，稍后自动重试。";
                }
                finally { vm.Options.GuideSyncBusy = false; }
            }

            void RestartForGuideUpdate()
            {
                string? exe = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exe))
                {
                    vm.OperationNotice = "无法定位当前程序路径，请手动重启工具箱以启用新资料。";
                    return;
                }
                try
                {
                    var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
                    psi.ArgumentList.Add("--restart-after");
                    psi.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
                    Process.Start(psi);
                    desktop.Shutdown();
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
                {
                    vm.OperationNotice = $"自动重启失败：{ex.Message} 请手动重启工具箱。";
                }
            }

            vm.Options.CheckGuideSyncAsync = () => CheckGuideSyncAsync(manual: true);
            vm.Options.ToggleGuideAutoSyncAction = () =>
            {
                vm.ToggleGuideAutoSync();
                if (!vm.GuideAutoSync) return;
                if (!vm.HasPendingGuideUpdate) _ = CheckGuideSyncAsync(manual: false);
                if (art is not null && (art.Active?.Available ?? 0) < art.Entries.Count && vm.Options.LoadArt is { } refresh)
                    _ = refresh(null);
            };
            vm.Options.RequestRestartForGuideUpdate = RestartForGuideUpdate;
            vm.RestartForGuideUpdateRequested += RestartForGuideUpdate;

            async Task RunGuideSyncLoopAsync()
            {
                var ct = guideSyncLifetime.Token;
                if (vm.GuideAutoSync) await CheckGuideSyncAsync(manual: false);
                using var timer = new PeriodicTimer(TimeSpan.FromMinutes(30));
                try
                {
                    while (await timer.WaitForNextTickAsync(ct))
                    {
                        if (vm.GuideAutoSync && !vm.HasPendingGuideUpdate)
                            await CheckGuideSyncAsync(manual: false);
                    }
                }
                catch (OperationCanceledException) { }
            }

            var updates = vm.Options.Updates;
            updates.Connect(new GithubUpdates(updateHttp), workspace, () => desktop.Shutdown());
            session.Drawer.Opened += async (_, _) =>
            {
                try { await PortableUpdate.FinishAsync(desktop.Args ?? []); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or TimeoutException)
                { vm.OperationNotice = "更新已安装，旧版备份尚未清理：" + e.Message; }
                if (desktop.Args is ["--update-failed", var folder])
                    vm.OperationNotice = $"上次更新失败。请从发行页手动下载；诊断记录位于安装目录的 {folder}。";
                await updates.OnFirstOpenAsync();
                if (updates.HasUpdate) vm.OperationNotice = updates.Status + "，可在选项 → 更新查看。";
                _ = RunGuideSyncLoopAsync();
            };
        }

        void InstallGsi()
        {
            if (token is null) { vm.OperationNotice = gsiNotice ?? "无法读取本机联动令牌。"; return; }
            try
            {
                string? root = GsiConfigInstaller.FindSteamRoot();
                string? dir = root is null ? null : GsiConfigInstaller.FindDotaDirectory(root);
                if (dir is null) { vm.OperationNotice = "Steam 游戏库未找到 Dota 2。"; return; }
                GsiConfigInstaller.Install(dir, token);
                CheckReadiness(GsiConfigState.Installed);
                vm.OperationNotice = "已写入联动配置。请在 Steam 启动项添加 -gamestateintegration 并重启 Dota 2。";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            { vm.OperationNotice = $"未能写入联动配置：{e.Message}"; }
        }

        session.Drawer.InstallGsiRequested += (_, _) => InstallGsi();
        session.Drawer.RecheckGsiRequested += (_, _) =>
        {
            if (token is null) { vm.OperationNotice = gsiNotice ?? "无法读取本机联动令牌。"; return; }
            var rechecked = GsiConfigInstaller.InspectStatus(token);
            CheckReadiness(rechecked);
            vm.OperationNotice = vm.IsGsiLaunchAvailable
                ? "已检测到 -gamestateintegration，联动相关功能已解锁。"
                : $"仍未检测到 {GsiConfigInstaller.LaunchOption}，请添加启动项并保存 Steam 设置后重试。";
        };
        session.Drawer.QuitRequested += (_, _) => desktop.Shutdown();
        using var iconStream = AssetLoader.Open(new Uri("avares://MidwayOverlay/Data/Overlay.ico"));
        var open = new NativeMenuItem("打开速查抽屉");
        open.Click += (_, _) => session.OpenFromTray();
        var options = new NativeMenuItem("选项");
        options.Click += (_, _) => { session.OpenFromTray(); vm.SwitchSectionCommand.Execute("Options"); };
        var quit = new NativeMenuItem("退出工具箱");
        quit.Click += (_, _) => desktop.Shutdown();
        var trayMenu = new NativeMenu { Items = { open, options } };
        if (OperatingSystem.IsWindows())
        {
            var taskbar = new NativeMenuItem("托盘图标显示设置…");
            taskbar.Click += (_, _) =>
            {
                try { Process.Start(new ProcessStartInfo("ms-settings:taskbar") { UseShellExecute = true }); }
                catch (System.ComponentModel.Win32Exception)
                {
                    session.OpenFromTray();
                    vm.OperationNotice = "无法打开任务栏设置。可展开时钟旁的隐藏图标，将工具箱图标拖到时钟旁。";
                }
            };
            trayMenu.Items.Add(taskbar);
        }
        trayMenu.Items.Add(new NativeMenuItemSeparator());
        trayMenu.Items.Add(quit);
        var tray = new TrayIcon { Icon = new WindowIcon(iconStream), ToolTipText = "迷乱奇境 · 局内速查",
            Menu = trayMenu, IsVisible = true };
        tray.Clicked += (_, _) => session.OpenFromTray();
        if (smoke)
            session.Drawer.Opened += async (_, _) =>
            {
                try { await PortableUpdate.FinishAsync(desktop.Args ?? []); }
                catch (Exception e) { Trace.TraceError($"更新收尾自检失败：{e}"); desktop.Shutdown(5); return; }
                await CheckWindowsAsync(desktop, session, vm);
            };

        desktop.Exit += (_, _) =>
        {
            logbook?.Write("退出","工具箱已关闭。");
            tray.Dispose();
            artLifetime.Cancel(); artLifetime.Dispose();
            guideSyncLifetime.Cancel(); guideSyncLifetime.Dispose();
            vm.Options.Updates.Dispose();
            updateHttp.Dispose();
            if (feed is LocalHttpGsiStateFeed receiverAtExit)
            {
                if (capture is not null) receiverAtExit.AuthenticatedFrame -= capture.Observe;
                if (diagnosticHandler is not null) receiverAtExit.DiagnosticNotice -= diagnosticHandler;
            }
            feed.DisposeAsync().AsTask().GetAwaiter().GetResult();
            verifier?.Dispose();
            vm.PostGameSettingChanged -= EnablePostGame;
            EnablePostGame(false);
            postGameWorker.GetAwaiter().GetResult();
            vm.Dispose();
            windows.Dispose();
            http.Dispose();
        };
        if (gsiNotice is not null) vm.Options.CaptureReadiness = vm.OperationNotice = gsiNotice;
    }

    internal static void ConnectReplayReceiver(MainOverlayViewModel vm, LocalHttpGsiStateFeed feed, ReplayGsiVerifier verifier)
    {
        verifier.Changed += text => Dispatcher.UIThread.Post(()=>vm.Options.ReplayStatus=text);
        verifier.Enable(vm.ReplayVerificationEnabled);
        feed.RouteReplayFrame = verifier.TryObserve;
        vm.ReplayVerificationChanged += verifier.Enable;
    }

    private static async Task CheckWindowsAsync(IClassicDesktopStyleApplicationLifetime desktop,
        OverlayWindowSession session, MainOverlayViewModel vm)
    {
        static Task Frame(Window window)
        {
            var frame = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.RequestAnimationFrame(_ => Dispatcher.UIThread.Post(() => frame.TrySetResult()));
            return frame.Task;
        }
        try
        {
            await Frame(session.Drawer);
            if (vm.SelectedHero is not null || vm.SelectedEquipment is not null) throw new InvalidDataException("启动存在预选项。");
            vm.SwitchSectionCommand.Execute("Reports");
            await Frame(session.Drawer);
            if (!vm.IsReportsTab || !vm.Reports.ShowImport) throw new InvalidDataException("战报导入页未就绪。");
            vm.SwitchSectionCommand.Execute("Build");
            await Frame(session.Drawer);
            var workshop = vm.Builds.Workshop;
            if (!vm.IsBuildTab || !vm.Builds.IsWorkshop || !workshop.ShowHeroPicker)
                throw new InvalidDataException("工坊英雄选择页未就绪。");
            workshop.ChooseHero(workshop.WorkshopHeroes[0]);
            workshop.EquipItem(workshop.EquipItems[0].Key);
            workshop.ToggleSouvenir(workshop.SouvenirChoices[0].Id);
            workshop.PreviewTreeCommand.Execute("full");
            await Frame(session.Drawer);
            workshop.OpenShare();
            await Frame(session.Drawer);
            if (workshop.CurrentPreviewPng is not { Length: > 0 }) throw new InvalidDataException("六格工坊分享图未生成。");
            var link = workshop.ShareLink;
            workshop.CloseShare();
            workshop.OpenImport();
            workshop.ImportInputText = link;
            workshop.ParseImport();
            if (!workshop.HasImportPreview) throw new InvalidDataException("六格工坊分享链接自检失败。");
            workshop.ApplyImportedToWorkshop();
            if (!workshop.TreeFull || workshop.SelectedSouvenirs.Count != 1 || !workshop.HasActiveItem)
                throw new InvalidDataException("工坊配装回读不完整。");
            vm.Builds.BackToLibraryCommand.Execute(null);
            await Frame(session.Drawer);
            if (!vm.Builds.IsLibrary) throw new InvalidDataException("方案库未就绪。");
            vm.SwitchSectionCommand.Execute("Enhance");
            await Frame(session.Drawer);
            if (!vm.Codex.IsOverviewActive || vm.Codex.SelectedHero?.Name != workshop.SelectedHero.Name)
                throw new InvalidDataException("强化页与所选英雄不一致。");
            using(var publish=vm.WebsiteDraft(new Models.BuildPlan("smoke-local",1,"发布预览",null,
                [new Models.BuildGoal(Models.BuildGoalKind.Equipment,["item_blink"])])))
            {
                var dialog=new WebsitePublishWindow {DataContext=publish};
                try
                {
                    dialog.Show(session.Drawer);await Frame(dialog);
                    publish.PreviewCommand.Execute(null);await Frame(dialog);
                    if(!publish.IsPreview || !publish.PublicJson.Contains("midway-publication-v1",StringComparison.Ordinal) ||
                        publish.PublicJson.Contains("smoke-local",StringComparison.Ordinal))
                        throw new InvalidDataException("作品预览或公开字段自检失败。");
                }
                finally{dialog.Close();}
            }
            vm.SwitchSectionCommand.Execute("Shop");
            foreach (string section in new[] { "Souvenirs", "Augments", "Stages", "Bosses", "Bonus", "Intermission", "Codex:Heroes", "Codex:Blessings", "Codex:Achievements", "Codex:Mechanics", "Codex:Updates" })
            {
                vm.SwitchSectionCommand.Execute(section);
                await Frame(session.Drawer);
            }
            vm.SwitchSectionCommand.Execute("Shop");
            vm.SwitchSectionCommand.Execute("Options");
            foreach (string tab in new[] { "Keys", "Windows", "Appearance" })
            {
                vm.Options.SelectSectionCommand.Execute(tab);
                await Frame(session.Drawer);
            }
            vm.LeaveOptions();
            vm.SelectHero("祈求者");
            vm.SelectEquipment(vm.FilteredEquipment.Single(e => e.Key == "item_black_king_bar"));
            vm.TogglePinEquipment(vm.SelectedEquipment);
            await Frame(session.Hud);
            vm.TogglePassThrough();
            bool interactive = session.Hud.IsVisible && session.Hud.IsHitTestVisible && session.Hud.CanResize;
            vm.TogglePassThrough();
            desktop.Shutdown(interactive && !session.Hud.IsHitTestVisible && !session.Hud.CanResize ? 0 : 5);
        }
        catch (Exception e)
        {
            Trace.TraceError($"窗口自检失败：{e}");
            desktop.Shutdown(5);
        }
    }
}

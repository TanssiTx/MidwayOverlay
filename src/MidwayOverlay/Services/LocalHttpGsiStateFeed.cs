using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

/// <summary>Dota 2 本机 GSI 接收器。不需要 HTTP.sys URL 保留或管理员权限。</summary>
public sealed class LocalHttpGsiStateFeed : IGsiStateFeed
{
    public const int DefaultPort = 41955;
    private const int MaxHeader = 8192, MaxBody = 256 * 1024;
    private readonly TcpListener _listener;
    private readonly string _token;
    private readonly TimeSpan _idle;
    private readonly SemaphoreSlim _lifecycle = new(1);
    private readonly SemaphoreSlim _requestSlots = new(8, 8);
    private readonly object _state = new();
    private readonly HashSet<Task> _activeClients = [];
    private CancellationTokenSource? _stop;
    private Task? _running;
    private long _lastReceived;
    private bool _reportedTokenMismatch;
    private GameLiveSnapshot _snapshot = GameLiveSnapshot.Disconnected;

    public LocalHttpGsiStateFeed(string token, int port = DefaultPort, TimeSpan? heartbeatTimeout = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        _token = token;
        // 局内暂停、加载、回合切换或切屏时 Dota 2 推送间隔可能超过 15 秒；默认放宽到 60 秒防止误退回手动模式。
        _idle = heartbeatTimeout ?? TimeSpan.FromSeconds(60);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_idle, TimeSpan.Zero);
        _listener = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    public GameLiveSnapshot CurrentSnapshot => Volatile.Read(ref _snapshot);
    public event EventHandler<GameLiveSnapshot>? SnapshotReceived;
    public event EventHandler<string>? DiagnosticNotice;
    // 只在令牌验证通过后同步交付；订阅者必须在返回前完成脱敏，不能持有 JsonDocument。
    internal event Action<GameLiveSnapshot, JsonElement, DateTimeOffset>? AuthenticatedFrame;
    internal Func<GameLiveSnapshot,bool>? RouteReplayFrame { get; set; }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_running is not null) return;
            _listener.Start(8);
            _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var ct = _stop.Token;
            _running = Task.WhenAll(ReceiveAsync(ct), WatchHeartbeatAsync(ct));
        }
        finally { _lifecycle.Release(); }
    }

    public async Task StopAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_running is null) return;
            await _stop!.CancelAsync().ConfigureAwait(false);
            try { await _running.ConfigureAwait(false); }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
            finally
            {
                _listener.Stop();
                Task[] pending;
                lock (_activeClients) pending = [.. _activeClients];
                if (pending.Length > 0)
                {
                    try { await Task.WhenAll(pending).ConfigureAwait(false); }
                    catch { /* 单连接异常已在 ProcessClientAsync 内部处理。 */ }
                }
                _stop.Dispose();
                _stop = null;
                _running = null;
                lock (_state)
                    if (CurrentSnapshot.IsConnected) Publish(GameLiveSnapshot.Disconnected);
            }
        }
        finally { _lifecycle.Release(); }
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    private async Task ReceiveAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (ObjectDisposedException) when (ct.IsCancellationRequested) { break; }
            catch (SocketException e)
            {
                if (ct.IsCancellationRequested) break;
                Trace.TraceWarning($"GSI 接受连接失败：{e.SocketErrorCode}");
                continue;
            }
            Task task = ProcessClientAsync(client, ct);
            lock (_activeClients) _activeClients.Add(task);
            _ = task.ContinueWith(static (t, state) =>
            {
                var set = (HashSet<Task>)state!;
                lock (set) set.Remove(t);
            }, _activeClients, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    private async Task ProcessClientAsync(TcpClient client, CancellationToken ct)
    {
        bool acquired = false;
        try
        {
            await _requestSlots.WaitAsync(ct).ConfigureAwait(false);
            acquired = true;
            using var owned = client;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(3));
            await HandlePostAsync(owned.GetStream(), deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { Trace.TraceWarning("GSI 请求超时，已关闭该连接。"); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or InvalidOperationException)
        { Trace.TraceWarning($"GSI 连接中断：{e.GetType().Name}"); }
        finally
        {
            if (acquired) _requestSlots.Release();
            else client.Dispose();
        }
    }

    private async Task HandlePostAsync(NetworkStream stream, CancellationToken ct)
    {
        // 头部和正文可以分片或在同一包中到达。按字节计数，不用字符读取器预读正文。
        byte[] buffer = new byte[MaxHeader];
        int used = 0, separator;
        do
        {
            int read = await stream.ReadAsync(buffer.AsMemory(used), ct).ConfigureAwait(false);
            if (read == 0) return;
            used += read;
            separator = buffer.AsSpan(0, used).IndexOf("\r\n\r\n"u8);
            if (separator < 0 && used == MaxHeader)
            {
                await ReplyAsync(stream, "431 Request Header Fields Too Large", ct).ConfigureAwait(false);
                return;
            }
        } while (separator < 0);

        string[] lines = Encoding.ASCII.GetString(buffer, 0, separator).Split("\r\n");
        string[] request = lines[0].Split(' ');
        if (request.Length != 3 || request[2] is not ("HTTP/1.0" or "HTTP/1.1"))
        { await ReplyAsync(stream, "400 Bad Request", ct).ConfigureAwait(false); return; }
        if (request[0] != "POST")
        { await ReplyAsync(stream, "405 Method Not Allowed", ct).ConfigureAwait(false); return; }
        string target = request[1];
        bool validPath = target == "/" ||
            (Uri.TryCreate(target, UriKind.Absolute, out var absUri) && absUri.IsLoopback && absUri.AbsolutePath == "/");
        if (!validPath)
        { await ReplyAsync(stream, "404 Not Found", ct).ConfigureAwait(false); return; }

        int length = -1;
        bool expectContinue = false;
        foreach (string line in lines.Skip(1))
        {
            int colon = line.IndexOf(':');
            if (colon < 1) { await ReplyAsync(stream, "400 Bad Request", ct).ConfigureAwait(false); return; }
            string name = line[..colon], value = line[(colon + 1)..].Trim();
            if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) &&
                (length != -1 || !int.TryParse(value, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out length)))
            { await ReplyAsync(stream, "400 Bad Request", ct).ConfigureAwait(false); return; }
            if (name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase))
            { await ReplyAsync(stream, "400 Bad Request", ct).ConfigureAwait(false); return; }
            if (name.Equals("Expect", StringComparison.OrdinalIgnoreCase))
                expectContinue = value.Equals("100-continue", StringComparison.OrdinalIgnoreCase);
        }
        if (length < 0) { await ReplyAsync(stream, "411 Length Required", ct).ConfigureAwait(false); return; }
        if (length > MaxBody) { await ReplyAsync(stream, "413 Content Too Large", ct).ConfigureAwait(false); return; }
        if (expectContinue)
            await stream.WriteAsync("HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray(), ct).ConfigureAwait(false);
        byte[] body = new byte[length];
        int offset = separator + 4, buffered = Math.Min(length, used - offset);
        buffer.AsSpan(offset, buffered).CopyTo(body);
        await stream.ReadExactlyAsync(body.AsMemory(buffered), ct).ConfigureAwait(false);
        var receivedUtc = DateTimeOffset.UtcNow;

        try
        {
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            if (!string.Equals(String(Field(root, "auth"), "token"), _token, StringComparison.Ordinal))
            {
                bool shouldNotify = false;
                lock (_state)
                {
                    if (!_reportedTokenMismatch)
                    {
                        _reportedTokenMismatch = true;
                        shouldNotify = true;
                    }
                }
                if (shouldNotify)
                    DiagnosticNotice?.Invoke(this, "收到 Dota 2 推送但令牌不匹配（403），请重新点击「安装 Dota 2 联动配置」并重启 Dota 2。");
                await ReplyAsync(stream, "403 Forbidden", ct).ConfigureAwait(false);
                return;
            }
            bool shouldClear = false;
            lock (_state)
            {
                if (_reportedTokenMismatch)
                {
                    _reportedTokenMismatch = false;
                    shouldClear = true;
                }
            }
            if (shouldClear) DiagnosticNotice?.Invoke(this, "");
            var hero = Field(root, "hero");
            var player = Field(root, "player");
            var map = Field(root, "map");
            var owned = ReadInventory(Field(root, "items"));
            int? gold = Integer(player, "gold");
            if (gold is null && Integer(player, "gold_reliable") is { } rel && Integer(player, "gold_unreliable") is { } unrel)
                gold = rel + unrel;
            var custom = String(map, "customgamename");
            var time = Integer(map, "game_time");
            string? activity = String(player, "activity");
            // 账号只在内存中比较是否为参赛者，不保留或发给战绩接口。
            var self = PositiveId(Field(root, "provider"), "steamid");
            var owner = PositiveId(player, "steamid");
            bool spectator = activity is "spectating" or "watching" || Field(player, "team2").ValueKind == JsonValueKind.Object
                || Field(player, "team3").ValueKind == JsonValueKind.Object || String(player, "team_name") == "spectator"
                || Bool(map, "spectator") == true;
            bool midway = string.Equals(custom, "dark_carnival", StringComparison.OrdinalIgnoreCase) ||
                (!GameLiveSnapshot.HasReadableActivityName(custom) && owned?.Any(s => s.Key == "item_dark_carnival_souvenir_activator" ||
                    s.Key.StartsWith("item_dark_carnival_relic_", StringComparison.Ordinal)) == true);
            int? playerSlot = Integer(player, "player_slot") is >= 0 and <= 255 and var validated ? validated : null;
            // 活动四人同行。不把普通对局的 playerid 当成含阵营编码的结算槽位。
            if (playerSlot is null && midway && Integer(player, "playerid") is >= 0 and <= 3 and var playerId) playerSlot = playerId;
            // 玩家视角传扁平的 player，观战视角按队伍分组。活动局缺 activity 时，仍可核对其玩家身份及槽位。
            bool? participant = spectator || activity == "menu" ? false : self.HasValue && owner.HasValue
                ? self == owner : activity == "playing" || (activity is null && owner.HasValue && playerSlot.HasValue) ? true : null;
            var snapshot = new GameLiveSnapshot(true, String(hero, "name"), String(hero, "localized_name"),
                gold, owned?.Select(s => s.Key).ToArray() ?? [], time ?? 0)
            {
                HasInventoryData = owned is not null, InventorySlots = owned, HasGameTime = time.HasValue,
                MatchId = PositiveId(map, "matchid"), PlayerSlot = playerSlot,
                HeroId = Integer(hero, "id") is > 0 and var heroId ? heroId : null, IsLocalParticipant = participant,
                IsSpectatorView = spectator && activity != "menu", IsMenu = activity == "menu",
                CustomGameName = custom, GameState = String(map, "game_state"),
                HasMidwayEvidence = midway,
                HasScepter = Bool(hero, "aghanims_scepter"), HasShard = Bool(hero, "aghanims_shard")
            };
            lock (_state)
            {
                if (RouteReplayFrame?.Invoke(snapshot) != true)
                {
                    _lastReceived = Stopwatch.GetTimestamp();
                    Publish(snapshot);
                    AuthenticatedFrame?.Invoke(snapshot, root, receivedUtc);
                }
            }
        }
        catch (JsonException e)
        {
            Trace.TraceWarning($"GSI JSON 无法解析（{length} 字节，行 {e.LineNumber}）。");
            RequestRejected?.Invoke("已收到请求，但 JSON 无法解析。");
        }
        await ReplyAsync(stream, "200 OK", ct).ConfigureAwait(false);
    }

    private static List<LiveInventorySlot>? ReadInventory(JsonElement items)
    {
        if (items.ValueKind != JsonValueKind.Object) return null;
        List<LiveInventorySlot> owned = [];
        bool recognized = items.GetPropertyCount() == 0;
        foreach (var slot in items.EnumerateObject())
        {
            if (slot.Name is not ("neutral0" or ['s','l','o','t', >= '0' and <= '8']
                    or ['s','t','a','s','h', >= '0' and <= '5'])) continue;
            var key = String(slot.Value, "name");
            if (string.IsNullOrWhiteSpace(key)) return null;
            recognized = true;
            if (key != "empty") owned.Add(new(slot.Name, key));
        }
        // 只有观战分组等未知字段时，不能把它解释成玩家卖光了材料。
        return recognized ? owned : null;
    }

    internal event Action<string>? RequestRejected;
    private ValueTask ReplyAsync(NetworkStream stream, string status, CancellationToken ct)
    {
        if (status != "200 OK") RequestRejected?.Invoke(status == "403 Forbidden" ? "令牌不符（403），请重新安装联动配置并重启游戏。" : $"请求未通过 HTTP 检查：{status}。");
        return stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"), ct);
    }

    private static JsonElement Field(JsonElement node, string key)
        => node.ValueKind == JsonValueKind.Object && node.TryGetProperty(key, out var value) ? value : default;
    private static string? String(JsonElement node, string key)
        => Field(node, key) is { ValueKind: JsonValueKind.String } s ? s.GetString() : null;
    private static int? Integer(JsonElement node, string key)
        => Field(node, key) is { ValueKind: JsonValueKind.Number } n && n.TryGetInt32(out int value) ? value : null;
    private static ulong? PositiveId(JsonElement node, string key) => Field(node, key) switch
    {
        { ValueKind: JsonValueKind.Number } n when n.TryGetUInt64(out var id) && id > 0 => id,
        { ValueKind: JsonValueKind.String } s when ulong.TryParse(s.GetString(), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var id) && id > 0 => id,
        _ => null
    };
    private static bool? Bool(JsonElement node, string key) => Field(node, key).ValueKind switch
    {
        JsonValueKind.True => true, JsonValueKind.False => false, _ => null
    };

    private async Task WatchHeartbeatAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_idle < TimeSpan.FromSeconds(1) ? _idle : TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            lock (_state)
                if (CurrentSnapshot.IsConnected && Stopwatch.GetElapsedTime(_lastReceived) >= _idle)
                    Publish(GameLiveSnapshot.Disconnected);
    }

    private void Publish(GameLiveSnapshot value)
    {
        Volatile.Write(ref _snapshot, value);
        SnapshotReceived?.Invoke(this, value);
    }
}

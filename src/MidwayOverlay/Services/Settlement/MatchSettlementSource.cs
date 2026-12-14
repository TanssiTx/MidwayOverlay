using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;
using SharpCompress.Common;
using SharpCompress.Compressors.BZip2;
using SharpCompress.Compressors.ZStandard;

namespace MidwayOverlay.Services;

/// <summary>只读取公开活动表或用户选择的文件，不登录 Steam，不上传录像，不提交解析作业。</summary>
public sealed class MatchSettlementSource(HttpClient http) : IMatchSettlementSource
{
    private const int MaxJson = 64 * 1024 * 1024, MaxMetadata = 4 * 1024 * 1024;
    private const string ImportHint = "可稍后重查，或导入同场已下载的 .dem 录像补全。";

    public async Task<MatchReport> FetchAsync(ulong matchId, CancellationToken cancellationToken)
    {
        if (matchId == 0) throw new ArgumentOutOfRangeException(nameof(matchId), "请输入有效的比赛号。");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            var uri = $"https://api.opendota.com/api/matches/{matchId.ToString(CultureInfo.InvariantCulture)}?meta=1";
            using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var wait = response.Headers.RetryAfter?.Delta ?? (response.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow);
                var hint = wait is { TotalSeconds: > 0 } after ? $"请至少等待 {Math.Ceiling(after.TotalSeconds):0} 秒再试。" : "请稍后重试。";
                throw new HttpRequestException($"OpenDota 请求受限。{hint}也可以导入本地录像。", null, response.StatusCode);
            }
            if (response.StatusCode == HttpStatusCode.NotFound)
                throw new HttpRequestException("OpenDota 暂未收录该比赛。" + ImportHint, null, response.StatusCode);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"OpenDota 暂不可用（HTTP {(int)response.StatusCode}）。" + ImportHint, null, response.StatusCode);
            if (response.Content.Headers.ContentLength > MaxJson) throw new InvalidDataException("公开战绩响应过大，未导入。");
            using var stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            using var storage = new MemoryStream();
            byte[] block = new byte[32768];
            int length;
            while ((length = await stream.ReadAsync(block, deadline.Token).ConfigureAwait(false)) != 0)
            {
                if (storage.Length + length > MaxJson) throw new InvalidDataException("公开战绩响应过大，未导入。");
                storage.Write(block, 0, length);
            }
            return await Task.Run(() => ReadJson(storage.GetBuffer().AsMemory(0,(int)storage.Length),
                matchId, ReportSource.OpenDota), deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException e) when (!cancellationToken.IsCancellationRequested)
        { throw new TimeoutException("查询 OpenDota 超时。" + ImportHint, e); }
        catch (HttpRequestException e) when (!e.StatusCode.HasValue)
        { throw new HttpRequestException("无法连接 OpenDota。" + ImportHint, e); }
    }

    public Task<MatchReport> ImportAsync(Stream input, string fileName, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            try { return ReadFile(input, fileName, cancellationToken, compressed: false); }
            catch (EndOfStreamException e) { throw new InvalidDataException("文件被截断，请确认下载已完成。", e); }
            catch (SharpCompressException e) { throw new InvalidDataException("赛后文件解压失败，压缩数据不完整或损坏。", e); }
            catch (DecoderFallbackException e) { throw new InvalidDataException("活动表包含无效的 UTF-8 文本。", e); }
        }, cancellationToken);

    private static MatchReport ReadFile(Stream input, string fileName, CancellationToken ct, bool compressed)
    {
        byte[] header = new byte[8];
        int n = input.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
        var magic = header.AsSpan(0,n);
        using var restored = new BufferedStream(new PrefixStream(header.AsMemory(0, n), input), 65536);
        if (magic.SequenceEqual("PBDEMS2\0"u8)) return ReplaySettlement.ReadDemo(restored, ct);
        bool zstd = magic.StartsWith((ReadOnlySpan<byte>)[0x28, 0xb5, 0x2f, 0xfd]), bz = magic.StartsWith("BZh"u8);
        if (zstd || bz)
        {
            if (compressed) throw new InvalidDataException("文件包含多层压缩，未导入。");
            using Stream unpacked = zstd ? new DecompressionStream(restored) :
                BZip2Stream.Create(restored, SharpCompress.Compressors.CompressionMode.Decompress, decompressConcatenated:false);
            return ReadFile(unpacked, fileName, ct, compressed:true);
        }
        bool isJson = Path.GetExtension(fileName).Equals(".json", StringComparison.OrdinalIgnoreCase) ||
                      magic.StartsWith((ReadOnlySpan<byte>)[0xef,0xbb,0xbf]) || magic.TrimStart((byte)' ').StartsWith("{"u8);
        byte[] raw = ReadBounded(restored, isJson ? MaxJson : MaxMetadata, ct);
        if (isJson) return ReadJson(raw, null, ReportSource.SavedJson);
        if (fileName.EndsWith(".dem", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("文件不是完整的 Source 2 录像。");
        return ReplaySettlement.ReadMeta(raw);
    }

    private static byte[] ReadBounded(Stream stream, int limit, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        byte[] block = new byte[32768];
        for (;;)
        {
            ct.ThrowIfCancellationRequested();
            int n = stream.Read(block);
            if (n == 0) break;
            if (buffer.Length + n > limit) throw new InvalidDataException("数据超过赛后文件大小上限。");
            buffer.Write(block,0,n);
        }
        return buffer.ToArray();
    }

    internal static MatchReport? ReadCachedMetadata(Stream body, bool zstd, ulong expected, CancellationToken ct)
    {
        using Stream unpacked = zstd ? new DecompressionStream(body) :
            BZip2Stream.Create(body, SharpCompress.Compressors.CompressionMode.Decompress, decompressConcatenated:false);
        var file = ReplaySettlement.ReadMetadata(ReadBounded(unpacked, MaxMetadata, ct));
        if (file.MatchId != expected) throw new InvalidDataException("缓存中的比赛号与结算不符。");
        if (file.EventId != ActivityTable.EventId || file.Table.Length == 0) return null;
        return ActivityTable.Complete(new MatchReport { MatchId = expected, Source = ReportSource.Metadata },
            file.Version, file.EventId, file.Table);
    }

    private static MatchReport ReadJson(ReadOnlyMemory<byte> raw, ulong? expectedId, ReportSource source)
    {
        try
        {
            if (raw.Span.StartsWith((ReadOnlySpan<byte>)[0xef,0xbb,0xbf])) raw = raw[3..];
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            if(source==ReportSource.SavedJson && root.Text("format")==WebsitePublicationCodec.FileFormat)
            {
                var work=WebsitePublicationCodec.ReadFile(root);
                if(work.Publication.Report is not { } published) throw new InvalidDataException("这份作品仅含 Build，请在方案库导入。");
                return PortableSettlementCodec.ReadPublicReport(published,work.PublicationId);
            }
            // beta.4 录像核验及本机归档写出的是 MatchReport，不是 OpenDota 的 match_id 格式。
            if (source == ReportSource.SavedJson && root.Id("matchId") is { } localId && root.Prop("activityTable").ValueKind != JsonValueKind.Undefined)
            {
                if (localId == 0 || expectedId.HasValue && localId != expectedId) throw new InvalidDataException("本地战报比赛号不符。");
                var encoded = root.Prop("activityTable");
                if (encoded.ValueKind != JsonValueKind.String || encoded.GetString()!.Length > (ActivityTable.MaxBytes+2)/3*4)
                    throw new InvalidDataException("本地战报缺少有效活动原表。");
                var localRoster = root.Prop("players");
                if (localRoster.ValueKind != JsonValueKind.Array || localRoster.GetArrayLength() is < 1 or > 10)
                    throw new InvalidDataException("本地战报的队员记录无效。");
                var identities = localRoster.EnumerateArray().Select(p => new MatchPlayer { Slot=p.RequiredInt("slot"), HeroId=p.RequiredInt("heroId"), Level=p.Int("level") }).ToArray();
                if (identities.Any(p=>p.Slot is <0 or >255 || p.HeroId<0) || identities.DistinctBy(p=>p.Slot).Count()!=identities.Length)
                    throw new InvalidDataException("本地战报的玩家槽位或英雄无效。");
                if (root.Int("source") == (int)ReportSource.Metadata && root.Prop("captureRunId").ValueKind == JsonValueKind.String)
                    identities = MetadataRoster.RemoveLegacyHint(identities, root.Int("normalizerVersion") ?? 1);
                var local = ActivityTable.Complete(new MatchReport { MatchId=localId, Source=source, Players=identities,
                    StartedAt=root.Prop("startedAt") is {ValueKind:JsonValueKind.String} start && start.TryGetDateTimeOffset(out var at) ? at : null,
                    ReplayBuild=root.Int("replayBuild"), ProviderPatch=root.Int("providerPatch") },
                    root.RequiredInt("metadataVersion"),root.RequiredInt("eventId"),encoded.GetBytesFromBase64());
                if (local.Players.Length!=identities.Length) throw new InvalidDataException("本地战报的玩家槽位与活动原表不符。");
                return local;
            }
            if (PortableSettlementCodec.TryReadPortableJson(root, expectedId, source, out var portable) && portable is not null)
                return portable;
            ulong id = root.Id("match_id") ?? 0;
            if (id == 0 || (expectedId.HasValue && expectedId != id))
                throw new InvalidDataException("战绩返回的比赛号缺失或与查询不符。");
            var wrapper = root.Prop("metadata");
            if (wrapper.ValueKind is not (JsonValueKind.Object or JsonValueKind.Null or JsonValueKind.Undefined))
                throw new InvalidDataException("战绩的元数据响应格式无效。");
            var file = wrapper.Prop("data");
            var metadata = file.Prop("metadata");
            if (file.ValueKind == JsonValueKind.Object && file.Id("match_id") != id)
                throw new InvalidDataException("战绩与详细元数据的比赛号不一致。");
            if (file.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.Object))
                throw new InvalidDataException("战绩元数据格式无效。");
            var players = root.Prop("players");
            if (players.ValueKind != JsonValueKind.Array || players.GetArrayLength() == 0)
                throw new InvalidDataException("战绩没有可核验的玩家槽位。");
            List<MatchPlayer> roster = [];
            HashSet<int> slots = [];
            bool? agreed = null;
            int? sharedTeam = null;
            bool allAgree = true, sawCarnivalItem = false;
            foreach (var p in players.EnumerateArray())
            {
                int slot = p.RequiredInt("player_slot");
                if (!slots.Add(slot)) throw new InvalidDataException("战绩包含重复的玩家槽位。");
                sawCarnivalItem |= p.Int("item_neutral") == 12422;
                var custom = p.Prop("custom_game"); bool? won = custom.Flag("winner"); int? team = custom.Int("team");
                allAgree &= won.HasValue && team.HasValue && (!agreed.HasValue || agreed == won) && (!sharedTeam.HasValue || sharedTeam == team);
                agreed ??= won; sharedTeam ??= team;
                List<MatchItem> items = [];
                for (int i = 0; i < 9; i++)
                {
                    var key = i < 6 ? $"item_{i}" : $"backpack_{i-6}";
                    if (p.Int(key) is > 0 and var numeric && numeric != 12422)
                        items.Add(new MatchItem { RecordIndex = i + 1, Slot = i, ItemId = numeric });
                }
                // 普通战绩的英雄伤害、治疗或 A 杖 0 不代表活动口径；零值不推断缺少升级。
                roster.Add(new MatchPlayer { Slot = slot, HeroId = p.Int("hero_id") ?? 0, Level = p.Int("level"),
                    Deaths = p.Int("deaths"), Items = items.ToArray(), HasShard = p.Flag("aghanims_shard") is true ? true : null,
                    HasScepter = p.Flag("aghanims_scepter") is true || items.Any(i => i.ItemId == 108) ? true : null });
            }
            string detailHint = wrapper.Text("error") switch
            {
                "no gcdata" => "OpenDota 尚无本场录像定位信息，只能显示基础战绩。",
                { Length: > 0 } => "OpenDota 未能取得本场赛后元数据，只能显示基础战绩。",
                _ => "只有基础战绩，暂未取得活动详细结算。"
            };
            var basic = new MatchReport
            {
                MatchId = id, Source = source, IsConfirmedMidway = sawCarnivalItem,
                DurationSeconds = root.Int("duration"), ProviderPatch = root.Int("patch"),
                StartedAt = root.Long("start_time") is >= 0 and <= 253402300799 and var epoch ? DateTimeOffset.FromUnixTimeSeconds(epoch) : null,
                Won = allAgree && sawCarnivalItem && root.Int("game_mode") == 19 && root.Int("lobby_type") == 12 ? agreed : null,
                Players = roster.OrderBy(p => p.Slot).ToArray(), Coverage = ReportCoverage.Basic,
                DetailNotice = (sawCarnivalItem ? detailHint : "只有基础战绩，尚未确认迷乱奇境活动身份。") + ImportHint
            };
            var tableField = metadata.Prop("event_game_custom_table");
            if (tableField.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ||
                (tableField.ValueKind == JsonValueKind.String && tableField.GetString() == ""))
            {
                if (root.Int("game_mode") is not (null or 19) || root.Int("lobby_type") is not (null or 12))
                    throw new InvalidDataException("这是其他模式的战绩，不属于迷乱奇境。");
                return basic;
            }
            if (tableField.ValueKind != JsonValueKind.String || wrapper.Text("error") is { Length: > 0 })
                throw new InvalidDataException("公开活动表与元数据状态不符。");
            string b64 = tableField.GetString()!;
            if (b64.Length > (ActivityTable.MaxBytes + 2) / 3 * 4)
                throw new InvalidDataException("公开活动表超过大小上限。");
            if (b64.AsSpan().IndexOfAny(" \t\r\n") >= 0) throw new InvalidDataException("活动表的 Base64 编码无效。");
            return ActivityTable.Complete(basic, file.RequiredInt("version"), metadata.RequiredInt("primary_event_id"), Convert.FromBase64String(b64));
        }
        catch (JsonException e) { throw new InvalidDataException("战绩 JSON 无法读取。", e); }
        catch (FormatException e) { throw new InvalidDataException("战绩中的编码或数值无效。", e); }
        catch (DecoderFallbackException e) { throw new InvalidDataException("活动表包含无效的 UTF-8 文本。", e); }
    }

    // 支持文件选择器交付的不可定位流；读取魔数后归还开头字节，不接管调用方的文件句柄。
    private sealed class PrefixStream(ReadOnlyMemory<byte> prefix, Stream tail) : Stream
    {
        private int _offset;
        public override int Read(Span<byte> target)
        {
            int n = Math.Min(prefix.Length-_offset, target.Length);
            if (n == 0) return tail.Read(target);
            prefix.Span.Slice(_offset,n).CopyTo(target); _offset += n; return n;
        }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset,count));
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

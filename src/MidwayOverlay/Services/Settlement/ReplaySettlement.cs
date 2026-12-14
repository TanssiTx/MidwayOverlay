using System.Buffers;
using System.Buffers.Binary;
using MidwayOverlay.Models;
using Snappier;

namespace MidwayOverlay.Services;

/// <summary>流式读取 Source 2 外层记录，只解包 557/558 和文件尾，不重建游戏实体。</summary>
internal static class ReplaySettlement
{
    internal sealed record Metadata(ulong MatchId, int Version, int EventId, byte[] Table);
    private sealed record MatchIdentity(ulong Id, MatchPlayer[] Players, int? Duration, DateTimeOffset? Started);

    // Header、FileInfo、普通 Packet 和定期 FullPacket 分开读；上限按单帧设置，而非限制整份录像。
    private const int MaxFrameBytes = 64 * 1024 * 1024;
    internal static MatchReport ReadDemo(Stream input, CancellationToken ct)
    {
        Span<byte> header = stackalloc byte[16];
        input.ReadExactly(header);
        if (!header[..8].SequenceEqual("PBDEMS2\0"u8)) throw new InvalidDataException("请选择已下载完整的 Source 2 .dem 录像。");
        uint footerOffset = BinaryPrimitives.ReadUInt32LittleEndian(header[8..]);
        long position = 16;
        Metadata? meta = null;
        MatchIdentity? match = null;
        ulong? footerId = null;
        int? build = null;
        byte[] skip = new byte[8192];
        int cmdFirst;
        while ((cmdFirst = input.ReadByte()) != -1)
        {
            ct.ThrowIfCancellationRequested();
            long frameStart = position;
            uint cmd = ReadVarint(input, cmdFirst, ref position);
            _ = ReadVarint(input, input.ReadByte(), ref position); // tick
            uint size = ReadVarint(input, input.ReadByte(), ref position);
            if (size > MaxFrameBytes) throw new InvalidDataException("录像单帧过大，未导入。");
            position += size;
            uint kind = cmd & ~64u;
            if (kind is not (1 or 2 or 7 or 8 or 13))
            {
                for (uint left = size; left > 0;)
                {
                    int n = (int)Math.Min(left, (uint)skip.Length);
                    input.ReadExactly(skip.AsSpan(0,n)); left -= (uint)n;
                }
                continue;
            }
            byte[] bytes = ArrayPool<byte>.Shared.Rent((int)size);
            byte[]? decoded = null;
            try
            {
                var compressed = bytes.AsSpan(0, (int)size);
                input.ReadExactly(compressed);
                ReadOnlySpan<byte> raw = compressed;
                if ((cmd & 64) != 0)
                {
                    int length = Snappy.GetUncompressedLength(compressed);
                    if ((uint)length > MaxFrameBytes) throw new InvalidDataException("录像帧解压后过大。");
                    decoded = ArrayPool<byte>.Shared.Rent(length);
                    int written = Snappy.Decompress(compressed, decoded.AsSpan(0, length));
                    raw = decoded.AsSpan(0, written);
                }
                if (kind == 1)
                {
                    var proto = new Proto(raw);
                    while (proto.Next()) if (proto.Is(13, 0)) build = ToInt(proto.Number);
                }
                else if (kind == 2)
                {
                    if (frameStart != footerOffset) throw new InvalidDataException("录像文件尾位置不符，可能尚未下载完整。");
                    var proto = new Proto(Bytes(Bytes(raw, 4), 4));
                    while (proto.Next()) if (proto.Is(1, 0)) footerId = proto.Number;
                }
                else
                {
                    var packet = kind == 13 ? Bytes(raw, 2) : raw;
                    ReadPacket(Bytes(packet, 3), ref meta, ref match);
                }
            }
            finally
            {
                if (decoded is not null) ArrayPool<byte>.Shared.Return(decoded);
                ArrayPool<byte>.Shared.Return(bytes);
            }
        }
        if (meta is null || match is null || !footerId.HasValue)
            throw new InvalidDataException("录像缺少活动赛后消息或文件尾。请确认迷乱奇境对局已经结束，且录像已完整下载。");
        if (meta.MatchId != match.Id || meta.MatchId != footerId)
            throw new InvalidDataException("录像结算、玩家明细和文件尾的比赛号不一致。");
        return ActivityTable.Complete(new MatchReport { MatchId = match.Id, Source = ReportSource.Replay,
            Players = match.Players, DurationSeconds = match.Duration, StartedAt = match.Started, ReplayBuild = build },
            meta.Version, meta.EventId, meta.Table);
    }

    internal static MatchReport ReadMeta(ReadOnlySpan<byte> raw)
    {
        var envelope = ReadMetadata(raw);
        if (envelope.Table.Length == 0) throw new InvalidDataException("赛后元数据未包含活动结算表。");
        return ActivityTable.Complete(new MatchReport { MatchId = envelope.MatchId, Source = ReportSource.Metadata },
            envelope.Version, envelope.EventId, envelope.Table);
    }

    internal static Metadata ReadMetadata(ReadOnlySpan<byte> raw)
    {
        var r = new Proto(raw);
        ulong id = 0; int version = 0, eventId = 0;
        byte[] table = [];
        while (r.Next())
        {
            if (r.Is(1,0)) version = ToInt(r.Number);
            else if (r.Is(2,0)) id = r.Number;
            else if (r.Is(3,2))
            {
                var m = new Proto(r.Data);
                while (m.Next())
                {
                    if (m.Is(5,2))
                    {
                        if (m.Data.Length > ActivityTable.MaxBytes) throw new InvalidDataException("活动结算表过大。");
                        table = m.Data.ToArray();
                    }
                    else if (m.Is(6,0)) eventId = ToInt(m.Number);
                }
            }
            // 外层字段 5 是独立的 private_metadata，完全跳过。
        }
        if (id == 0) throw new InvalidDataException("赛后元数据缺少有效比赛号。");
        return new(id, version, eventId, table);
    }

    private static MatchIdentity ReadMatchIdentity(ReadOnlySpan<byte> raw)
    {
        var r = new Proto(raw);
        List<MatchPlayer> players = [];
        HashSet<int> slots = [];
        ulong id = 0; int? duration = null; DateTimeOffset? start = null;
        while (r.Next())
        {
            if (r.Is(6,0)) id = r.Number;
            else if (r.Is(3,0)) duration = ToInt(r.Number);
            else if (r.Is(4,5)) start = DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadUInt32LittleEndian(r.Data));
            else if (r.Is(5,2))
            {
                var player = new Proto(r.Data);
                int? slot = null, hero = null, level = null;
                while (player.Next())
                {
                    if (player.Is(2,0)) slot = ToInt(player.Number);
                    else if (player.Is(3,0)) hero = ToInt(player.Number);
                    else if (player.Is(27,0)) level = ToInt(player.Number);
                }
                if (slot is null || !slots.Add(slot.Value)) throw new InvalidDataException("录像玩家槽位缺失或重复。");
                players.Add(new MatchPlayer { Slot = slot.Value, HeroId = hero ?? 0, Level = level });
            }
        }
        return new(id, players.ToArray(), duration, start);
    }

    private static void ReadPacket(ReadOnlySpan<byte> data, ref Metadata? meta, ref MatchIdentity? match)
    {
        var bits = new PacketBits(data);
        while (bits.Remaining >= 8)
        {
            uint type = bits.TypeId(), size = bits.Varint();
            if (size > (uint)(bits.Remaining / 8)) throw new InvalidDataException("录像内部消息被截断。");
            if (type is not (557 or 558 or 72)) { bits.Skip((int)size); continue; }
            byte[]? buffer = null;
            try
            {
                var body = bits.Payload((int)size, ref buffer);
                if (type == 72)
                {
                    var wrapper = new Proto(body);
                    type = 0;
                    while (wrapper.Next())
                    {
                        if (wrapper.Is(1,0)) type = (uint)wrapper.Number;
                        else if (wrapper.Is(2,2)) body = wrapper.Data;
                    }
                }
                if (type == 557)
                {
                    var candidate = ReadMetadata(body);
                    if (candidate.Table.Length != 0) meta = candidate;
                }
                else if (type == 558) match = ReadMatchIdentity(body);
            }
            finally { if (buffer is not null) ArrayPool<byte>.Shared.Return(buffer); }
        }
    }

    private static int ToInt(ulong value) => value <= int.MaxValue ? (int)value : throw new InvalidDataException("录像整数字段超出范围。");
    private static uint ReadVarint(Stream stream, int first, ref long pos)
    {
        uint value = 0; int next = first;
        for (int shift = 0; shift <= 28; shift += 7)
        {
            if (next < 0 || (shift == 28 && next > 15)) break;
            pos++;
            value |= (uint)(next & 127) << shift;
            if (next < 128) return value;
            next = stream.ReadByte();
        }
        throw new InvalidDataException("录像记录头无效或被截断。");
    }

    private static ReadOnlySpan<byte> Bytes(ReadOnlySpan<byte> source, int field)
    {
        var r = new Proto(source);
        while (r.Next()) if (r.Is(field,2)) return r.Data;
        return [];
    }

    // 只遍历需要的 protobuf 字段。未知字段按 wire type 跳过，不物化聊天、账号或私有元数据。
    private ref struct Proto(ReadOnlySpan<byte> source)
    {
        private ReadOnlySpan<byte> _rest = source;
        private int _tag;
        public ulong Number { get; private set; }
        public ReadOnlySpan<byte> Data { get; private set; }
        public bool Is(int field, int type) => _tag == (field << 3 | type);
        public bool Next()
        {
            if (_rest.IsEmpty) return false;
            _tag = ToInt(Var());
            if (_tag >> 3 == 0) throw new InvalidDataException("录像 protobuf 标签无效。");
            Number = 0; Data = default;
            if ((_tag & 7) == 0) Number = Var();
            else
            {
                int n = (_tag & 7) switch { 1 => 8, 2 => ToInt(Var()), 5 => 4, _ => throw new InvalidDataException("录像 protobuf 字段类型无效。") };
                if (n > _rest.Length) throw new InvalidDataException("录像 protobuf 字段被截断。");
                Data = _rest[..n]; _rest = _rest[n..];
            }
            return true;
        }
        private ulong Var()
        {
            ulong value = 0;
            for (int shift = 0; shift <= 63 && !_rest.IsEmpty; shift += 7)
            {
                byte b = _rest[0]; _rest = _rest[1..];
                if (shift == 63 && b > 1) break;
                value |= (ulong)(b & 127) << shift;
                if (b < 128) return value;
            }
            throw new InvalidDataException("录像 protobuf 整数无效。");
        }
    }

    private ref struct PacketBits(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private int _bit;
        public int Remaining => _data.Length * 8 - _bit;
        private uint Read(int n)
        {
            if (n > Remaining) throw new InvalidDataException("录像位流被截断。");
            uint value = 0;
            for (int written = 0; written < n;)
            {
                int offset = _bit & 7, step = Math.Min(8 - offset, n - written);
                value |= (uint)((_data[_bit >> 3] >> offset) & ((1 << step) - 1)) << written;
                written += step; _bit += step;
            }
            return value;
        }
        public uint TypeId()
        {
            uint p = Read(6);
            return (p & 15) | ((p >> 4) switch { 1 => Read(4), 2 => Read(8), 3 => Read(28), _ => 0u }) << 4;
        }
        public uint Varint()
        {
            uint value = 0;
            for (int shift = 0; shift <= 28; shift += 7)
            {
                uint b = Read(8);
                if (shift == 28 && b > 15) break;
                value |= (b & 127) << shift;
                if (b < 128) return value;
            }
            throw new InvalidDataException("录像内部消息长度无效。");
        }
        public void Skip(int n) => _bit += n * 8;
        public ReadOnlySpan<byte> Payload(int n, ref byte[]? rent)
        {
            int from = _bit >> 3, shift = _bit & 7;
            Skip(n);
            if (shift == 0) return _data.Slice(from, n);
            rent = ArrayPool<byte>.Shared.Rent(n);
            for (int j = 0; j < n; j++)
                rent[j] = (byte)((_data[from+j] >> shift) | (_data[from+j+1] << (8-shift)));
            return rent.AsSpan(0,n);
        }
    }
}

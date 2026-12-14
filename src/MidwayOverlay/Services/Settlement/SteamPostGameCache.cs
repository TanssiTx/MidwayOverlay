using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

/// <summary>只读取 Steam HTTP 缓存中 Valve 录像服务器的活动元数据响应。</summary>
internal static class SteamPostGameCache
{
    private const int MaxHeader = 32 * 1024, MaxBody = 8 * 1024 * 1024;

    internal sealed record CachedMetadataSlice(
        ulong MatchId,
        uint Cluster,
        uint ReplaySalt,
        long BodyOffset,
        int BodyLength,
        bool IsZstd);

    internal sealed class SlicedReadStream : Stream
    {
        private readonly Stream _inner;
        private long _remaining;

        internal SlicedReadStream(Stream inner, long offset, long length)
        {
            _inner = inner;
            _inner.Position = offset;
            _remaining = length;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (_remaining <= 0 || buffer.IsEmpty) return 0;
            int toRead = (int)Math.Min(_remaining, buffer.Length);
            int read = _inner.Read(buffer[..toRead]);
            _remaining -= read;
            return read;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_remaining <= 0 || buffer.IsEmpty) return 0;
            int toRead = (int)Math.Min(_remaining, buffer.Length);
            int read = await _inner.ReadAsync(buffer[..toRead], cancellationToken).ConfigureAwait(false);
            _remaining -= read;
            return read;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    internal static MatchReport? Read(string path, CancellationToken ct)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var slice = TryInspect(file, filterMatchId: null, throwOnIncomplete: true);
        if (slice is null) return null;
        ct.ThrowIfCancellationRequested();
        using var body = new SlicedReadStream(file, slice.BodyOffset, slice.BodyLength);
        return MatchSettlementSource.ReadCachedMetadata(body, slice.IsZstd, slice.MatchId, ct);
    }

    internal static CachedMetadataSlice? TryInspect(FileStream file, ulong? filterMatchId = null, bool throwOnIncomplete = true)
    {
        if (file.Length < 32 || file.Length > MaxHeader + MaxBody) return null;
        file.Position = 0;
        Span<byte> prefix = stackalloc byte[256];
        var first = prefix[..file.ReadAtLeast(prefix, prefix.Length, throwOnEndOfStream: false)];
        if (first.Length < 24 || BinaryPrimitives.ReadInt32LittleEndian(first) != 2) return null;
        ReadOnlySpan<byte> names = first[20..];
        var host = TakeString(ref names);
        if (!host.StartsWith("replay"u8)) return null;
        int dot = host.IndexOf((byte)'.');
        if (dot <= 6 || !uint.TryParse(host[6..dot], NumberStyles.None, CultureInfo.InvariantCulture, out uint cluster) || cluster == 0 ||
            !(host[dot..].SequenceEqual(".dota2.com.cn"u8) || host[dot..].SequenceEqual(".valve.net"u8) ||
              host[dot..].SequenceEqual(".wmsj.cn"u8))) return null;
        var resource = TakeString(ref names);
        if (!resource.StartsWith("/570/"u8)) return null;
        resource = resource[5..];
        int split = resource.IndexOf((byte)'_'), ext = resource.IndexOf((byte)'.');
        if (split < 1 || ext <= split + 1 ||
            !(resource[ext..].SequenceEqual(".meta.bz2"u8) || resource[ext..].SequenceEqual(".meta.zst"u8)) ||
            !ulong.TryParse(resource[..split], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id == 0 ||
            !uint.TryParse(resource[(split + 1)..ext], NumberStyles.None, CultureInfo.InvariantCulture, out uint salt) || salt == 0) return null;
        if (filterMatchId.HasValue && id != filterMatchId.Value) return null;

        // v2 的主机、路径和键值对都以 NUL 结尾；正文位置由头字段决定，不能使用样本的固定偏移。
        try
        {
            var header = new byte[(int)Math.Min(file.Length, MaxHeader)];
            file.Position = 0;
            file.ReadExactly(header);
            ReadOnlySpan<byte> fields = header.AsSpan(first.Length - names.Length);
            ReadHeaders(ref fields, false);
            int requestBody = TakeInt(ref fields);
            if (requestBody != 0 || TakeInt(ref fields) != 200) return null;
            int declared = ReadHeaders(ref fields, true);
            int size = TakeInt(ref fields);
            long offset = header.Length - fields.Length;
            if (size <= 3 || size > MaxBody || (declared >= 0 && size != declared) || file.Length != offset + size)
                throw new InvalidDataException($"比赛 {id} 的缓存正文尚不完整。");
            file.Position = offset;
            Span<byte> magic = stackalloc byte[4];
            file.ReadExactly(magic);
            bool zstd = magic.SequenceEqual((ReadOnlySpan<byte>)[0x28, 0xb5, 0x2f, 0xfd]);
            if (!zstd && !magic.StartsWith("BZh"u8)) throw new InvalidDataException($"比赛 {id} 的缓存压缩格式未识别。");
            return new CachedMetadataSlice(id, cluster, salt, offset, size, zstd);
        }
        catch (InvalidDataException) when (!throwOnIncomplete)
        {
            return null;
        }
    }

    internal static IEnumerable<(string FilePath, CachedMetadataSlice Slice)> FindCandidates(string? cacheRoot, ulong matchId)
    {
        if (string.IsNullOrWhiteSpace(cacheRoot) || !Directory.Exists(cacheRoot)) yield break;
        IEnumerable<string> buckets;
        try { buckets = Directory.EnumerateDirectories(cacheRoot).ToArray(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { yield break; }

        foreach (string dir in buckets)
        {
            string? bucketName = Path.GetFileName(dir);
            if (!IsBucket(bucketName)) continue;
            try
            {
                if (File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint)) continue;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }

            string[] files;
            try { files = Directory.EnumerateFiles(dir).ToArray(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }

            foreach (string path in files)
            {
                CachedMetadataSlice? slice = null;
                try
                {
                    if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) continue;
                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    slice = TryInspect(fs, filterMatchId: matchId, throwOnIncomplete: false);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    continue;
                }
                if (slice is not null) yield return (path, slice);
            }
        }
    }

    internal static bool IsBucket(string? name) =>
        name is { Length: 2 } && char.IsAsciiHexDigit(name[0]) && char.IsAsciiHexDigit(name[1]);

    private static int ReadHeaders(ref ReadOnlySpan<byte> fields, bool response)
    {
        int count = TakeInt(ref fields), length = -1;
        if (count is < 0 or > 256) throw new InvalidDataException("Steam 缓存响应头无效。");
        for (int i = 0; i < count; i++)
        {
            var key = TakeString(ref fields);
            var value = TakeString(ref fields);
            if (key.IsEmpty) throw new InvalidDataException("Steam 缓存响应头不完整。");
            if (response && Ascii.EqualsIgnoreCase(key, "Content-Length"u8) &&
                !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out length))
                throw new InvalidDataException("Steam 缓存正文长度无效。");
        }
        return length;
    }

    private static ReadOnlySpan<byte> TakeString(ref ReadOnlySpan<byte> fields)
    {
        int end = fields.IndexOf((byte)0);
        if (end < 0) { fields = []; return []; }
        var value = fields[..end]; fields = fields[(end + 1)..]; return value;
    }

    private static int TakeInt(ref ReadOnlySpan<byte> fields)
    {
        if (fields.Length < 4) throw new InvalidDataException("Steam 缓存头不完整。");
        int value = BinaryPrimitives.ReadInt32LittleEndian(fields);
        fields = fields[4..];
        return value;
    }
}

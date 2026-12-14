using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

internal static class CaptureFiles
{
    internal static void Write<T>(string path, T value, JsonTypeInfo<T> type) =>
        Atomic(path, JsonSerializer.SerializeToUtf8Bytes(value, type));

    internal static void Atomic(string path, ReadOnlySpan<byte> bytes)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var f = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { f.Write(bytes); f.Flush(true); }
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    internal static T Read<T>(string path, JsonTypeInfo<T> type)
    {
        using var f = File.OpenRead(path);
        return JsonSerializer.Deserialize(f, type) ?? throw new InvalidDataException("采集文件内容为空。");
    }

    internal static CaptureSettings Settings(string app, string root)
    {
        string path = Path.Combine(app, "live-capture.json");
        var settings = File.Exists(path) ? Read(path, OverlayJsonContext.Default.CaptureSettings) : new CaptureSettings();
        if (settings.RequestTimeoutSeconds is < 1 or > 180 || settings.RetrySeconds is < 1 or > 600 ||
            settings.ObservationMinutes is < 1 or > 1440 || settings.MaxAttempts is < 1 or > 240)
            throw new CaptureConfigurationException("live-capture.json 中的超时、间隔或重试预算超出范围。");
        if (settings.InputDirectory is { Length: > 0 } dir &&
            (!Path.IsPathFullyQualified(dir) || IsInside(dir, root)))
            throw new CaptureConfigurationException("输入目录必须是独立的绝对路径，不能使用工具箱的采集归档目录。");
        if (!File.Exists(path)) Write(path, settings, OverlayJsonContext.Default.CaptureSettings);
        return settings;
    }

    private static bool IsInside(string path, string dir)
    {
        string rel = Path.GetRelativePath(dir, Path.GetFullPath(path));
        return !Path.IsPathRooted(rel) && rel != ".." && !rel.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    internal static IEnumerable<string> Candidates(string directory, ulong id)
    {
        if (!Directory.Exists(directory)) return [];
        string key = id.ToString(CultureInfo.InvariantCulture);
        return Directory.EnumerateFiles(directory, key + "*", SearchOption.TopDirectoryOnly).Where(path =>
        {
            string name = Path.GetFileName(path).ToLowerInvariant();
            int dot = name.IndexOf('.');
            if (dot < key.Length || name[dot..] is not (".dem" or ".meta" or ".meta.bz2" or ".meta.zst" or ".dem.bz2" or ".dem.zst")) return false;
            return name[..dot] == key || (name[key.Length] == '_' &&
                uint.TryParse(name.AsSpan(key.Length + 1, dot - key.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture, out _));
        }).OrderBy(p => Path.GetFileName(p).Contains(".dem", StringComparison.OrdinalIgnoreCase)).ThenBy(p => p, StringComparer.Ordinal);
    }

    internal static byte[] Frame(JsonElement root, DateTimeOffset utc)
    {
        var buf = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buf);
        writer.WriteStartObject();
        writer.WriteString("receivedUtc", utc);
        writer.WritePropertyName("payload");
        WriteSanitized(writer, root);
        writer.WriteEndObject();
        writer.Flush();
        return buf.WrittenSpan.ToArray();
    }

    // 保留原始树（包括 previously/added 和未知字段），认证块、账号与玩家昵称不属于赛后证据。
    private static void WriteSanitized(Utf8JsonWriter writer, JsonElement e, bool insidePlayer = false)
    {
        if (e.ValueKind == JsonValueKind.Object)
        {
            writer.WriteStartObject();
            foreach (var p in e.EnumerateObject())
            {
                string key = p.Name.ToLowerInvariant();
                if (key is "auth" or "token" or "password" or "access_token" or "refresh_token"
                    or "steamid" or "accountid" or "account_id" or "personaname" or "name_personaname") continue;
                if (insidePlayer && key == "name") continue;
                writer.WritePropertyName(p.Name);
                WriteSanitized(writer, p.Value, insidePlayer || key == "player");
            }
            writer.WriteEndObject();
        }
        else if (e.ValueKind == JsonValueKind.Array)
        {
            writer.WriteStartArray();
            foreach (var child in e.EnumerateArray()) WriteSanitized(writer, child, insidePlayer);
            writer.WriteEndArray();
        }
        else e.WriteTo(writer);
    }

    internal static void AppendLine(string path, ReadOnlySpan<byte> json, int rotateAt = 0)
    {
        if (rotateAt > 0 && new FileInfo(path) is { Exists: true } f && f.Length + json.Length + 1 > rotateAt)
            File.Move(path, path + ".previous", true);
        using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
        stream.Write(json); stream.WriteByte(10);
    }

    // 回执先于原件重命名落盘。若在登记 run.json 前退出，下次可从同一工作副本继续，不需重下。
    internal static async Task<CaptureInput> ReceiveAsync(string dir, Stream input, string source, string origin,
        long? expectedBytes, long limit, bool? assisted, Action? verifyStable, CancellationToken ct)
    {
        if (expectedBytes > limit) throw new InvalidDataException("候选文件超过大小上限。");
        var part = Path.Combine(dir, "input.part");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long size = 0;
        byte[] block = ArrayPool<byte>.Shared.Rent(65536);
        try
        {
            await using var f = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 65536, true);
            for (int n; (n = await input.ReadAsync(block.AsMemory(0,65536), ct).ConfigureAwait(false)) != 0;)
            {
                size += n;
                if (size > limit) throw new InvalidDataException("候选文件超过大小上限。");
                hash.AppendData(block, 0, n);
                await f.WriteAsync(block.AsMemory(0,n), ct).ConfigureAwait(false);
            }
            if (size == 0 || (expectedBytes.HasValue && size != expectedBytes))
                throw new InvalidDataException("原件为空或长度与传输声明不符。");
            verifyStable?.Invoke();
            f.Flush(true);
        }
        finally { ArrayPool<byte>.Shared.Return(block); }
        var sha = Convert.ToHexString(hash.GetHashAndReset());
        var raw = new CaptureInput(sha + ".raw", source, origin, size, sha, DateTimeOffset.UtcNow, assisted);
        Write(Path.Combine(dir, "incoming.json"), raw, OverlayJsonContext.Default.CaptureInput);
        FinishReceipt(dir, raw);
        return raw;
    }

    internal static void FinishReceipt(string dir, CaptureInput raw)
    {
        if (string.IsNullOrEmpty(raw.Sha256) || raw.Sha256.Length != 64 || !raw.Sha256.All(char.IsAsciiHexDigit) ||
            raw.File != raw.Sha256 + ".raw")
            throw new InvalidDataException("采集原件回执无效。");
        var dest = Path.Combine(dir, raw.File);
        string part = Path.Combine(dir,"input.part");
        if (!File.Exists(dest))
        {
            if (!File.Exists(part)) throw new InvalidDataException("采集原件暂存文件缺失。");
            File.Move(part, dest);
        }
        else if (File.Exists(part)) File.Delete(part);
        if (new FileInfo(dest).Length != raw.Bytes) throw new InvalidDataException("已保存原件的长度与回执不符。");
        Write(dest + ".json", raw, OverlayJsonContext.Default.CaptureInput);
    }
}

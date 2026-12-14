using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

internal sealed record GithubAsset(string? Name, string? Digest, long Size);
internal sealed record GithubRelease([property: JsonPropertyName("tag_name")] string? Tag, string? Body, bool Draft, bool Prerelease, GithubAsset[]? Assets);
internal sealed record ReleaseOffer(string Tag, string Notes, string Digest, long Bytes)
{
    internal const string Repo = "TanssiTx/MidwayOverlay";
    internal const string Exe = "MidwayOverlay.exe", Notices = "MidwayOverlay-notices.zip";
    internal const long MaxBytes = 256L * 1024 * 1024;
    internal static string AssetName(string tag) => $"MidwayOverlay-{tag}-win-x64.zip";
    internal static Version? Number(string? tag)
    {
        if (tag is not { Length: >= 13 } || tag[0] != 'v' || tag[11] != '.' ||
            !DateOnly.TryParseExact(tag.AsSpan(1,10), "yyyy.MM.dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ||
            !int.TryParse(tag.AsSpan(12), NumberStyles.None, CultureInfo.InvariantCulture, out int n) ||
            n > 65534 || tag[12..] != n.ToString(CultureInfo.InvariantCulture)) return null;
        return new Version(day.Year, day.Month, day.Day, n);
    }
}

internal sealed record ReleaseIdentity(string Tag, string Notes, bool Portable = true)
{
    internal static readonly ReleaseIdentity Current = Read();
    internal bool CanUpdate => Portable && ReleaseOffer.Number(Tag) is not null;

    private static ReleaseIdentity Read()
    {
#if DEBUG
        return new("开发版", "Debug 调试程序不参与自动更新。", false);
#else
        using var stream = typeof(ReleaseIdentity).Assembly.GetManifestResourceStream("Release:Notes")
            ?? throw new InvalidDataException("正式版缺少内嵌版本日志。请重新发布。");
        var release = ReadMetadata(stream);
#if MIDWAY_PUBLISH
        return release;
#else
        // 普通 build 的启动程序依赖同目录的 DLL，不能单独复制到临时目录运行更新助手。
        return release with { Portable = false };
#endif
#endif
    }

    internal static ReleaseIdentity ReadMetadata(Stream stream)
    {
        using var reader = new StreamReader(stream, new System.Text.UTF8Encoding(false, true));
        var tag = reader.ReadLine();
        string notes = reader.ReadToEnd().Replace("\r\n", "\n");
        if (ReleaseOffer.Number(tag) is null || string.IsNullOrWhiteSpace(notes) || notes.Length > 24000)
            throw new InvalidDataException("内嵌版本号或更新日志无效。");
        return new(tag!, notes);
    }

    internal static bool MatchesPublish(string metadataFile)
    {
        using var stream = File.OpenRead(metadataFile);
        var expected = ReadMetadata(stream);
        var file = System.Diagnostics.FileVersionInfo.GetVersionInfo(Environment.ProcessPath!);
        var version = new Version(file.FileMajorPart, file.FileMinorPart, file.FileBuildPart, file.FilePrivatePart);
        return Current.CanUpdate && Current == expected && ReleaseOffer.Number(expected.Tag) == version;
    }
}

internal sealed class GithubUpdates(HttpClient http) : Contracts.IReleaseSource
{
    public async Task<(ReleaseOffer? Offer, string Status)> CheckAsync(string current, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{ReleaseOffer.Repo}/releases/latest");
        req.Headers.UserAgent.ParseAdd("MidwayOverlay-Updater/1.0");
        using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (resp.StatusCode == HttpStatusCode.NotFound) return (null, "暂未找到公开的正式版本。");
        if ((int)resp.StatusCode is 403 or 429) return (null, "GitHub 暂时限制了请求，请稍后重试。");
        resp.EnsureSuccessStatusCode();
        using var buffer = new MemoryStream();
        await CopyLimited(await resp.Content.ReadAsStreamAsync(ct), buffer, 1024 * 1024, ct);
        buffer.Position = 0;
        var r = JsonSerializer.Deserialize(buffer, OverlayJsonContext.Default.GithubRelease);
        if (r is null || r.Draft || r.Prerelease) return (null, "暂未找到公开的正式版本。");
        var next = ReleaseOffer.Number(r.Tag) ?? throw new InvalidDataException("发行版本号格式不正确。");
        if (ReleaseOffer.Number(current) is { } installed && next <= installed) return (null, "已是最新版本。");
        var assets = r.Assets?.Where(a => a.Name == ReleaseOffer.AssetName(r.Tag!)).ToArray();
        if (assets is not [var asset] || asset.Size is <= 0 or > ReleaseOffer.MaxBytes ||
            asset.Digest is not { Length: 71 } digest || !digest.StartsWith("sha256:", StringComparison.Ordinal) ||
            !digest.AsSpan(7).ToString().All(Uri.IsHexDigit) || string.IsNullOrWhiteSpace(r.Body) || r.Body.Length > 24000)
            throw new InvalidDataException("发行包、校验信息或更新日志不完整。");
        return (new(r.Tag!, r.Body, digest[7..], asset.Size), $"有新版本 {r.Tag}");
    }

    public async Task DownloadAsync(ReleaseOffer release, string stage, CancellationToken ct)
    {
        string zip = Path.Combine(stage, "download.zip");
        Uri uri = new($"https://github.com/{ReleaseOffer.Repo}/releases/download/{release.Tag}/{ReleaseOffer.AssetName(release.Tag)}");
        for (int i = 0; i < 4; i++)
        {
            using var resp = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
            if ((int)resp.StatusCode is >= 300 and < 400 && resp.Headers.Location is { } redirect)
            {
                uri = new Uri(uri, redirect);
                if (uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                    uri.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                    throw new InvalidDataException("下载地址不属于 GitHub 发行服务。");
                continue;
            }
            resp.EnsureSuccessStatusCode();
            using (var output = new FileStream(zip, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                await CopyLimited(await resp.Content.ReadAsStreamAsync(ct), output, release.Bytes, ct);
                output.Position = 0;
                if (output.Length != release.Bytes || !Convert.ToHexString(await SHA256.HashDataAsync(output, ct)).Equals(release.Digest, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("下载校验失败，旧版未改动。");
                output.Position = 0;
                using var archive = new ZipArchive(output, ZipArchiveMode.Read);
                if (archive.Entries.Count != 2 || archive.GetEntry(ReleaseOffer.Exe) is null || archive.GetEntry(ReleaseOffer.Notices) is null)
                    throw new InvalidDataException("下载的文件与正式版清单不符。");
                foreach (var e in archive.Entries)
                {
                    if (e.Length is <= 0 or > ReleaseOffer.MaxBytes) throw new InvalidDataException("发行文件大小异常。");
                    using var dest = new FileStream(Path.Combine(stage, e.FullName), FileMode.CreateNew);
                    await using var input = e.Open();
                    await CopyLimited(input, dest, e.Length, ct);
                    if (dest.Length != e.Length) throw new InvalidDataException("发行文件不完整。");
                }
            }
            File.Delete(zip);
            return;
        }
        throw new InvalidDataException("下载重定向次数过多。");
    }

    private static async Task CopyLimited(Stream input, Stream output, long limit, CancellationToken ct)
    {
        byte[] buf = new byte[81920];
        long total = 0;
        int n;
        while ((n = await input.ReadAsync(buf, ct)) != 0)
        {
            if ((total += n) > limit) throw new InvalidDataException("网络响应超过预期大小。");
            await output.WriteAsync(buf.AsMemory(0,n), ct);
        }
    }
}

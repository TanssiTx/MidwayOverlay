using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

internal sealed record GuideSyncResult(
    bool HasPendingRestart,
    string Status,
    string? PendingBuildId = null,
    string? PendingRevision = null,
    OverlayDataPack? DownloadedPack = null);

internal sealed partial class GuideDataSyncService
{
    private const long MaxManifestBytes = 64L * 1024;
    private const long MaxBundleBytes = 16L * 1024 * 1024;

    private readonly HttpClient _http;
    private readonly GuideDataStore _store;
    private readonly Uri _siteBase;
    private string? _lastEtag;

    internal GuideDataSyncService(HttpClient http, GuideDataStore store, Uri? siteBase = null)
    {
        _http = http;
        _store = store;
        _siteBase = siteBase ?? ServiceEndpoints.Current.Guide;
        ValidateSiteBase(_siteBase);
    }

    internal async Task<GuideSyncResult> CheckAndStageAsync(OverlayDataPack activePack, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var req = new HttpRequestMessage(HttpMethod.Get, new Uri(_siteBase, "data/latest.json"));
        req.Headers.UserAgent.ParseAdd("MidwayOverlay-GuideSync/2.0");
        if (!string.IsNullOrWhiteSpace(_lastEtag))
            req.Headers.TryAddWithoutValidation("If-None-Match", _lastEtag);

        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (resp.StatusCode == HttpStatusCode.NotModified)
            return new(false, $"图鉴资料已是最新（Build {activePack.SourceBuildId}）。");
        if (resp.StatusCode == HttpStatusCode.NotFound)
            return new(false, "线上尚未发布独立资料清单。");
        resp.EnsureSuccessStatusCode();

        byte[] manifestBytes = await ReadLimitedAsync(resp.Content, MaxManifestBytes, ct).ConfigureAwait(false);
        var manifest = JsonSerializer.Deserialize(manifestBytes, OverlayJsonContext.Default.GuideLatestManifest)
            ?? throw new InvalidDataException("资料清单内容为空。");

        if (!Hex24().IsMatch(manifest.DataRevision) || !Hex64().IsMatch(manifest.Sha256) ||
            manifest.Bytes is <= 0 or > MaxBundleBytes || !SafeBundlePath().IsMatch(manifest.BundlePath))
            throw new InvalidDataException("线上资料清单字段无效。");

        if (manifest.SchemaVersion != OverlayDataPack.CurrentSchemaVersion)
        {
            return new(false, manifest.SchemaVersion > OverlayDataPack.CurrentSchemaVersion
                ? "线上图鉴数据结构已升级，请检查客户端新版本以获取最新资料。"
                : $"图鉴资料已是最新（Build {activePack.SourceBuildId}）。");
        }

        if (string.Equals(manifest.DataRevision, activePack.DataRevision, StringComparison.OrdinalIgnoreCase))
        {
            _lastEtag = resp.Headers.ETag?.ToString();
            return new(false, $"图鉴资料已是最新（Build {activePack.SourceBuildId}）。");
        }

        using var bundleReq = new HttpRequestMessage(HttpMethod.Get, new Uri(_siteBase, manifest.BundlePath));
        bundleReq.Headers.UserAgent.ParseAdd("MidwayOverlay-GuideSync/2.0");
        using var bundleResp = await _http.SendAsync(bundleReq, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        bundleResp.EnsureSuccessStatusCode();

        byte[] gzBytes = await ReadLimitedAsync(bundleResp.Content, manifest.Bytes, ct).ConfigureAwait(false);
        if (gzBytes.Length != manifest.Bytes)
            throw new InvalidDataException("下载的资料包大小与清单不符。");

        string actualSha = Convert.ToHexString(SHA256.HashData(gzBytes));
        if (!actualSha.Equals(manifest.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("下载的资料包 SHA-256 校验失败，已忽略。");

        OverlayDataPack downloaded;
        using (var ms = new MemoryStream(gzBytes, writable: false))
        using (var gzip = new GZipStream(ms, CompressionMode.Decompress))
        {
            downloaded = JsonSerializer.Deserialize(gzip, OverlayJsonContext.Default.OverlayDataPack)
                ?? throw new InvalidDataException("资料包反序列化为空。");
        }

        if (downloaded.DataRevision != manifest.DataRevision ||
            downloaded.SourceBuildId != manifest.ClientBuildId ||
            !GuidePackIntegrity.Verify(downloaded))
            throw new InvalidDataException("下载的资料包未通过完整性校验。");

        ct.ThrowIfCancellationRequested();
        _store.StageVerifiedBundle(manifest, gzBytes, downloaded);
        _lastEtag = resp.Headers.ETag?.ToString();
        return new(
            true,
            $"已下载最新图鉴资料（Build {downloaded.SourceBuildId} · {downloaded.DataRevision[..8]}），重启后生效。",
            downloaded.SourceBuildId,
            downloaded.DataRevision,
            downloaded);
    }

    private static async Task<byte[]> ReadLimitedAsync(HttpContent content, long maxBytes, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        await using var stream = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        byte[] buf = new byte[65536];
        long total = 0;
        int n;
        while ((n = await stream.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
        {
            if ((total += n) > maxBytes)
                throw new InvalidDataException("网络响应超过预期大小。");
            ms.Write(buf, 0, n);
        }
        return ms.ToArray();
    }

    private static void ValidateSiteBase(Uri uri)
    {
        bool validScheme = (uri.IsLoopback && uri.Scheme == "http") ||
                           (uri.Scheme == "https" && !string.IsNullOrWhiteSpace(uri.Host));
        if (validScheme && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0)
            return;
        throw new InvalidDataException("资料同步地址必须使用 HTTPS（或本机 HTTP 回环地址），且不得包含凭据或查询参数。");
    }

    [GeneratedRegex(@"^[a-f0-9]{24}$", RegexOptions.CultureInvariant)]
    private static partial Regex Hex24();

    [GeneratedRegex(@"^[a-f0-9]{64}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Hex64();

    [GeneratedRegex(@"^data/guide-bundle\.[a-f0-9]{24}\.json\.gz$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeBundlePath();
}

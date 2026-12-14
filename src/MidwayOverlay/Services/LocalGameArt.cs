using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

internal sealed record ArtEntry(string Key, string Path, int Width, int Height, string File, bool Vector, string WebHash = "");
internal sealed record ArtSnapshot(string Directory, string GameBuild, int Available);

internal sealed partial class LocalGameArt
{
    private const long MaxRemoteAssetBytes = 2L * 1024 * 1024;

    private readonly string root, revision;
    internal string CatalogBuild { get; }
    internal Dictionary<string, ArtEntry> Entries { get; } = new(StringComparer.Ordinal);
    internal ArtSnapshot? Active { get; private set; }

    internal LocalGameArt(string root, string catalogBuild, IReadOnlyDictionary<string, AssetSourceEntry> manifest)
    {
        this.root = Path.GetFullPath(root.Length == 0 ? "." : root);
        CatalogBuild = catalogBuild ?? "";
        if (!ulong.TryParse(CatalogBuild, out _)) throw new InvalidDataException("素材清单没有游戏版本。");
        var fingerprint = new StringBuilder(CatalogBuild).Append('\n');
        var transformed = new Dictionary<(string, int, int, string), string>();
        foreach (var (key, item) in manifest.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(key)
                || !SafePath().IsMatch(item.VpkPath) || item.VpkPath.Contains("..", StringComparison.Ordinal)
                || item.Width is < 1 or > 2048 || item.Height is < 1 or > 2048
                || item.Format is not ("webp" or "svg")
                || (item.WebHash.Length > 0 && !Hex24().IsMatch(item.WebHash)))
                throw new InvalidDataException($"素材清单有无效条目：{key}");

            bool vector = item.Format == "svg" || item.VpkPath.EndsWith(".vsvg_c", StringComparison.Ordinal);
            var dedupeKey = (item.VpkPath, item.Width, item.Height, item.WebHash);
            if (!transformed.TryGetValue(dedupeKey, out var filename))
                transformed[dedupeKey] = filename = $"{transformed.Count:D4}.webp";
            Entries.Add(key, new(key, item.VpkPath, vector ? Math.Max(48, item.Width * 2) : item.Width,
                vector ? Math.Max(48, item.Height * 2) : item.Height, filename, vector, item.WebHash));
            fingerprint.Append(key).Append('\t').Append(item.VpkPath).Append('\t').Append(item.Width).Append('\t')
                .Append(item.Height).Append('\t').Append(item.Format).Append('\t').Append(item.WebHash).Append('\n');
        }
        if (Entries.Count == 0) throw new InvalidDataException("素材清单为空。");
        revision = "v2-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fingerprint.ToString())))[..16];
    }

    internal LocalGameArt(string root, byte[] manifest)
    {
        this.root = Path.GetFullPath(root.Length == 0 ? "." : root);
        revision = "v2-" + Convert.ToHexString(SHA256.HashData(manifest))[..16];
        using var r = new StringReader(Encoding.UTF8.GetString(manifest));
        CatalogBuild = r.ReadLine() ?? "";
        if (!ulong.TryParse(CatalogBuild, out _)) throw new InvalidDataException("素材清单没有游戏版本。");
        var transformed = new Dictionary<(string, int, int), string>();
        while (r.ReadLine() is { Length: > 0 } line)
        {
            var f = line.Split('\t');
            if ((f.Length != 4 && f.Length != 5) || !SafePath().IsMatch(f[1]) || f[1].Contains("..", StringComparison.Ordinal) ||
                !int.TryParse(f[2], out int w) || !int.TryParse(f[3], out int h) || w is < 1 or > 2048 || h is < 1 or > 2048)
                throw new InvalidDataException("素材清单有无效条目。");
            string webHash = f.Length == 5 ? f[4] : "";
            bool vector = f[1].EndsWith(".vsvg_c", StringComparison.Ordinal);
            if (!transformed.TryGetValue((f[1], w, h), out var filename))
                transformed[(f[1], w, h)] = filename = $"{transformed.Count:D4}.webp";
            Entries.Add(f[0], new(f[0], f[1], vector ? Math.Max(48, w * 2) : w, vector ? Math.Max(48, h * 2) : h, filename, vector, webHash));
        }
        if (Entries.Count == 0) throw new InvalidDataException("素材清单为空。");
    }

    [GeneratedRegex(@"^(panorama/images|materials/overviews)/[a-z0-9_. /-]+\.(vtex_c|vsvg_c)$", RegexOptions.CultureInvariant)]
    private static partial Regex SafePath();
    [GeneratedRegex(@"^[a-f0-9]{24}$", RegexOptions.CultureInvariant)]
    private static partial Regex Hex24();
    [GeneratedRegex("\"buildid\"\\s+\"([0-9]+)\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SteamBuild();

    internal string? FindInstall(string? steamRoot = null)
    {
        var saved = Path.Combine(root, "install.txt");
        if (File.Exists(saved) && File.ReadAllText(saved) is { Length: > 0 } d && IsInstall(d)) return d;
        return (steamRoot ?? GsiConfigInstaller.FindSteamRoot()) is { } steam && GsiConfigInstaller.FindDotaDirectory(steam, requireArt: true) is { } game
            ? Path.GetFullPath(Path.Combine(game, "..", "..")) : null;
    }

    internal static bool IsInstall(string path) => File.Exists(Path.Combine(path, "game", "dota", "pak01_dir.vpk"));

    internal void Remember(string path)
    {
        if (!IsInstall(path)) throw new InvalidDataException("请选择含 game/dota 的 Dota 2 安装目录。");
        Directory.CreateDirectory(root);
        SaveText("install.txt", Path.GetFullPath(path));
    }

    private void SaveText(string name, string text)
    {
        var tmp = Path.Combine(root, Guid.NewGuid().ToString("N") + ".tmp");
        try { File.WriteAllText(tmp, text); File.Move(tmp, Path.Combine(root, name), true); }
        finally { File.Delete(tmp); }
    }

    internal ArtSnapshot? Restore()
    {
        var p = Path.Combine(root, "active.txt");
        if (!File.Exists(p)) return null;
        var parts = File.ReadAllText(p).Split('\n');
        if (parts.Length != 3 || parts[0] != revision || !Guid.TryParseExact(parts[1], "N", out _)) return null;
        string dir = Path.Combine(root, parts[1]);
        if (!Directory.Exists(dir)) return null;
        return new(dir, parts[2], Entries.Values.Count(e => File.Exists(Path.Combine(dir, e.File))));
    }

    private static string BuildAt(string install)
    {
        string manifest = Path.GetFullPath(Path.Combine(install, "..", "..", "appmanifest_570.acf"));
        if (File.Exists(manifest) && SteamBuild().Match(File.ReadAllText(manifest)) is { Success: true } m) return m.Groups[1].Value;
        return "目录-" + File.GetLastWriteTimeUtc(Path.Combine(install, "game", "dota", "pak01_dir.vpk")).Ticks;
    }

    internal (ArtSnapshot? Snapshot, string Status) Prepare(string? install, bool retry, Action<string> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(root);
        var old = Restore();
        if (install is null || !IsInstall(install))
            return (old, old == null
                ? "未找到本机 Dota 2，仍可查看文字图鉴。"
                : $"未找到本机 Dota 2，使用已有缓存（{old.Available}/{Entries.Count}）。");

        var build = BuildAt(install);
        var versionNote = build == CatalogBuild ? "" : $" 游戏版本 {build} 与图鉴 {CatalogBuild} 不同。";
        if (!retry && old is not null && old.GameBuild == build && old.Available == Entries.Count)
            return (old, $"已载入本机缓存 · {old.Available} 项素材。" + versionNote);

        using var writer = new FileStream(Path.Combine(root, "prepare.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        string id = Guid.NewGuid().ToString("N"), dir = Path.Combine(root, id);
        Directory.CreateDirectory(dir);
        bool keep = false;
        try
        {
            var archive = new DotaArtArchive(install, Entries.Values.Select(e => e.Path).ToHashSet(StringComparer.Ordinal));
            var failures = new List<string>();
            int n = 0;
            foreach (var e in Entries.Values.DistinctBy(x => x.File))
            {
                ct.ThrowIfCancellationRequested();
                string destFile = Path.Combine(dir, e.File);
                try
                {
                    if (e.Vector)
                    {
                        string svgTmp = destFile + ".svg";
                        try
                        {
                            DotaTexture.Convert(archive.Read(e.Path), svgTmp, e.Width, e.Height, vector: true);
                            SvgIconRasterizer.SaveAsWebp(File.ReadAllText(svgTmp, Encoding.UTF8), destFile, e.Width, e.Height);
                        }
                        finally { File.Delete(svgTmp); }
                    }
                    else
                    {
                        DotaTexture.Convert(archive.Read(e.Path), destFile, e.Width, e.Height, vector: false);
                    }
                }
                catch (Exception ex) when (ex is InvalidDataException or FileNotFoundException or EndOfStreamException or OverflowException)
                {
                    File.Delete(destFile);
                    failures.Add(e.Key + " · " + e.Path + " · " + ex.Message);
                }
                if (++n % 40 == 0) progress($"正在读取本机素材 · 已处理 {n} 张");
            }
            ct.ThrowIfCancellationRequested();
            if (BuildAt(install) != build) throw new IOException("Steam 正在更新游戏，缓存未切换，请稍后重试。");
            int available = Entries.Values.Count(e => File.Exists(Path.Combine(dir, e.File)));
            if (failures.Count > 0)
            {
                SaveText("missing.txt", string.Join("\n", failures));
                if (old != null && old.Available >= available)
                    return (old, $"本机找到 {available}/{Entries.Count} 项，保留已有缓存。缺项见 GameArt/missing.txt。" + versionNote);
            }
            CommitGeneration(id, dir, build, old, out string cleanup);
            keep = true;
            return (new(dir, build, available), $"已读取本机图片 · {available}/{Entries.Count} 项。" + versionNote + cleanup);
        }
        finally { if (!keep) Directory.Delete(dir, true); }
    }

    /// <summary>从当前图鉴站补齐缺失图片，校验内容哈希后再写入缓存。</summary>
    internal async Task<(ArtSnapshot? Snapshot, string Status, int Downloaded)> DownloadMissingFromWebAsync(
        HttpClient http, Uri baseUri, Action<string> progress, CancellationToken ct)
    {
        ValidateRemoteBase(baseUri);
        ct.ThrowIfCancellationRequested();
        Directory.CreateDirectory(root);
        var current = Active ?? Restore();
        string id, dir, buildLabel;
        bool createdNewDir = false;
        if (current is not null && Directory.Exists(current.Directory))
        {
            dir = current.Directory;
            id = Path.GetFileName(dir);
            buildLabel = current.GameBuild;
        }
        else
        {
            id = Guid.NewGuid().ToString("N");
            dir = Path.Combine(root, id);
            buildLabel = "web-" + CatalogBuild;
            createdNewDir = true;
        }

        var missing = Entries.Values
            .DistinctBy(e => e.File)
            .Where(e => !File.Exists(Path.Combine(dir, e.File)) && Hex24().IsMatch(e.WebHash))
            .ToArray();

        if (missing.Length == 0)
        {
            int avail = Entries.Values.Count(e => File.Exists(Path.Combine(dir, e.File)));
            if (avail < Entries.Count) return (current, $"本机有 {avail}/{Entries.Count} 项图片，其余图片未提供下载信息。", 0);
            return (new ArtSnapshot(dir, buildLabel, avail), $"图片缓存已完整 · {avail}/{Entries.Count} 项。", 0);
        }

        int downloaded = 0, processed = 0, failed = 0;
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();

        async ValueTask DownloadAsync(ArtEntry e, CancellationToken token)
        {
            string ext = e.Vector ? "svg" : "webp";
            var uri = new Uri(baseUri, $"assets/{e.WebHash}.{ext}");
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, uri);
                req.Headers.UserAgent.ParseAdd("MidwayOverlay-ArtFallback/1.0");
                using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                {
                    Interlocked.Increment(ref failed);
                    failures.Add($"{e.Key} · HTTP {(int)resp.StatusCode}");
                    return;
                }
                using var ms = new MemoryStream();
                await using (var stream = await resp.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
                {
                    byte[] buf = new byte[32768];
                    long total = 0;
                    int read;
                    while ((read = await stream.ReadAsync(buf, token).ConfigureAwait(false)) > 0)
                    {
                        if ((total += read) > MaxRemoteAssetBytes)
                            throw new InvalidDataException("远端图片超过大小上限。");
                        ms.Write(buf, 0, read);
                    }
                }
                byte[] bytes = ms.ToArray();
                string actualHash = Convert.ToHexString(SHA256.HashData(bytes))[..24].ToLowerInvariant();
                if (!string.Equals(actualHash, e.WebHash, StringComparison.Ordinal))
                {
                    Interlocked.Increment(ref failed);
                    failures.Add($"{e.Key} · 哈希校验失败");
                    return;
                }
                string destFile = Path.Combine(dir, e.File);
                string tmpFile = destFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    if (e.Vector)
                        SvgIconRasterizer.SaveAsWebp(Encoding.UTF8.GetString(bytes), tmpFile, e.Width, e.Height);
                    else
                        await File.WriteAllBytesAsync(tmpFile, bytes, token).ConfigureAwait(false);
                    File.Move(tmpFile, destFile, overwrite: true);
                }
                finally { File.Delete(tmpFile); }
                Interlocked.Increment(ref downloaded);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or TaskCanceledException)
            {
                if (token.IsCancellationRequested) throw;
                Interlocked.Increment(ref failed);
                failures.Add($"{e.Key} · {ex.Message}");
            }
            finally
            {
                int done = Interlocked.Increment(ref processed);
                if (done % 25 == 0 || done == missing.Length)
                    progress($"正在联网补齐缺失图片 · {done}/{missing.Length}");
            }
        }

        if (createdNewDir) Directory.CreateDirectory(dir);
        try
        {
            await Parallel.ForEachAsync(missing,
                new ParallelOptions { MaxDegreeOfParallelism = 6, CancellationToken = ct }, DownloadAsync).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
        }
        catch
        {
            if (createdNewDir) Directory.Delete(dir, true);
            throw;
        }

        int available = Entries.Values.Count(e => File.Exists(Path.Combine(dir, e.File)));
        if (createdNewDir && available == 0)
        {
            Directory.Delete(dir, true);
            return (current, $"有 {failed} 项图片下载失败，文字图鉴仍可正常使用。", 0);
        }
        if (createdNewDir)
        {
            CommitGeneration(id, dir, buildLabel, current, out _);
        }
        if (!failures.IsEmpty)
            SaveText("missing-web.txt", string.Join("\n", failures.OrderBy(x => x, StringComparer.Ordinal)));

        var finalSnap = new ArtSnapshot(dir, buildLabel, available);
        string summary = available == Entries.Count
            ? $"图片已就绪 · {available}/{Entries.Count} 项（下载 {downloaded} 项）。"
            : $"图片已就绪 · {available}/{Entries.Count} 项（下载 {downloaded} 项，缺失 {Entries.Count - available} 项）。";
        return (finalSnap, summary, downloaded);
    }

    private static void ValidateRemoteBase(Uri baseUri)
    {
        bool validScheme = (baseUri.IsLoopback && baseUri.Scheme == "http") ||
                           (baseUri.Scheme == "https" && !string.IsNullOrWhiteSpace(baseUri.Host));
        if (validScheme && baseUri.UserInfo.Length == 0 && baseUri.Query.Length == 0 && baseUri.Fragment.Length == 0)
            return;
        throw new InvalidDataException("远端素材地址必须使用 HTTPS（或本机 HTTP 回环地址），且不得包含凭据或查询参数。");
    }

    private void CommitGeneration(string id, string dir, string build, ArtSnapshot? old, out string cleanup)
    {
        string priorFile = Path.Combine(root, "previous.txt");
        string? stale = File.Exists(priorFile) ? File.ReadAllText(priorFile) : null;
        string? previousId = old != null ? Path.GetFileName(old.Directory) : null;
        if (previousId == null && File.Exists(Path.Combine(root, "active.txt")))
        {
            var prior = File.ReadAllLines(Path.Combine(root, "active.txt"));
            if (prior.Length == 3 && Guid.TryParseExact(prior[1], "N", out _)) previousId = prior[1];
        }
        File.WriteAllText(Path.Combine(dir, "cache-format.txt"), "MidwayOverlay.GameArt/1");
        if (previousId != null) SaveText("previous.txt", previousId);
        SaveText("active.txt", revision + "\n" + id + "\n" + build);
        cleanup = "";
        if (stale != id && stale != previousId && Guid.TryParseExact(stale, "N", out _))
            try { RetireCache(stale); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { cleanup = " 旧缓存尚未清理：" + ex.Message; }
    }

    internal void Activate(ArtSnapshot? snapshot) => Active = snapshot;

    private void RetireCache(string id)
    {
        var dir = new DirectoryInfo(Path.Combine(root, id));
        if (!dir.Exists || dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) return;
        var marker = Path.Combine(dir.FullName, "cache-format.txt");
        if (!File.Exists(marker) || File.ReadAllText(marker) != "MidwayOverlay.GameArt/1") return;
        foreach (var f in dir.GetFiles())
            if (!f.Attributes.HasFlag(FileAttributes.ReparsePoint) && CacheImageName().IsMatch(f.Name)) f.Delete();
        File.Delete(marker);
        if (!dir.EnumerateFileSystemInfos().Any()) dir.Delete();
    }

    [GeneratedRegex(@"^\d{4}\.(svg|webp)$", RegexOptions.CultureInvariant)]
    private static partial Regex CacheImageName();

    internal string? FileFor(ArtEntry e) => Active is { } a ? Path.Combine(a.Directory, e.File) : null;
}

using System.IO.Compression;
using System.Text.Json;
using MidwayOverlay.Contracts;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

public sealed class EmbeddedFullPackDataProvider : IOverlayDataProvider
{
    private readonly Lazy<OverlayDataPack> _pack;
    internal bool LoadedFromLocalCache { get; private set; }

    public EmbeddedFullPackDataProvider(string? workspaceDirectory = null)
    {
        _pack = new(() => Load(workspaceDirectory));
    }

    public OverlayDataPack LoadPack() => _pack.Value;

    internal static bool MatchesGuide(OverlayDataPack pack, ActivityCatalog activity)
        => GuidePackIntegrity.Verify(pack, activity);

    private OverlayDataPack Load(string? workspaceDirectory)
    {
        OverlayDataPack embedded = ReadEmbedded();
        if (string.IsNullOrWhiteSpace(workspaceDirectory))
            return embedded;
        var store = new GuideDataStore(workspaceDirectory);
        var resolved = store.ResolveStartupPack(embedded, out bool fromCache);
        LoadedFromLocalCache = fromCache;
        return resolved;
    }

    internal static OverlayDataPack ReadEmbedded()
    {
        using Stream stream = typeof(EmbeddedFullPackDataProvider).Assembly
            .GetManifestResourceStream("Data:MidwayFullPack.json.gz")
            ?? throw new InvalidDataException("缺少内嵌全量图鉴资源 Data:MidwayFullPack.json.gz。");
        using GZipStream gzip = new(stream, CompressionMode.Decompress);
        return JsonSerializer.Deserialize(gzip, OverlayJsonContext.Default.OverlayDataPack)
            ?? throw new InvalidDataException("全量图鉴内容为空。");
    }
}

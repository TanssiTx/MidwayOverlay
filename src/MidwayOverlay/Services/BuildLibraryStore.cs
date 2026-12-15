using System.Text.Json;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

internal sealed class BuildLibraryStore(string? directory)
{
    private readonly string? _path = directory is null ? null : Path.Combine(directory, "builds.json");
    private byte[]? _lastRead;
    public static BuildLibraryState Empty => new(1, [], null, null, []);

    public BuildLibraryState Load()
    {
        if (_path is null) return Empty;
        _lastRead = ReadCurrent();
        if (_lastRead is null) return Empty;
        using var input = new MemoryStream(_lastRead, writable: false);
        var data = JsonSerializer.Deserialize(input, OverlayJsonContext.Default.BuildLibraryState);
        if (data is null || data.Version != 1 || data.Plans.IsDefault || data.ManualCounts is null ||
            data.Plans.Any(p => !Valid(p)) || (data.Reference is not null && !Valid(data.Reference)) ||
            data.Plans.Select(p => p.Id).Distinct().Count() != data.Plans.Length ||
            data.ManualCounts.Any(c => data.Reference is null || c.Key < 0 || c.Key >= data.Reference.Goals.Length ||
                c.Value < 1 || c.Value > data.Reference.Goals[c.Key].Quantity ||
                data.Reference.Goals[c.Key].Kind is not (BuildGoalKind.Souvenir or BuildGoalKind.Affix)))
            throw new InvalidDataException("方案文件版本或内容无法识别。");
        return data;
    }

    private byte[]? ReadCurrent()
    {
        try { return File.ReadAllBytes(_path!); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    internal static bool Valid(BuildPlan? p) => p is not null && !string.IsNullOrWhiteSpace(p.Name) &&
        !string.IsNullOrWhiteSpace(p.Id) && p.Revision > 0 && !p.Goals.IsDefaultOrEmpty &&
        p.Goals.All(g => g is not null && Enum.IsDefined(g.Kind) && !g.Keys.IsDefaultOrEmpty &&
            g.Keys.All(k => !string.IsNullOrWhiteSpace(k)) && g.Quantity is >= 1 and <= 99 && g.MinLevel >= 1) &&
        ValidLoadout(p.Loadout) && (p.Origin is null ||
            p.Origin.PlayerSlot is >= 0 and <= 255 && p.Origin.Settlement.ValueKind==JsonValueKind.Object);

    private static bool ValidLoadout(BuildLoadout? l)
    {
        if (l is null) return true;
        if (l.Level is < 1 or > 30 || l.Slots.IsDefault || l.Slots.Length != 6 || !l.ValidExtras()) return false;
        foreach (var sl in l.Slots)
        {
            if (sl is null) continue;
            if (string.IsNullOrWhiteSpace(sl.ItemKey) || sl.MaxSockets is < 1 or > BuildWorkshopCalculator.MaxItemSockets ||
                sl.Sockets.IsDefault || sl.Sockets.Length != sl.MaxSockets)
                return false;
            foreach (var sock in sl.Sockets)
            {
                if (sock is null) continue;
                if (string.IsNullOrWhiteSpace(sock.AffixId) || sock.Tier is < 1 or > BuildWorkshopCalculator.MaxAffixTier) return false;
            }
        }
        return true;
    }

    public void Save(BuildLibraryState value)
    {
        if (_path is null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        // 独立运行的两个工具箱不能用旧草稿悄悄覆盖对方的版本。
        using var gate = new FileStream(_path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite,
            FileShare.None, 1, FileOptions.DeleteOnClose);
        var current = ReadCurrent();
        if ((_lastRead is null) != (current is null) || current is not null && !current.AsSpan().SequenceEqual(_lastRead))
            throw new IOException("方案文件已在其他窗口修改，请重新打开工具箱再编辑。");
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(value, OverlayJsonContext.Default.BuildLibraryState);
        var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var outStream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                outStream.Write(bytes);
                outStream.Flush(true);
            }
            File.Move(temp, _path, true);
            _lastRead = bytes;
        }
        finally { File.Delete(temp); }
    }
}

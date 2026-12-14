using System.Buffers.Binary;
using System.Text;

namespace MidwayOverlay.Services;

// Only the directory tree and selected entries are read; never unpack a game archive.
internal sealed class DotaArtArchive
{
    private readonly string addon, folder;
    private readonly Dictionary<string, (int Part, long Offset, int Length, byte[] Preload)> entries = new(StringComparer.Ordinal);
    internal DotaArtArchive(string install, IReadOnlySet<string> wanted)
    {
        addon = Path.Combine(install, "game", "dota_addons", "dark_carnival");
        folder = Path.Combine(install,"game","dota");
        using var input = File.OpenRead(Path.Combine(folder,"pak01_dir.vpk"));
        Span<byte> header = stackalloc byte[28];
        input.ReadExactly(header);
        int size = BinaryPrimitives.ReadInt32LittleEndian(header[8..]);
        if (BitConverter.ToUInt32(header) != 0x55aa1234 || BitConverter.ToUInt32(header[4..]) != 2 ||
            size is <=0 or > 128*1024*1024) throw new InvalidDataException("不支持的 Dota 2 VPK 索引。");
        var tree = new byte[size];
        input.ReadExactly(tree);
        int pos = 0;
        string Word()
        {
            int end = Array.IndexOf(tree,(byte)0,pos);
            if (end < 0 || end-pos > 4096) throw new InvalidDataException("VPK 路径表无效。");
            string s = Encoding.UTF8.GetString(tree,pos,end-pos);
            pos=end+1; return s;
        }
        for (string ext; (ext=Word()).Length>0;)
            for (string dir; (dir=Word()).Length>0;)
                for (string stem; (stem=Word()).Length>0;)
                {
                    if (size-pos<18) throw new InvalidDataException("VPK 条目被截断。");
                    var e=tree.AsSpan(pos,18);
                    int preload=BitConverter.ToUInt16(e[4..]), part=BitConverter.ToUInt16(e[6..]);
                    long offset=BitConverter.ToUInt32(e[8..]);
                    int length=BitConverter.ToInt32(e[12..]);
                    pos+=18;
                    if (BitConverter.ToUInt16(e[16..])!=65535 || preload>size-pos) throw new InvalidDataException("VPK 条目无效。");
                    if (ext is "vtex_c" or "vsvg_c")
                    {
                        string key = dir + "/" + stem + "." + ext;
                        if (wanted.Contains(key))
                            entries[key]=(part,offset+(part==32767?28L+size:0),length,tree.AsSpan(pos,preload).ToArray());
                    }
                    pos+=preload;
                }
    }
    internal byte[] Read(string path)
    {
        const int max=32*1024*1024;
        var loose = new FileInfo(Path.Combine(addon,path));
        if (loose.Exists)
        {
            if (loose.Length>max) throw new InvalidDataException("活动图片过大。");
            return File.ReadAllBytes(loose.FullName);
        }
        if (!entries.TryGetValue(path,out var e)) throw new FileNotFoundException("游戏目录中缺少图片。",path);
        if (e.Length<0 || e.Length>max-e.Preload.Length) throw new InvalidDataException("游戏图片大小无效。");
        using var stream=File.OpenRead(Path.Combine(folder,e.Part==32767?"pak01_dir.vpk":$"pak01_{e.Part:D3}.vpk"));
        stream.Position=e.Offset;
        byte[] data=new byte[e.Preload.Length+e.Length];
        e.Preload.CopyTo(data,0); stream.ReadExactly(data.AsSpan(e.Preload.Length));
        return data;
    }
}

using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;

namespace MidwayOverlay.Services;

internal sealed class ReportClipboard : IDisposable
{
    // 有的平台延迟读取位图；不要在 SetBitmapAsync 返回时就释放仍在剪贴板上的对象。
    private Bitmap? _last;

    public async Task CopyAsync(IClipboard clipboard, byte[] png)
    {
        using var stream = new MemoryStream(png, writable:false);
        var next = new Bitmap(stream);
        try { await clipboard.SetBitmapAsync(next); }
        catch { next.Dispose(); throw; }
        _last?.Dispose(); _last=next;
        try { await clipboard.FlushAsync(); }
        catch(NotSupportedException) { /* 继续持有位图，供当前会话粘贴。 */ }
    }

    public void Dispose() { _last?.Dispose(); _last=null; }
}

internal static class ReportShareOutput
{
    public static async Task SaveAsync(string path,byte[] png)
    {
        string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try { await File.WriteAllBytesAsync(temporary,png); File.Move(temporary,path,true); }
        finally { File.Delete(temporary); }
    }

    public static async Task<string> SavePagesAsync(string parent,ReportImageDocument document, bool webp = false)
    {
        string unique=Guid.NewGuid().ToString("N")[..8];
        string name=$"迷乱奇境-{document.Kind}-{DateTime.Now:yyyyMMdd-HHmmss}-{unique}";
        string destination=Path.Combine(parent,name);
        string staging=Path.Combine(parent,"."+name+".tmp");
        string ext = webp ? "webp" : "png";
        var made=new List<string>();
        Directory.CreateDirectory(staging);
        try
        {
            for(int i=0;i<document.PageCount;i++)
            {
                var page=i;
                byte[] image=await Task.Run(()=>document.Render(page, webp));
                string file=Path.Combine(staging,$"{i+1:00}.{ext}");
                made.Add(file);
                await File.WriteAllBytesAsync(file,image);
            }
            Directory.Move(staging,destination);
            return destination;
        }
        finally
        {
            if(Directory.Exists(staging))
            {
                foreach(string file in made)File.Delete(file);
                Directory.Delete(staging);
            }
        }
    }

    public static async Task<string> SaveBuildPagesAsync(string parent, BuildImageDocument document, bool webp = false)
    {
        string unique = Guid.NewGuid().ToString("N")[..8];
        string name = $"迷乱奇境-{document.Kind}-{DateTime.Now:yyyyMMdd-HHmmss}-{unique}";
        string destination = Path.Combine(parent, name);
        string staging = Path.Combine(parent, "." + name + ".tmp");
        string ext = webp ? "webp" : "png";
        var made = new List<string>();
        Directory.CreateDirectory(staging);
        try
        {
            for (int i = 0; i < document.PageCount; i++)
            {
                int page = i;
                byte[] image = await Task.Run(() => document.Render(page, webp));
                string file = Path.Combine(staging, $"{i + 1:00}.{ext}");
                made.Add(file);
                await File.WriteAllBytesAsync(file, image);
            }
            Directory.Move(staging, destination);
            return destination;
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                foreach (string file in made) File.Delete(file);
                Directory.Delete(staging);
            }
        }
    }
}

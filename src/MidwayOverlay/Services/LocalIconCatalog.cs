using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using MidwayOverlay.Contracts;

namespace MidwayOverlay.Services;

// View models retain IImage instances. Replace their Drawing on the UI thread, not the selection or view model.
internal sealed class LocalIconCatalog(LocalGameArt art) : IIconCatalog
{
    private readonly Dictionary<string, DrawingImage> visible = [];
    private readonly Dictionary<string, Bitmap> bitmaps = [];

    public IImage? GetIcon(string? key)
    {
        if (key == null || !art.Entries.TryGetValue(key, out var e)) return null;
        if (visible.TryGetValue(key, out var img)) return img;
        visible.Add(key, img = new DrawingImage());
        Update(img, e);
        return img;
    }

    private void Update(DrawingImage image, ArtEntry e)
    {
        Bitmap? bmp = null;
        if (art.FileFor(e) is { } f && File.Exists(f) && !bitmaps.TryGetValue(f, out bmp))
            bitmaps[f] = bmp = new Bitmap(f);
        image.Drawing = bmp == null ? null : new ImageDrawing { Rect = new Rect(0, 0, e.Width, e.Height), ImageSource = bmp };
    }

    internal void Refresh(IEnumerable<Window> windows)
    {
        foreach (var (key, img) in visible) Update(img, art.Entries[key]);
        var retained = visible.Values.Select(BitmapOf).ToHashSet();
        foreach (string path in bitmaps.Where(p => !retained.Contains(p.Value)).Select(p => p.Key).ToArray())
        {
            bitmaps[path].Dispose();
            bitmaps.Remove(path);
        }
        // Avalonia 11 Image does not remeasure when only the contents of its DrawingImage change.
        foreach (var control in windows.SelectMany(w => w.GetVisualDescendants()).OfType<Image>())
            if (control.Source is DrawingImage) { control.InvalidateMeasure(); control.InvalidateVisual(); }
    }

    internal static Bitmap? BitmapOf(IImage? image) => image switch
    {
        Bitmap b => b,
        DrawingImage { Drawing: ImageDrawing { ImageSource: Bitmap b } } => b,
        _ => null
    };

    public void Dispose()
    {
        foreach (var b in bitmaps.Values) b.Dispose();
        bitmaps.Clear();
        visible.Clear();
    }
}

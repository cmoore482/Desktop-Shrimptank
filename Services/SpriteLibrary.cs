using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Desktop_Shrimptank.Models;

namespace Desktop_Shrimptank.Services;

/// <summary>
/// Loads shrimp art. For each type it looks for &lt;id&gt;.png (standing) and &lt;id&gt;_walk.png (second walk frame).
/// Files in %AppData%\DesktopShrimptank\Sprites win over the ones shipped in Assets\Shrimp,
/// so new art can be tried without rebuilding. Art faces right on a transparent background.
/// </summary>
public static class SpriteLibrary
{
    public static string BuiltInFolder { get; } = Path.Combine(AppContext.BaseDirectory, "Assets", "Shrimp");
    public static string UserFolder { get; } = Path.Combine(SettingsStore.Folder, "Sprites");

    private static readonly Dictionary<string, PixelSprite[]> Frames = new();
    private static readonly Dictionary<string, BitmapSource> Thumbnails = new();

    /// <summary>Raised after <see cref="Reload"/> so open windows can refresh thumbnails.</summary>
    public static event Action? Reloaded;

    public static void Reload()
    {
        Frames.Clear();
        Loops.Clear();
        Thumbnails.Clear();
        Reloaded?.Invoke();
    }

    /// <summary>Frame 0 is standing; frame 1 is the walk frame (falls back to frame 0).</summary>
    public static PixelSprite GetFrame(string typeId, int frame)
    {
        if (!Frames.TryGetValue(typeId, out var frames))
        {
            var stand = LoadPng(typeId) ?? Placeholder();
            var walk = LoadPng(typeId + "_walk") ?? stand;
            frames = new[] { stand, walk };
            Frames[typeId] = frames;
        }
        return frames[frame & 1];
    }

    private static readonly Dictionary<string, PixelSprite[]?> Loops = new();

    /// <summary>
    /// Optional longer animation: &lt;id&gt;_&lt;name&gt;_0.png, _1.png, ... (name is walk, feed or idle).
    /// Returns null when the type has no such loop, so the two-frame art is used instead.
    /// </summary>
    public static PixelSprite[]? GetLoop(string typeId, string name)
    {
        string key = typeId + "_" + name;
        if (Loops.TryGetValue(key, out var loop)) return loop;
        var list = new List<PixelSprite>();
        for (int i = 0; i < 32; i++)
        {
            var f = LoadPng(key + "_" + i);
            if (f is null) break;
            list.Add(f);
        }
        return Loops[key] = list.Count > 0 ? list.ToArray() : null;
    }

    /// <summary>A WPF image of the standing frame, used for thumbnails in the editor.</summary>
    public static BitmapSource GetThumbnail(string typeId)
    {
        if (Thumbnails.TryGetValue(typeId, out var cached)) return cached;
        var s = GetFrame(typeId, 0);
        var bmp = BitmapSource.Create(s.Width, s.Height, 96, 96, PixelFormats.Bgra32, null, ToBytes(s.Pixels), s.Width * 4);
        bmp.Freeze();
        Thumbnails[typeId] = bmp;
        return bmp;
    }

    private static PixelSprite? LoadPng(string name)
    {
        foreach (var folder in new[] { UserFolder, BuiltInFolder })
        {
            var path = Path.Combine(folder, name + ".png");
            if (!File.Exists(path)) continue;
            try
            {
                var decoder = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                BitmapSource src = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Bgra32, null, 0);
                int w = src.PixelWidth, h = src.PixelHeight;
                var bytes = new byte[w * h * 4];
                src.CopyPixels(bytes, w * 4, 0);
                var px = new uint[w * h];
                Buffer.BlockCopy(bytes, 0, px, 0, bytes.Length);
                return Desktop_Shrimptank.Rendering.SpriteStyle.Apply(new PixelSprite(w, h, px));
            }
            catch (Exception)
            {
                // Unreadable file: try the next folder, then the placeholder.
            }
        }
        return null;
    }

    private static byte[] ToBytes(uint[] px)
    {
        var bytes = new byte[px.Length * 4];
        Buffer.BlockCopy(px, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    /// <summary>A plain pink lozenge, shown if a type has no art at all.</summary>
    private static PixelSprite Placeholder()
    {
        const int w = 24, h = 10;
        var px = new uint[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            double dx = (x - w / 2.0 + 0.5) / (w / 2.0), dy = (y - h / 2.0 + 0.5) / (h / 2.0);
            double d = dx * dx + dy * dy;
            if (d <= 1) px[y * w + x] = d > 0.6 ? Palettes.Outline : 0xFFFF77AA;
        }
        return new PixelSprite(w, h, px);
    }

    /// <summary>All ids that have art somewhere (used by the editor to show a hint).</summary>
    public static bool HasArt(ShrimpType type) =>
        File.Exists(Path.Combine(UserFolder, type.Id + ".png")) || File.Exists(Path.Combine(BuiltInFolder, type.Id + ".png"));
}

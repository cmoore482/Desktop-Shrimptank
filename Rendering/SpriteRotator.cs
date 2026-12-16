using Desktop_Shrimptank.Services;

namespace Desktop_Shrimptank.Rendering;

/// <summary>
/// Turns pixel sprites to match the ground a critter stands on (slopes, walls, ceiling).
/// Angles are rounded to 15-degree steps and the results cached, so each turned sprite is made only once.
/// Rotation is around the feet (bottom-middle of the sprite) and uses nearest-pixel sampling to stay crisp.
/// </summary>
public static class SpriteRotator
{
    public sealed record Turned(PixelSprite Sprite, int AnchorX, int AnchorY);

    private static readonly Dictionary<(PixelSprite, bool, int), Turned> Cache = new();

    public static void Clear() => Cache.Clear();

    public static Turned Get(PixelSprite src, bool flip, double degrees)
    {
        int step = (int)Math.Round(degrees / 15.0);
        step = ((step % 24) + 24) % 24; // 0..23
        var key = (src, flip, step);
        if (Cache.TryGetValue(key, out var t)) return t;
        t = Make(src, flip, step * 15);
        if (Cache.Count > 4000) Cache.Clear(); // safety valve
        Cache[key] = t;
        return t;
    }

    private static Turned Make(PixelSprite src, bool flip, double degrees)
    {
        double a = degrees * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a);
        double ax = src.Width / 2.0, ay = src.Height - 0.5; // feet

        // Bounding box of the rotated sprite, relative to the feet.
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var (cx, cy) in new[] { (0.0, 0.0), (src.Width, 0.0), (0.0, src.Height), (src.Width, (double)src.Height) })
        {
            double dx = cx - ax, dy = cy - ay;
            double rx = dx * cos - dy * sin, ry = dx * sin + dy * cos;
            minX = Math.Min(minX, rx); maxX = Math.Max(maxX, rx);
            minY = Math.Min(minY, ry); maxY = Math.Max(maxY, ry);
        }
        int ox = (int)Math.Floor(minX), oy = (int)Math.Floor(minY);
        int w = (int)Math.Ceiling(maxX) - ox + 1, h = (int)Math.Ceiling(maxY) - oy + 1;
        var px = new uint[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            // Map each output pixel back into the source (inverse rotation).
            double rx = x + ox + 0.5, ry = y + oy + 0.5;
            double sx = rx * cos + ry * sin + ax, sy = -rx * sin + ry * cos + ay;
            int ix = (int)Math.Floor(sx), iy = (int)Math.Floor(sy);
            if (ix < 0 || iy < 0 || ix >= src.Width || iy >= src.Height) continue;
            if (flip) ix = src.Width - 1 - ix;
            px[y * w + x] = src.Pixels[iy * src.Width + ix];
        }
        return new Turned(new PixelSprite(w, h, px), -ox, -oy);
    }
}

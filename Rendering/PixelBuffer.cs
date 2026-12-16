using Desktop_Shrimptank.Services;

namespace Desktop_Shrimptank.Rendering;

/// <summary>
/// A plain array of 0xAARRGGBB pixels that the tank is painted into each frame.
/// Working in real pixels (instead of WPF shapes) keeps everything crisp pixel art.
/// </summary>
public sealed class PixelBuffer
{
    public int Width { get; }
    public int Height { get; }
    public uint[] Pixels { get; }

    /// <summary>When set, only pixels marked true can be painted (used to keep drawing inside the glass).</summary>
    public bool[]? Clip { get; set; }

    public PixelBuffer(int width, int height)
    {
        Width = width;
        Height = height;
        Pixels = new uint[width * height];
    }

    public void Clear() => Array.Clear(Pixels);

    public void Set(int x, int y, uint color)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height) return;
        int i = y * Width + x;
        if (Clip is null || Clip[i]) Pixels[i] = color;
    }

    /// <summary>Paints a colour on top of what is there, respecting the colour's alpha.</summary>
    public void Blend(int x, int y, uint color)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height) return;
        uint a = color >> 24;
        if (a == 0) return;
        int i = y * Width + x;
        if (Clip is not null && !Clip[i]) return;
        ref uint dst = ref Pixels[i];
        if (a == 255 || (dst >> 24) == 0) { dst = color; return; }
        dst = Mix(dst, color, a);
    }

    public void BlendAlpha(int x, int y, uint rgb, double alpha) =>
        Blend(x, y, (rgb & 0x00FFFFFFu) | ((uint)Math.Clamp(alpha * 255, 0, 255) << 24));

    public void FillRect(int x, int y, int w, int h, uint color)
    {
        for (int yy = y; yy < y + h; yy++)
        for (int xx = x; xx < x + w; xx++)
            Blend(xx, yy, color);
    }

    /// <summary>Copies a sprite with its top-left at (left, top). flip mirrors it so it faces left.</summary>
    public void DrawSprite(PixelSprite sprite, int left, int top, bool flip, int maxY = int.MaxValue)
    {
        for (int sy = 0; sy < sprite.Height; sy++)
        {
            int y = top + sy;
            if ((uint)y >= (uint)Height || y > maxY) continue;
            for (int sx = 0; sx < sprite.Width; sx++)
            {
                uint c = sprite.Pixels[sy * sprite.Width + (flip ? sprite.Width - 1 - sx : sx)];
                if ((c >> 24) != 0) Blend(left + sx, y, c);
            }
        }
    }

    /// <summary>Linear blend of src over dst by alpha a (0..255); result is opaque if dst was.</summary>
    public static uint Mix(uint dst, uint src, uint a)
    {
        uint inv = 255 - a;
        uint r = (((src >> 16) & 0xFF) * a + ((dst >> 16) & 0xFF) * inv) / 255;
        uint g = (((src >> 8) & 0xFF) * a + ((dst >> 8) & 0xFF) * inv) / 255;
        uint b = ((src & 0xFF) * a + (dst & 0xFF) * inv) / 255;
        return (dst & 0xFF000000u) | (r << 16) | (g << 8) | b;
    }

    public static uint Lerp(uint c1, uint c2, double t)
    {
        t = Math.Clamp(t, 0, 1);
        uint Ch(int shift) => (uint)Math.Round(((c1 >> shift) & 0xFF) * (1 - t) + ((c2 >> shift) & 0xFF) * t);
        return 0xFF000000u | (Ch(16) << 16) | (Ch(8) << 8) | Ch(0);
    }

    /// <summary>Cheap repeatable noise: same inputs always give the same 0..1 value.</summary>
    public static double Hash(int x, int y, int seed = 0)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (double)0x1000000;
        }
    }
}

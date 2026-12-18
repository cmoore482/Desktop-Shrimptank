using Desktop_Shrimptank.Models;
using Desktop_Shrimptank.Services;

namespace Desktop_Shrimptank.Rendering;

/// <summary>
/// Gives critter art the look of the showcase renders when it is loaded:
/// outlines take on a dark shade of the colour next to them (instead of one flat outline colour),
/// and bodies get a soft rim light from the top left and a shadow along the bottom, so they read as round.
/// </summary>
public static class SpriteStyle
{
    public static PixelSprite Apply(PixelSprite s)
    {
        int w = s.Width, h = s.Height;
        var src = s.Pixels; var dst = (uint[])src.Clone();
        bool Opaque(int x, int y) => (uint)x < (uint)w && (uint)y < (uint)h && (src[y * w + x] >> 24) >= 200;
        bool IsLine(uint c) => (c | 0xFF000000) == Palettes.Outline;
        bool Body(int x, int y) => Opaque(x, y) && !IsLine(src[y * w + x]);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int i = y * w + x; uint c = src[i];
            if ((c >> 24) < 200) continue;
            if (IsLine(c))
            {
                // Coloured outline: 42% of the neighbouring colour, nudged towards a deep purple.
                int r = 0, g = 0, b = 0, n = 0;
                foreach (var (dx, dy) in Dirs)
                    if (Body(x + dx, y + dy)) { uint q = src[(y + dy) * w + x + dx]; r += (int)((q >> 16) & 255); g += (int)((q >> 8) & 255); b += (int)(q & 255); n++; }
                if (n == 0) continue;
                double k = 0.42 / n;
                int R = (int)(r * k * 0.65 + 40 * 0.35), G = (int)(g * k * 0.65 + 20 * 0.35), B = (int)(b * k * 0.65 + 40 * 0.35);
                dst[i] = (c & 0xFF000000) | ((uint)R << 16) | ((uint)G << 8) | (uint)B;
                continue;
            }
            // Only shade solid body, not 1-pixel legs and feelers.
            int solid = 0; foreach (var (dx, dy) in Dirs8) if (Body(x + dx, y + dy)) solid++;
            if (solid < 5) continue;
            bool litEdge = !Body(x, y - 1) || !Body(x - 1, y);
            bool shadeEdge = !Body(x, y + 1);
            if (litEdge && Body(x, y + 1)) dst[i] = PixelBuffer.Lerp(c, 0xFFFFFFF0, 0.16) & 0x00FFFFFF | (c & 0xFF000000);
            else if (shadeEdge) dst[i] = PixelBuffer.Lerp(c, 0xFF140A18, 0.18) & 0x00FFFFFF | (c & 0xFF000000);
        }
        return new PixelSprite(w, h, dst) { DoorX = s.DoorX };
    }

    private static readonly (int, int)[] Dirs = { (1, 0), (-1, 0), (0, 1), (0, -1) };
    private static readonly (int, int)[] Dirs8 = { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) };
}

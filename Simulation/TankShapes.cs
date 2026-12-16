using Desktop_Shrimptank.Models;

namespace Desktop_Shrimptank.Simulation;

/// <summary>
/// Works out which pixels are inside the tank glass for each shape.
/// Everything outside is left transparent, so the tank on the desktop takes that shape.
/// </summary>
public static class TankShapes
{
    public static string Name(TankShape s) => s switch
    {
        TankShape.Rounded => "Rounded corners",
        TankShape.Bowl => "Fishbowl",
        _ => s.ToString(),
    };

    /// <param name="rimY">Row of the top rim of the glass.</param>
    public static bool[,] BuildMask(TankShape shape, int w, int h, int rimY)
    {
        var mask = new bool[w, h];
        for (int y = rimY; y < h; y++)
        for (int x = 0; x < w; x++)
            mask[x, y] = Inside(shape, w, h, x + 0.5, y + 0.5, rimY);
        return mask;
    }

    private static bool Inside(TankShape shape, int w, int h, double x, double y, int rimY)
    {
        switch (shape)
        {
            case TankShape.Rounded:
            {
                const double r = 16;
                double cx = Math.Clamp(x, r, w - r), cy = Math.Clamp(y, rimY + r, h - r);
                double dx = x - cx, dy = y - cy;
                return dx * dx + dy * dy <= r * r;
            }
            case TankShape.Bowl:
            {
                // An ellipse with the top cut off for the opening and the bottom flattened to sit on.
                double cx = w / 2.0, cy = h * 0.5, rx = w / 2.0, ry = h * 0.62;
                double nx = (x - cx) / rx, ny = (y - cy) / ry;
                return nx * nx + ny * ny <= 1;
            }
            case TankShape.Hexagon:
            {
                // Flat top and bottom, pointed left and right sides.
                double inset = w * 0.12;
                double mid = (rimY + h) / 2.0, halfH = (h - rimY) / 2.0;
                double allowed = w / 2.0 - inset * Math.Abs(y - mid) / halfH;
                return Math.Abs(x - w / 2.0) <= allowed;
            }
            default:
            {
                // Rectangle with just the bottom corners nicked.
                bool corner = y > h - 2 && (x < 2 || x > w - 2);
                return !corner;
            }
        }
    }
}

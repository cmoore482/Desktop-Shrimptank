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
        TankShape.Bowfront => "Bow front",
        TankShape.Flared => "Flared (wide top)",
        TankShape.Capsule => "Capsule",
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
            case TankShape.Octagon:
            {
                // A box with all four corners cut off at 45 degrees.
                double c = Math.Min(w, h - rimY) * 0.22;
                double dx = Math.Min(x, w - x), dy = Math.Min(y - rimY, h - y);
                return dx + dy >= c;
            }
            case TankShape.Bowfront:
            {
                // Straight top and bottom, the sides bowing gently outwards.
                double t = (y - rimY) / (h - rimY);            // 0 at the rim, 1 at the bottom
                double inset = w * 0.07 * (1 - Math.Sin(t * Math.PI));
                return x >= inset && x <= w - inset && !(y > h - 2 && (x < inset + 2 || x > w - inset - 2));
            }
            case TankShape.Flared:
            {
                // Wide at the top, narrowing towards the base.
                double t = (y - rimY) / (h - rimY);
                double inset = w * 0.13 * t;
                return x >= inset && x <= w - inset;
            }
            case TankShape.Capsule:
            {
                // Fully rounded at both ends, like a pill lying on its side.
                double r = (h - rimY) / 2.0, cy = rimY + r;
                double cx = Math.Clamp(x, r, w - r);
                double ddx = x - cx, ddy = y - cy;
                return ddx * ddx + ddy * ddy <= r * r;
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

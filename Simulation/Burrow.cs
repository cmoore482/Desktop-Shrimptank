namespace Desktop_Shrimptank.Simulation;

/// <summary>
/// An ant-farm style burrow: a hole in the substrate with a tunnel running down to a chamber,
/// seen in cross-section through the front glass. Critters walk the <see cref="Path"/> in and out.
/// </summary>
public sealed class Burrow
{
    public required PlacedDecor Decor { get; init; }
    /// <summary>Feet positions from the surface hole down to the chamber floor.</summary>
    public required List<(double X, double Y)> Path { get; init; }
    /// <summary>The chamber floor's left and right ends (feet x), for pottering about inside.</summary>
    public (double Left, double Right) ChamberSpan { get; init; }

    public const int TunnelRadius = 8;

    /// <summary>The crawdad that holds this burrow, if any. It chases out anything else that comes in.</summary>
    public Shrimp? Resident { get; set; }

    public bool SameLayout(Burrow other) => ChamberSpan == other.ChamberSpan && Path.SequenceEqual(other.Path);

    /// <summary>Carves the tunnel and chamber into a tank-sized mask.</summary>
    public static Burrow Dig(PlacedDecor decor, TankSimulation tank, bool[,] tunnelMask)
    {
        int w = tank.Width, h = tank.Height;
        int bx = decor.BaseX;
        var item = decor.Item;
        int dir = item.BurrowDirection != 0 ? Math.Sign(item.BurrowDirection)
                : bx < w / 2 ? 1 : -1;               // by default the tunnel heads towards the middle of the tank
        double reach = Math.Clamp(item.BurrowLength, 0, 2) switch { 0 => 28, 2 => 74, _ => 46 };
        double rx = Math.Clamp(item.BurrowChamber, 0, 2) switch { 0 => 16, 2 => 32, _ => 24 };
        // The soil critters walk on stays whole: the tunnel starts underneath it, below the mound you see on top.
        int r = TunnelRadius;
        int tunnelTop = tank.LaneBottom + 4;
        double chamberFloor = h - 6;
        double entry = Math.Min(tunnelTop + 2 * r - 1, chamberFloor - 4);
        double chamberX = bx + dir * reach;
        chamberX = Math.Clamp(chamberX, tank.RowLeft((int)chamberFloor) + rx + 2, tank.RowRight((int)chamberFloor) - rx - 2);
        double half = rx / 2;

        var path = new List<(double X, double Y)>
        {
            (bx, entry),
            (bx + dir * 10, Math.Min(entry + 4, chamberFloor)),
            (chamberX - dir * half, chamberFloor),
            (chamberX, chamberFloor),
        };

        // Centre line of the tunnel sits one radius above the feet.
        void Capsule((double X, double Y) a, (double X, double Y) b, double radius)
        {
            for (int y = tunnelTop; y < h; y++)
            for (int x = 0; x < w; x++)
                if (Dist(x + 0.5, y + 0.5, a.X, a.Y - r + 1, b.X, b.Y - r + 1) <= radius && tank.Mask[x, y])
                    tunnelMask[x, y] = true;
        }
        // A little end chamber under the mound, then the slope down to the main chamber.
        Capsule(path[0], path[0], r);
        for (int i = 0; i < path.Count - 1; i++) Capsule(path[i], path[i + 1], r);
        // The chamber: a wider oval at the bottom.
        for (int y = tunnelTop; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            double nx = (x + 0.5 - chamberX) / rx, ny = (y + 0.5 - (chamberFloor - 9)) / 10;
            if (nx * nx + ny * ny <= 1 && tank.Mask[x, y] && y <= chamberFloor + 1) tunnelMask[x, y] = true;
        }

        return new Burrow
        {
            Decor = decor,
            Path = path,
            ChamberSpan = (chamberX - half, chamberX + half),
        };
    }

    private static double Dist(double px, double py, double x1, double y1, double x2, double y2)
    {
        double dx = x2 - x1, dy = y2 - y1;
        double len = dx * dx + dy * dy;
        double t = len == 0 ? 0 : Math.Clamp(((px - x1) * dx + (py - y1) * dy) / len, 0, 1);
        double cx = x1 + t * dx - px, cy = y1 + t * dy - py;
        return Math.Sqrt(cx * cx + cy * cy);
    }
}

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
    public (double Left, double Right) ChamberSpan { get; private set; }

    public const int TunnelRadius = 10;   // roomy enough for a full-size dwarf crawdad
    private const double ChamberHalfHeight = 13;

    /// <summary>The crawdad that holds this burrow, if any. It chases out anything else that comes in.</summary>
    public Shrimp? Resident { get; set; }

    public bool SameLayout(Burrow other) => ChamberSpan == other.ChamberSpan && Path.SequenceEqual(other.Path);

    /// <summary>How far a crawdad may widen the chamber on each side, in pixels.</summary>
    public const int MaxWiden = 32;
    /// <summary>Gap kept between a widened chamber and any other burrow's tunnels.</summary>
    private const int Clearance = 4;

    // Chamber geometry: an oval at the chamber floor, stretched sideways by however much it has been dug out.
    private int _owner;
    private double _chamberX, _chamberFloor, _rx, _half;
    private int _tunnelTop;
    private bool _blockedLeft, _blockedRight;
    public int WidenedLeft { get; private set; }
    public int WidenedRight { get; private set; }

    /// <summary>Whether the resident can still dig this side of the chamber out further.</summary>
    public bool CanWiden(int side) => side < 0 ? !_blockedLeft && WidenedLeft < MaxWiden : !_blockedRight && WidenedRight < MaxWiden;

    /// <summary>Scoops out a chunk of up to <paramref name="size"/> pixels at once. Returns how many it got.</summary>
    public int DigChunk(int side, int size, TankSimulation tank)
    {
        int got = 0;
        while (got < size && TryWiden(side, tank)) got++;
        return got;
    }

    /// <summary>
    /// Digs the chamber out one pixel to the left (side -1) or right (side 1). Only sideways, at the chamber's own
    /// height, and never into the glass or near another burrow. Returns false (and stops trying that side) if blocked.
    /// </summary>
    public bool TryWiden(int side, TankSimulation tank)
    {
        if (!CanWiden(side)) return false;
        int dug = side < 0 ? WidenedLeft : WidenedRight;
        double cx = _chamberX + side * (dug + 1);
        int w = tank.Width, h = tank.Height;
        int x0 = Math.Max(0, (int)(cx - _rx - 1)), x1 = Math.Min(w - 1, (int)(cx + _rx + 1));
        int y0 = Math.Max(_tunnelTop, (int)(_chamberFloor - 2 * ChamberHalfHeight - 1)), y1 = Math.Min(h - 1, (int)_chamberFloor + 1);
        var mask = tank.TunnelMask;
        var owner = tank.TunnelOwner;
        var add = new List<(int X, int Y)>();
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            if (!InOval(x, y, cx)) continue;
            // Stay clear of the glass.
            if (!tank.Mask[x, y] || x <= tank.RowLeft(y) + 2 || x >= tank.RowRight(y) - 2) return Block(side);
            if (mask[x, y]) continue;
            // Stay clear of other burrows.
            for (int yy = Math.Max(0, y - Clearance); yy <= Math.Min(h - 1, y + Clearance); yy++)
            for (int xx = Math.Max(0, x - Clearance); xx <= Math.Min(w - 1, x + Clearance); xx++)
                if (mask[xx, yy] && owner[xx, yy] != _owner) return Block(side);
            add.Add((x, y));
        }
        foreach (var (x, y) in add) { mask[x, y] = true; owner[x, y] = _owner; }
        if (side < 0) WidenedLeft++; else WidenedRight++;
        Decor.Item.BurrowWidenLeft = WidenedLeft;
        Decor.Item.BurrowWidenRight = WidenedRight;
        ChamberSpan = (_chamberX - WidenedLeft - _half, _chamberX + WidenedRight + _half);
        if (add.Count > 0) tank.TunnelVersion++;
        return true;
    }

    private bool Block(int side)
    {
        if (side < 0) _blockedLeft = true; else _blockedRight = true;
        return false;
    }

    private bool InOval(int x, int y, double cx)
    {
        double nx = (x + 0.5 - cx) / _rx, ny = (y + 0.5 - (_chamberFloor - ChamberHalfHeight + 1)) / ChamberHalfHeight;
        return nx * nx + ny * ny <= 1 && y <= _chamberFloor + 1;
    }

    /// <summary>Carves the tunnel and chamber into a tank-sized mask.</summary>
    public static Burrow Dig(PlacedDecor decor, TankSimulation tank, bool[,] tunnelMask, int owner)
    {
        int w = tank.Width, h = tank.Height;
        int bx = decor.BaseX;
        var item = decor.Item;
        int dir = item.BurrowDirection != 0 ? Math.Sign(item.BurrowDirection)
                : bx < w / 2 ? 1 : -1;               // by default the tunnel heads towards the middle of the tank
        double reach = Math.Clamp(item.BurrowLength, 0, 2) switch { 0 => 28, 2 => 74, _ => 46 };
        double rx = Math.Clamp(item.BurrowChamber, 0, 2) switch { 0 => 20, 2 => 36, _ => 28 };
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
                { tunnelMask[x, y] = true; tank.TunnelOwner[x, y] = owner; }
        }
        // A little end chamber under the mound, then the slope down to the main chamber.
        Capsule(path[0], path[0], r);
        for (int i = 0; i < path.Count - 1; i++) Capsule(path[i], path[i + 1], r);
        // The chamber: a wider oval at the bottom.
        for (int y = tunnelTop; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            double nx = (x + 0.5 - chamberX) / rx, ny = (y + 0.5 - (chamberFloor - ChamberHalfHeight + 1)) / ChamberHalfHeight;
            if (nx * nx + ny * ny <= 1 && tank.Mask[x, y] && y <= chamberFloor + 1) { tunnelMask[x, y] = true; tank.TunnelOwner[x, y] = owner; }
        }

        var burrow = new Burrow
        {
            Decor = decor,
            Path = path,
            ChamberSpan = (chamberX - half, chamberX + half),
            _owner = owner, _chamberX = chamberX, _chamberFloor = chamberFloor, _rx = rx, _half = half, _tunnelTop = tunnelTop,
        };
        // Whatever a crawdad has already dug out stays dug (as far as it still fits).
        int wantL = Math.Clamp(item.BurrowWidenLeft, 0, MaxWiden), wantR = Math.Clamp(item.BurrowWidenRight, 0, MaxWiden);
        while (burrow.WidenedLeft < wantL && burrow.TryWiden(-1, tank)) { }
        while (burrow.WidenedRight < wantR && burrow.TryWiden(1, tank)) { }
        item.BurrowWidenLeft = burrow.WidenedLeft;
        item.BurrowWidenRight = burrow.WidenedRight;
        burrow._blockedLeft = burrow._blockedRight = false;
        return burrow;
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

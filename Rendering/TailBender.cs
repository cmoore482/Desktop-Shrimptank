using Desktop_Shrimptank.Models;
using Desktop_Shrimptank.Services;
using Desktop_Shrimptank.Simulation;

namespace Desktop_Shrimptank.Rendering;

/// <summary>
/// Draws a long critter whose tail drags on the ground (the bamboo shrimp) so the tail follows the ground under it.
/// The front (legs to head) turns as one piece to the slope under the feet, like any critter. Behind the back legs
/// the tail bends along a smooth path that eases from the body line onto the real ground, measured along its length
/// so the tail never stretches: over an edge it droops down, onto a rise it lies along the slope.
/// </summary>
public static class TailBender
{
    private const int Ease = 45;       // pixels behind the back legs over which the tail eases onto the ground
    private const int EaseStart = 6;
    private const double MaxBend = 32 * Math.PI / 180;
    private const double MaxTurn = 2 * Math.PI / 180;   // most it can turn per pixel along the tail

    public static void Draw(Shrimp s, PixelSprite sprite, PixelBuffer buf, TankSimulation sim)
    {
        int w = sprite.Width, h = sprite.Height;
        int f = s.DrawFacing < 0 ? -1 : 1;
        double a = s.Tilt * Math.PI / 180, ca = Math.Cos(a), sa = Math.Sin(a);
        double ax = w / 2.0, ay = h - 0.5;                      // feet: the point the sprite turns around
        double rear = ax + s.Type.TailBendFrom;                  // source column where the tail starts to bend

        (double X, double Y) Rigid(double sx, double sy)        // sx in source columns (head to the right)
        {
            double fx = f > 0 ? sx : w - sx;
            double dx = fx - ax, dy = sy - ay;
            return (s.X + dx * ca - dy * sa, s.Y + dx * sa + dy * ca);
        }

        // ---- the tail's spine, from the back legs backwards
        int n = (int)Math.Ceiling(rear) + 2;
        var start = Rigid(rear, ay + 0.5);
        double bx = -f * ca, by = -f * sa;                       // straight on backwards along the body
        double stepX = bx >= 0 ? 1 : -1;
        var ground = new (double X, double Y)[n];
        ground[0] = (start.X, GroundAt(sim, s, start.X, start.Y));
        {
            double gx = start.X, gy = ground[0].Y;
            for (int k = 1; k < n; k++)
            {
                // walk 1 px along the ground (in small steps), so k is the distance along it
                double walked = 0;
                while (walked < 1)
                {
                    double nx = gx + stepX * 0.25, ny = GroundAt(sim, s, nx, gy);
                    walked += Math.Sqrt(0.0625 + (ny - gy) * (ny - gy));
                    gx = nx; gy = ny;
                }
                ground[k] = (gx, gy);
            }
        }
        var path = new (double X, double Y)[n];
        for (int k = 0; k < n; k++)
        {
            double t = Math.Clamp((k - EaseStart) / (double)Ease, 0, 1);
            t = t * t * (3 - 2 * t);
            double rx = start.X + k * bx, ry = start.Y + k * by;
            path[k] = (rx + (ground[k].X - rx) * t, ry + (ground[k].Y - ry) * t);
        }
        for (int it = 0; it < 4; it++)                           // round off corners: a body can't fold on a point
        {
            var sm = new (double X, double Y)[n];
            for (int i = 0; i < n; i++)
            {
                int lo = Math.Max(0, i - 16), hi = Math.Min(n - 1, i + 16);
                double sxm = 0, sym = 0;
                for (int j = lo; j <= hi; j++) { sxm += path[j].X; sym += path[j].Y; }
                sm[i] = (sxm / (hi - lo + 1), sym / (hi - lo + 1));
            }
            sm[0] = path[0];
            path = sm;
        }
        // Rebuild it 1 px per step (so the tail keeps its length) and don't let it bend more than MaxBend
        // away from the body line: a stiff tail droops over an edge, it doesn't fold straight down.
        double fwd = Math.Atan2(-by, -bx);
        var spine = new (double X, double Y)[n];
        spine[0] = path[0];
        double prevOff = 0;
        for (int k = 1; k < n; k++)
        {
            double ang = Math.Atan2(path[k - 1].Y - path[k].Y, path[k - 1].X - path[k].X);   // forward direction here
            double off = Math.IEEERemainder(ang - fwd, 2 * Math.PI);
            if (k <= EaseStart) off = 0;                                   // stay straight just behind the legs
            off = Math.Clamp(off, prevOff - MaxTurn, prevOff + MaxTurn);  // bend gradually, never kink
            off = Math.Clamp(off, -MaxBend, MaxBend);
            prevOff = off;
            ang = fwd + off;
            spine[k] = (spine[k - 1].X - Math.Cos(ang), spine[k - 1].Y - Math.Sin(ang));
        }
        path = spine;
        var len = new double[n];
        for (int i = 1; i < n; i++) len[i] = i;

        // ---- draw into a scratch layer: front rigid, tail along the spine (3x3 samples per source pixel)
        var layer = Layer;
        layer.Clear();
        var tail = TailSet;
        tail.Clear();
        void Put(int x, int y, uint col) => layer[(x, y)] = col;
        for (int sy = 0; sy < h; sy++)
        for (int sxi = 0; sxi < w; sxi++)
        {
            uint c = sprite.Pixels[sy * w + sxi];
            if ((c >> 24) == 0) continue;
            for (int q = 0; q < 9; q++)
            {
                double sx = sxi + (1 + 2 * (q % 3)) / 6.0, syy = sy + (1 + 2 * (q / 3)) / 6.0;
                double wx, wy;
                if (sx < rear)
                {
                    var (px, py, tx, ty) = Along(path, len, rear - sx);
                    double v = syy - (ay + 0.5);                 // up from the ground line (negative = up)
                    // step off the spine along its normal: "down" for forward direction (tx,ty) is f*(-ty, tx)
                    wx = px - f * ty * v; wy = py + f * tx * v;
                    if (sx >= rear - 1.5)                        // overlap the seam by a pixel so no gap shows
                    {
                        var (qx, qy) = Rigid(sx, syy);
                        Put((int)Math.Floor(qx), (int)Math.Floor(qy), c);
                    }
                }
                else (wx, wy) = Rigid(sx, syy);
                Put((int)Math.Floor(wx), (int)Math.Floor(wy), c);
                if (sx < rear - 2) tail.Add(((int)Math.Floor(wx), (int)Math.Floor(wy)));
            }
        }
        PatchGaps(layer, tail);
        foreach (var ((x, y), col) in layer) buf.Set(x, y, col);
    }

    [ThreadStatic] private static Dictionary<(int, int), uint>? _layer;
    private static Dictionary<(int, int), uint> Layer => _layer ??= new();
    [ThreadStatic] private static List<((int, int), uint)>? _adds;
    [ThreadStatic] private static HashSet<(int, int)>? _tail;
    private static HashSet<(int, int)> TailSet => _tail ??= new();

    /// <summary>
    /// Bending pulls a few pixels apart on the outside of the curve. Fill any empty pixel that is boxed in on three
    /// sides, or sits in a break in the outline, with what's around it, so no water shows through the critter.
    /// </summary>
    private static void PatchGaps(Dictionary<(int, int), uint> layer, HashSet<(int, int)> tail)
    {
        var adds = _adds ??= new();
        for (int pass = 0; pass < 2; pass++)
        {
            adds.Clear();
            foreach (var (x, y) in tail)
            {
                foreach (var (cx, cy) in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                {
                    if (layer.ContainsKey((cx, cy))) continue;
                    bool l = layer.TryGetValue((cx - 1, cy), out var cl), r = layer.TryGetValue((cx + 1, cy), out var cr);
                    bool u = layer.TryGetValue((cx, cy - 1), out var cu), d = layer.TryGetValue((cx, cy + 1), out var cd);
                    int n = (l ? 1 : 0) + (r ? 1 : 0) + (u ? 1 : 0) + (d ? 1 : 0);
                    uint? fill = null;
                    if (n >= 3)
                    {
                        // the colour most of the neighbours share
                        var opts = new List<uint>(4);
                        if (l) opts.Add(cl); if (r) opts.Add(cr); if (u) opts.Add(cu); if (d) opts.Add(cd);
                        fill = opts.GroupBy(c => c).OrderByDescending(g => g.Count()).First().Key;
                    }
                    else if (l && r && cl == cr && IsOutline(cl)) fill = cl;   // a break in the outline
                    else if (u && d && cu == cd && IsOutline(cu)) fill = cu;
                    if (fill is uint f) adds.Add(((cx, cy), f));
                }
            }
            if (adds.Count == 0) break;
            foreach (var (k, c) in adds) { layer[k] = c; tail.Add(k); }
        }
    }

    private static bool IsOutline(uint c) => (c & 0xFFFFFF) == (Palettes.Outline & 0xFFFFFF);

    /// <summary>Point on the spine `d` px behind the legs, and the unit direction pointing forward (to the head).</summary>
    private static (double X, double Y, double TX, double TY) Along((double X, double Y)[] path, double[] len, double d)
    {
        int i = 1;
        while (i < len.Length - 1 && len[i] < d) i++;
        double seg = Math.Max(1e-6, len[i] - len[i - 1]);
        double t = Math.Clamp((d - len[i - 1]) / seg, 0, 1.5);
        double x = path[i - 1].X + (path[i].X - path[i - 1].X) * t, y = path[i - 1].Y + (path[i].Y - path[i - 1].Y) * t;
        double dx = path[i - 1].X - path[i].X, dy = path[i - 1].Y - path[i].Y, m = Math.Sqrt(dx * dx + dy * dy);
        if (m < 1e-6) return (x, y, 1, 0);
        return (x, y, dx / m, dy / m);
    }

    private static double Dist((double X, double Y) p, (double X, double Y) q) =>
        Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y));

    /// <summary>Height of the ground the tail lies on at column x: a ledge near the last height, else the floor.</summary>
    private static double GroundAt(TankSimulation sim, Shrimp s, double x, double lastY)
    {
        double floor = sim.FloorY(s.Depth);
        if (!s.IsPerched) return floor;
        int ix = (int)Math.Floor(x);
        if (sim.StandSpotNear(ix, lastY, 3) is int y) return y;
        // Off the end of the ledge: the tail hangs down over the edge (steeply, but not straight down).
        return Math.Min(floor, lastY + 0.35);
    }
}

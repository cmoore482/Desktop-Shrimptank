using Desktop_Shrimptank.Models;
using Desktop_Shrimptank.Services;

namespace Desktop_Shrimptank.Rendering;

/// <summary>
/// Makes pixel-art rocks, driftwood and moss from a seed, so every piece looks a little different.
/// Plants that sway (grass, tall plants) are drawn live by <see cref="TankRenderer"/> instead.
/// </summary>
public static class DecorArt
{
    private static readonly Dictionary<(DecorKind, int), PixelSprite> Cache = new();

    public static PixelSprite? GetSprite(DecorItem item)
    {
        if (DecorInfo.IsPlant(item.Kind) || item.Kind == DecorKind.Burrow) return null;
        var key = (item.Kind, item.Seed);
        if (!Cache.TryGetValue(key, out var sprite))
        {
            var rng = new Random(item.Seed);
            sprite = item.Kind switch
            {
                DecorKind.Rock => Rock(rng),
                DecorKind.Driftwood => Driftwood(rng),
                DecorKind.LargeLog => LargeLog(rng),
                DecorKind.StoneTower => StoneTower(rng),
                DecorKind.Spiderwood => Spiderwood(rng),
                DecorKind.ClayHut => ClayHut(rng),
                DecorKind.Bonsai => Bonsai(rng),
                _ => Moss(rng),
            };
            Cache[key] = sprite;
        }
        return sprite;
    }

    /// <summary>Fills a shape mask with 3 shades (light top-left, dark bottom-right) and a dark outline.</summary>
    private static PixelSprite Shade(bool[,] mask, uint light, uint mid, uint dark, int seed, double speckle = 0.08)
    {
        int w = mask.GetLength(0), h = mask.GetLength(1);
        var px = new uint[w * h];
        bool In(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && mask[x, y];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            if (!mask[x, y]) continue;
            bool edge = !In(x - 1, y) || !In(x + 1, y) || !In(x, y - 1) || !In(x, y + 1);
            uint c;
            if (edge) c = Palettes.Outline;
            else if (!In(x, y - 2) || !In(x - 2, y)) c = light;          // lit from the top-left
            else if (!In(x, y + 2) || !In(x + 3, y)) c = dark;           // shadow bottom-right
            else c = mid;
            if (!edge && PixelBuffer.Hash(x, y, seed) < speckle) c = c == light ? mid : dark;
            px[y * w + x] = c;
        }
        return new PixelSprite(w, h, px);
    }

    private static PixelSprite Rock(Random rng)
    {
        int w = rng.Next(34, 56), h = rng.Next(18, 30);
        var mask = new bool[w, h];
        double bumpA = rng.NextDouble() * 6, bumpB = rng.NextDouble() * 6;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            double nx = (x - w / 2.0 + 0.5) / (w / 2.0);
            double ny = (y - h + 0.5) / h; // flat bottom, round top
            double wobble = 1 + 0.12 * Math.Sin(nx * 4 + bumpA) + 0.08 * Math.Sin(nx * 9 + bumpB);
            mask[x, y] = nx * nx + ny * ny <= wobble * wobble * 0.98;
        }
        uint[][] tones =
        {
            new[] { 0xFFB9B4C2u, 0xFF8A8496u, 0xFF5E5868u },
            new[] { 0xFFC2A98Cu, 0xFF94785Eu, 0xFF664E3Eu },
            new[] { 0xFF8E9AA6u, 0xFF636E7Cu, 0xFF434A58u },
        };
        var t = tones[rng.Next(tones.Length)];
        return Shade(mask, t[0], t[1], t[2], rng.Next());
    }

    private static PixelSprite Driftwood(Random rng)
    {
        int w = rng.Next(70, 100), h = rng.Next(26, 36);
        var mask = new bool[w, h];
        bool leftHigh = rng.Next(2) == 0;
        // A thick trunk lying at an angle, plus one branch.
        var trunk = leftHigh ? (x1: 3.0, y1: 5.0, x2: w - 4.0, y2: h - 4.0) : (x1: 3.0, y1: h - 4.0, x2: w - 4.0, y2: 5.0);
        double bx = w * (0.35 + rng.NextDouble() * 0.3);
        double by = trunk.y1 + (trunk.y2 - trunk.y1) * (bx - trunk.x1) / (trunk.x2 - trunk.x1);
        var branch = (x1: bx, y1: by, x2: bx + (leftHigh ? 10 : -10), y2: 2.0);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            double r = 4.2 - 1.6 * Math.Abs(x - w / 2.0) / w;
            mask[x, y] = DistToSegment(x, y, trunk) <= r || DistToSegment(x, y, branch) <= 2.0;
        }
        return Shade(mask, 0xFFB07848, 0xFF7E5232, 0xFF54341F, rng.Next(), 0.2);
    }

    private static PixelSprite Moss(Random rng)
    {
        int w = rng.Next(22, 32), h = rng.Next(11, 16);
        var mask = new bool[w, h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            double nx = (x - w / 2.0 + 0.5) / (w / 2.0), ny = (y - h + 0.5) / h;
            double fuzz = PixelBuffer.Hash(x, y, w) * 0.25;
            mask[x, y] = nx * nx + ny * ny <= 0.85 + fuzz;
        }
        return Shade(mask, 0xFF9CE07A, 0xFF4FAA4A, 0xFF2C6E3A, rng.Next(), 0.3);
    }

    /// <summary>A big log lying flat: a wide, level platform to put huts, moss and plants on.</summary>
    private static PixelSprite LargeLog(Random rng)
    {
        int w = rng.Next(100, 140), h = rng.Next(18, 24);
        var mask = new bool[w, h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            double ny = (y + 0.5 - h / 2.0) / (h / 2.0);
            double end = Math.Min(x, w - 1 - x); // rounded ends
            double r = end < 4 ? Math.Sqrt(Math.Max(0, 1 - Math.Pow((4 - end) / 4.0, 2))) : 1;
            mask[x, y] = Math.Abs(ny) <= r && !(x > w * 0.75 && x < w * 0.75 + 3 && y < 2); // little knot notch
        }
        var s = Shade(mask, 0xFFB07848, 0xFF7E5232, 0xFF54341F, rng.Next(), 0.1);
        // Bark grain: broken horizontal lines.
        for (int y = 4; y < h - 3; y += 4)
        for (int x = 3; x < w - 3; x++)
            if (PixelBuffer.Hash(x / 5, y, w) < 0.55 && s.Pixels[y * w + x] != Palettes.Outline) s.Pixels[y * w + x] = 0xFF54341F;
        // Cut end showing rings.
        for (int y = 2; y < h - 2; y++)
        for (int x = w - 6; x < w - 2; x++)
            if (mask[x, y] && s.Pixels[y * w + x] != Palettes.Outline)
                s.Pixels[y * w + x] = ((x + y) % 3 == 0) ? 0xFFB07848 : 0xFFE0B080;
        return s;
    }

    /// <summary>Flat stones stacked into a tower, each one a ledge to stand on.</summary>
    private static PixelSprite StoneTower(Random rng)
    {
        int stones = rng.Next(3, 6);
        int w = 40, h = 0;
        var slabs = new List<(int x, int y, int w, int h)>();
        int y0 = 0;
        for (int i = 0; i < stones; i++)
        {
            int sw = rng.Next(20, 38) - i * 2, sh = rng.Next(7, 11);
            slabs.Add((w / 2 - sw / 2 + rng.Next(-3, 4), y0, sw, sh));
            y0 += sh - 1;
        }
        h = y0 + 1;
        var mask = new bool[w, h];
        // Slabs were listed bottom-first; flip so the first is at the bottom.
        foreach (var sl in slabs)
        {
            int top = h - sl.y - sl.h;
            for (int y = 0; y < sl.h; y++)
            for (int x = 0; x < sl.w; x++)
            {
                double nx = (x + 0.5 - sl.w / 2.0) / (sl.w / 2.0), ny = (y + 0.5 - sl.h / 2.0) / (sl.h / 2.0);
                if (nx * nx * nx * nx + ny * ny * ny * ny <= 1) { int px = sl.x + x, py = top + y; if (px >= 0 && px < w && py >= 0) mask[px, py] = true; }
            }
        }
        var s = Shade(mask, 0xFFB9B4C2, 0xFF8A8496, 0xFF5E5868, rng.Next(), 0.1);
        // Dark seams between slabs.
        foreach (var sl in slabs.Skip(1))
        {
            int seam = h - sl.y - 1;
            for (int x = 0; x < w; x++) if (seam >= 0 && seam < h && mask[x, seam]) s.Pixels[seam * w + x] = Palettes.Outline;
        }
        return s;
    }

    /// <summary>Tall, thin branching wood with perches at different heights.</summary>
    private static PixelSprite Spiderwood(Random rng)
    {
        int w = rng.Next(44, 64), h = rng.Next(60, 86);
        var mask = new bool[w, h];
        var segs = new List<(double x1, double y1, double x2, double y2, double r)>();
        void Branch(double x, double y, double angle, double len, double r, int depth)
        {
            double x2 = x + Math.Cos(angle) * len, y2 = y - Math.Sin(angle) * len;
            segs.Add((x, y, x2, y2, r));
            if (depth == 0) return;
            Branch(x2, y2, angle + 0.5 + rng.NextDouble() * 0.4, len * 0.65, Math.Max(1, r - 0.6), depth - 1);
            Branch(x2, y2, angle - 0.5 - rng.NextDouble() * 0.4, len * 0.7, Math.Max(1, r - 0.6), depth - 1);
        }
        Branch(w / 2.0, h - 1, Math.PI / 2 + (rng.NextDouble() - 0.5) * 0.3, h * 0.42, 2.6, 2);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
            foreach (var sg in segs)
                if (DistToSegment(x, y, (sg.x1, sg.y1, sg.x2, sg.y2)) <= sg.r) { mask[x, y] = true; break; }
        return Shade(mask, 0xFFD8B080, 0xFFA87A4E, 0xFF6E4A30, rng.Next(), 0.15);
    }

    /// <summary>
    /// An aquarium bonsai: a twisting driftwood trunk with a few branches, each ending in a flat-topped
    /// pad of moss that critters can stand on.
    /// </summary>
    private static PixelSprite Bonsai(Random rng)
    {
        int w = rng.Next(70, 92), h = rng.Next(64, 82);
        var segs = new List<(double x1, double y1, double x2, double y2, double r)>();
        var pads = new List<(double x, double y, double rx, double ry)>();

        // Trunk: a gentle S-curve up from a flared base.
        double cx = w / 2.0 + (rng.NextDouble() - 0.5) * 8;
        double lean = (rng.Next(2) == 0 ? -1 : 1) * (6 + rng.NextDouble() * 6);
        var trunk = new List<(double x, double y)>();
        int steps = 6;
        double topY = h * 0.3;
        for (int i = 0; i <= steps; i++)
        {
            double t = i / (double)steps;
            double x = cx + Math.Sin(t * Math.PI * 1.3) * lean;
            trunk.Add((x, h - 1 - t * (h - 1 - topY)));
        }
        for (int i = 0; i < steps; i++)
        {
            double r = 4.2 - 2.2 * i / steps;
            segs.Add((trunk[i].x, trunk[i].y, trunk[i + 1].x, trunk[i + 1].y, r));
        }
        // Roots spreading at the base.
        segs.Add((cx, h - 2, cx - 11, h - 1, 2.0));
        segs.Add((cx, h - 2, cx + 10, h - 1, 2.0));

        // The crown pad on top, then 2 or 3 side branches at different heights, alternating sides.
        var top = trunk[^1];
        pads.Add((top.x, top.y - 3, 15 + rng.NextDouble() * 4, 7));
        int branches = rng.Next(2, 4);
        int side = lean > 0 ? -1 : 1;
        for (int b = 0; b < branches; b++)
        {
            double t = 0.38 + b * (0.42 / branches) + rng.NextDouble() * 0.05;
            int idx = Math.Clamp((int)(t * steps), 1, steps - 1);
            var from = trunk[idx];
            double reach = 16 + rng.NextDouble() * 8;
            double tx = Math.Clamp(from.x + side * reach, 13, w - 14);
            double ty = from.y - 6 - rng.NextDouble() * 4;
            double mx = (from.x + tx) / 2, my = from.y - 1;
            segs.Add((from.x, from.y, mx, my, 2.0));
            segs.Add((mx, my, tx, ty, 1.5));
            pads.Add((tx, ty - 2, 11 + rng.NextDouble() * 3, 5.5));
            side = -side;
        }

        var wood = new bool[w, h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
            foreach (var sg in segs)
                if (DistToSegment(x + 0.5, y + 0.5, (sg.x1, sg.y1, sg.x2, sg.y2)) <= sg.r) { wood[x, y] = true; break; }
        var s = Shade(wood, 0xFFC89A6A, 0xFF8E6440, 0xFF5A3C28, rng.Next(), 0.18);

        // Moss pads: domed tops, flat-ish undersides, fuzzy edges.
        var moss = new bool[w, h];
        foreach (var p in pads)
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double nx = (x + 0.5 - p.x) / p.rx;
                double ny = (y + 0.5 - p.y) / (y + 0.5 < p.y ? p.ry : p.ry * 0.45);
                double fuzz = PixelBuffer.Hash(x, y, w + h) * 0.22;
                if (nx * nx + ny * ny <= 0.86 + fuzz) moss[x, y] = true;
            }
        var m = Shade(moss, 0xFF9CE07A, 0xFF4FAA4A, 0xFF2C6E3A, rng.Next(), 0.3);
        for (int i = 0; i < s.Pixels.Length; i++)
            if ((m.Pixels[i] >> 24) != 0) s.Pixels[i] = m.Pixels[i];
        return s;
    }

    /// <summary>Little clay huts: a dome, a tower with a pointy roof, or a double dome. All have a door.</summary>
    private static PixelSprite ClayHut(Random rng)
    {
        int style = rng.Next(3);
        int w, h;
        bool[,] mask;
        var doors = new List<(int cx, int w, int h)>();
        var windows = new List<(int x, int y)>();
        if (style == 0)
        {
            w = rng.Next(28, 36); h = rng.Next(20, 26);
            mask = new bool[w, h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                double nx = (x + 0.5 - w / 2.0) / (w / 2.0), ny = (y + 0.5 - h) / h;
                mask[x, y] = nx * nx + ny * ny <= 1;
            }
            doors.Add((w / 2, 8, 10));
            windows.Add((w / 2 + 8, h - 15));
        }
        else if (style == 1)
        {
            w = rng.Next(22, 28); h = rng.Next(32, 40);
            mask = new bool[w, h];
            int roofH = 12, bodyL = 3, bodyR = w - 4;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                if (y < roofH) { double half = (y + 1) / (double)roofH * (w / 2.0); mask[x, y] = Math.Abs(x + 0.5 - w / 2.0) <= half; }
                else mask[x, y] = x >= bodyL && x <= bodyR;
            }
            doors.Add((w / 2, 7, 10));
            windows.Add((w / 2, roofH + 5));
        }
        else
        {
            w = rng.Next(40, 48); h = rng.Next(20, 24);
            mask = new bool[w, h];
            double c1 = w * 0.32, c2 = w * 0.72, r1 = w * 0.32, r2 = w * 0.26;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                double a = Math.Pow((x + 0.5 - c1) / r1, 2) + Math.Pow((y + 0.5 - h) / h, 2);
                double b = Math.Pow((x + 0.5 - c2) / r2, 2) + Math.Pow((y + 0.5 - h) / (h * 0.75), 2);
                mask[x, y] = a <= 1 || b <= 1;
            }
            doors.Add(((int)c1, 8, 10));
            windows.Add(((int)c2, h - 9));
        }

        uint[][] clays =
        {
            new[] { 0xFFE8A070u, 0xFFC87048u, 0xFF8F4A30u },
            new[] { 0xFFF0C890u, 0xFFD09A60u, 0xFF9A6A3Cu },
            new[] { 0xFFD89070u, 0xFFA85C48u, 0xFF6E3A30u },
        };
        var t = clays[rng.Next(clays.Length)];
        var s = Shade(mask, t[0], t[1], t[2], rng.Next(), 0.05);

        // Mud-brick lines.
        for (int y = 3; y < h - 1; y += 5)
        for (int x = 0; x < w; x++)
            if (mask[x, y] && s.Pixels[y * w + x] != Palettes.Outline && PixelBuffer.Hash(x / 4 + y, y, 9) < 0.5)
                s.Pixels[y * w + x] = t[2];

        const uint Inside = 0xFF22141C;
        foreach (var d in doors)
        {
            // Arched doorway: dark inside with an outline.
            for (int y = h - d.h; y < h; y++)
            for (int x = d.cx - d.w / 2; x < d.cx + d.w / 2; x++)
            {
                double nx = (x + 0.5 - d.cx) / (d.w / 2.0);
                double archTop = h - d.h + (1 - Math.Sqrt(Math.Max(0, 1 - nx * nx))) * 4;
                if (y < archTop || x < 0 || x >= w) continue;
                bool edge = y < archTop + 1 || Math.Abs(nx) > 0.75;
                s.Pixels[y * w + x] = edge ? Palettes.Outline : Inside;
            }
        }
        foreach (var (wx, wy) in windows)
            for (int y = wy - 1; y <= wy + 1; y++)
            for (int x = wx - 1; x <= wx + 1; x++)
                if (x >= 0 && x < w && y >= 0 && y < h && mask[x, y])
                    s.Pixels[y * w + x] = (x == wx && y == wy) ? Inside : Palettes.Outline;

        return new PixelSprite(w, h, s.Pixels) { DoorX = doors[0].cx };
    }

    private static double DistToSegment(double px, double py, (double x1, double y1, double x2, double y2) s)
    {
        double dx = s.x2 - s.x1, dy = s.y2 - s.y1;
        double t = Math.Clamp(((px - s.x1) * dx + (py - s.y1) * dy) / (dx * dx + dy * dy), 0, 1);
        double cx = s.x1 + t * dx - px, cy = s.y1 + t * dy - py;
        return Math.Sqrt(cx * cx + cy * cy);
    }
}

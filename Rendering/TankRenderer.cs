using Desktop_Shrimptank.Models;
using Desktop_Shrimptank.Services;
using Desktop_Shrimptank.Simulation;

namespace Desktop_Shrimptank.Rendering;

/// <summary>Paints one frame of the tank, back to front, into a <see cref="PixelBuffer"/>.</summary>
public static class TankRenderer
{
    private const uint PlantDark = 0xFF1F5A3A, PlantMid = 0xFF3FAE5C, PlantLight = 0xFF8EDC7A;

    // 4x4 ordered-dither pattern: gives the water gradient a hand-pixelled look.
    private static readonly double[] Bayer =
    {
        0 / 16.0, 8 / 16.0, 2 / 16.0, 10 / 16.0,
        12 / 16.0, 4 / 16.0, 14 / 16.0, 6 / 16.0,
        3 / 16.0, 11 / 16.0, 1 / 16.0, 9 / 16.0,
        15 / 16.0, 7 / 16.0, 13 / 16.0, 5 / 16.0,
    };

    /// <summary>
    /// Paints one frame. Everything that never moves (water, substrate, tunnels, rocks, wood, huts)
    /// is painted once into <paramref name="cache"/> and copied in; only moving things are drawn each frame.
    /// </summary>
    public static void Render(TankSimulation sim, PixelBuffer buf, RenderCache cache)
    {
        if (cache.Background is null || cache.Background.Length != buf.Pixels.Length || cache.TunnelVersion != sim.TunnelVersion)
        {
            BuildStaticLayer(sim, buf, cache);
            cache.TunnelVersion = sim.TunnelVersion;
        }
        Array.Copy(cache.Background!, buf.Pixels, buf.Pixels.Length);

        buf.Clip = cache.InsideGlass;
        DrawBackPlants(sim, buf, cache);
        if (sim.Config.Ripples) DrawSurfaceRipple(sim, buf);
        if (sim.Config.LightRays) DrawLightRays(sim, buf);
        if (sim.Config.Caustics) DrawCaustics(sim, buf);
        if (sim.Config.Particles) DrawParticles(sim, buf);
        if (sim.HasCurrent) DrawCurrentStreaks(sim, buf);

        // Sort once into reusable lists (no allocations per frame).
        var burrowed = cache.Burrowed; burrowed.Clear();
        var back = cache.Back; back.Clear();
        var front = cache.Front; front.Clear();
        foreach (var s in sim.Shrimp)
        {
            if (s.IsHidden) continue;
            if (s.InBurrow) burrowed.Add(s);
            else if (s.IsOnFloor && s.Depth < 0.35) back.Add(s);
            else front.Add(s);
        }
        back.Sort(cache.ByDepth);
        front.Sort(cache.ByDepth);
        // Riders sit on top of their host, so they go last.
        for (int i = 0, n = front.Count; i < n; i++)
            if (front[i].RidingOn is not null) { var r = front[i]; front.RemoveAt(i); front.Add(r); i--; n--; }

        // Critters down a burrow are seen through the soil: only the parts inside the tunnel show.
        if (burrowed.Count > 0)
        {
            buf.Clip = cache.InsideTunnels;
            foreach (var s in burrowed) DrawShrimp(s, buf, sim);
            var dust = Palettes.Substrate(sim.Config.Substrate).Mid;
            foreach (var d in sim.DigDust) buf.BlendAlpha((int)d.X, (int)d.Y, dust & 0xFFFFFF, Math.Min(1, d.Life * 1.6));
            buf.Clip = cache.InsideGlass;
        }

        // Critters near the back glass can be hidden behind plants; everyone else is in front of them.
        // (Rocks, wood and huts are in the background layer, so critters are always in front of those.)
        foreach (var s in back) DrawShrimp(s, buf, sim);

        foreach (var d in sim.Decor)
        {
            switch (d.Item.Kind)
            {
                case DecorKind.Grass: DrawGrass(sim, buf, d); break;
                case DecorKind.TallPlant: DrawStemPlant(sim, buf, d, PlantMid, PlantLight, PlantMid, PlantLight); break;
                case DecorKind.RedStem: DrawStemPlant(sim, buf, d, 0xFF8A8A3A, 0xFFB8A848, 0xFFE0485A, 0xFFFF8A9A); break;
                case DecorKind.JavaFern: DrawJavaFern(sim, buf, d); break;
            }
        }
        foreach (var d in sim.Decor) if (d.Item.Kind == DecorKind.Carpet) DrawCarpet(sim, buf, d);

        if (sim.Cucumber is { } cucumber) DrawCucumber(cucumber, buf);
        foreach (var f in sim.Food) DrawFood(f, buf, sim);
        foreach (var s in front) DrawShrimp(s, buf, sim);
        DrawCrumbs(sim, buf);
        foreach (var d in sim.Decor) if (d.Item.Kind == DecorKind.Duckweed) DrawDuckweed(sim, buf, d);
        foreach (var b in sim.Bubbles) DrawBubble(b, buf);
        if (sim.HasCurrent) DrawWaveMaker(sim, buf);

        // Everything that moved or was drawn this frame takes on the water's colour and light too.
        {
            var px = buf.Pixels; var bg = cache.Background!; var ins = cache.InsideGlass!; int bw = buf.Width;
            for (int i = 0; i < px.Length; i++)
                if (ins[i] && px[i] != bg[i]) px[i] = Tint(px[i], i / bw, cache.RowTint);
        }
        // An almond leaf stains the water a little tea-coloured.
        if (sim.HasAlmondLeaf)
        {
            var leaf = sim.Food.First(f => f.Kind == FoodKind.AlmondLeaf);
            double a = 0.09 * Math.Clamp(leaf.Amount / leaf.Full * 2, 0, 1);
            var px = buf.Pixels; var ins = cache.InsideGlass!;
            for (int i = 0; i < px.Length; i++)
                if (ins[i]) px[i] = PixelBuffer.Lerp(px[i], 0xFF8A5A2A, a);
        }
        buf.Clip = null;
        foreach (int i in cache.GlassOutline) buf.Pixels[i] = Palettes.Outline;
        foreach (var (i, alpha) in cache.GlassShine) buf.BlendAlpha(i % buf.Width, i / buf.Width, 0xFFFFFF, alpha);
    }

    /// <summary>Paints the parts of the tank that don't move, and works out the glass and tunnel masks.</summary>
    private static void BuildStaticLayer(TankSimulation sim, PixelBuffer buf, RenderCache cache)
    {
        int w = sim.Width, h = sim.Height;
        buf.Clip = null;
        buf.Clear();
        DrawWater(sim, buf);
        var waterOnly = (uint[])buf.Pixels.Clone();
        BuildTint(sim, cache);
        DrawSubstrate(sim, buf);
        if (sim.HasBurrows) DrawBurrows(sim, buf);
        foreach (var d in sim.Decor)
            if (d.Sprite is not null) buf.DrawSprite(d.Sprite, d.Left, d.Top, false);

        var m = sim.Mask;
        var inside = new bool[w * h];
        var tunnels = new bool[w * h];
        cache.GlassOutline.Clear();
        cache.GlassShine.Clear();
        bool In(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && m[x, y];
        int rim = sim.RimY;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int i = y * w + x;
            if (!m[x, y]) { buf.Pixels[i] = 0; continue; } // outside the glass is see-through
            inside[i] = true;
            if (buf.Pixels[i] != waterOnly[i]) buf.Pixels[i] = Tint(buf.Pixels[i], y, cache.RowTint);   // soil, rocks, wood
            tunnels[i] = y < sim.SubstrateTop + 2 || sim.TunnelMask[x, y];
            if (!In(x - 1, y) || !In(x + 1, y) || !In(x, y + 1) || y == rim) cache.GlassOutline.Add(i);
        }
        // Light catching the rim and the left side of the glass.
        for (int x = 0; x < w; x++)
            if (In(x, rim + 1) && In(x - 1, rim + 1) && In(x + 1, rim + 1)) cache.GlassShine.Add(((rim + 1) * w + x, 0.35));
        for (int y = rim + 2; y < h - 3; y++)
        {
            int l = sim.RowLeft(y);
            cache.GlassShine.Add((y * w + l + 1, 0.3));
            if (y > rim + 6 && y < rim + 30) cache.GlassShine.Add((y * w + l + 3, 0.25));
        }

        var isWater = new bool[w * h];
        for (int i = 0; i < isWater.Length; i++) isWater[i] = inside[i] && buf.Pixels[i] == waterOnly[i] && i / w < sim.SubstrateTop;
        cache.IsWater = isWater;
        cache.InsideGlass = inside;
        cache.InsideTunnels = tunnels;
        cache.Background = (uint[])buf.Pixels.Clone();
    }

    private static void DrawSurfaceRipple(TankSimulation sim, PixelBuffer buf)
    {
        double t = sim.Time;
        for (int x = 0; x < sim.Width; x++)
        {
            int wave = Math.Sin(x * 0.25 + t * 2) > 0.6 ? 1 : 0;
            buf.BlendAlpha(x, sim.WaterTop + wave, 0xEBF8FF, 0.85);
            if (Math.Sin(x * 0.31 - t * 2.3) > 0.5) buf.BlendAlpha(x, sim.WaterTop + wave + 1, 0xFFFFFF, 0.4);   // glints just under the surface
        }
    }

    /// <summary>
    /// Dim plant silhouettes far behind everything, swaying gently, so the water has depth (like the showcases).
    /// </summary>
    private static void DrawBackPlants(TankSimulation sim, PixelBuffer buf, RenderCache cache)
    {
        var water = cache.IsWater; if (water is null) return;
        int w = sim.Width, floor = sim.SubstrateTop, span = floor - sim.WaterTop;
        int n = Math.Max(3, w / 45);
        double t = sim.Time;
        uint[] cols = { 0x2F6E52, 0x2A5E4A, 0x37795A };
        for (int i = 0; i < n; i++)
        {
            double px = PixelBuffer.Hash(i, 1, 77) * w;
            int hgt = (int)((0.35 + 0.4 * PixelBuffer.Hash(i, 2, 77)) * span);
            double phase = PixelBuffer.Hash(i, 3, 77) * 6;
            uint col = cols[(int)(PixelBuffer.Hash(i, 4, 77) * 3) % 3];
            void Put(int x, int y, double a)
            {
                if ((uint)x < (uint)w && (uint)y < (uint)sim.Height && water[y * w + x]) buf.BlendAlpha(x, y, col, a);
            }
            for (int y = 0; y < hgt; y++)
            {
                int yy = floor - y;
                double sway = Math.Sin(t * 1.1 + phase + y * 0.07) * Math.Pow(y / (double)hgt, 1.5) * 4;
                int x = (int)(px + sway);
                Put(x, yy, 0.6); Put(x + 1, yy, 0.6);
                if (y % 6 == 3)
                    for (int k = 1; k < 5; k++) { Put(x - k, yy - k / 2, 0.5); Put(x + 1 + k, yy - k / 2, 0.5); }
            }
        }
    }

    /// <summary>
    /// Works out how the water colours what's in it, row by row: a cast of the water's hue, and less light
    /// the deeper (and darker) the water gets, so pink water makes everything rosy and night water dims it.
    /// </summary>
    private static void BuildTint(TankSimulation sim, RenderCache cache)
    {
        var water = Palettes.Water(sim.Config.Water);
        int h = sim.Height;
        if (cache.RowTint.Length != h * 3) cache.RowTint = new float[h * 3];
        static double Lum(uint c) => (((c >> 16) & 255) * 0.3 + ((c >> 8) & 255) * 0.59 + (c & 255) * 0.11) / 255.0;
        double topLum = Math.Max(0.05, Lum(water.Top));
        const double cast = 0.3;
        for (int y = 0; y < h; y++)
        {
            double t = Math.Clamp((y - sim.WaterTop) / (double)(h - sim.WaterTop), 0, 1);
            uint wc = PixelBuffer.Lerp(water.Top, water.Bottom, t);
            double lum = Math.Max(0.05, Lum(wc));
            double bright = 1 - 0.45 * (1 - Math.Min(1, lum / topLum)) - 0.1 * (1 - topLum);
            for (int ch = 0; ch < 3; ch++)
            {
                double v = ((wc >> (16 - 8 * ch)) & 255) / 255.0 / lum;   // the water's hue, at even brightness
                cache.RowTint[y * 3 + ch] = (float)((1 - cast + cast * v) * bright);
            }
        }
    }

    private static uint Tint(uint c, int y, float[] rowTint)
    {
        if ((uint)(y * 3 + 2) >= (uint)rowTint.Length) return c;
        int r = (int)(((c >> 16) & 255) * rowTint[y * 3]), g = (int)(((c >> 8) & 255) * rowTint[y * 3 + 1]), b = (int)((c & 255) * rowTint[y * 3 + 2]);
        return (c & 0xFF000000) | ((uint)Math.Min(255, r) << 16) | ((uint)Math.Min(255, g) << 8) | (uint)Math.Min(255, b);
    }

    private static void DrawWater(TankSimulation sim, PixelBuffer buf)
    {
        var water = Palettes.Water(sim.Config.Water);
        const int bands = 7;
        for (int y = sim.WaterTop; y < sim.Height; y++)
        {
            double t = (y - sim.WaterTop) / (double)(sim.Height - sim.WaterTop);
            for (int x = 0; x < sim.Width; x++)
            {
                double dithered = Math.Floor(t * bands + Bayer[(y & 3) * 4 + (x & 3)]) / bands;
                buf.Set(x, y, PixelBuffer.Lerp(water.Top, water.Bottom, dithered));
            }
        }
    }

    private static void DrawLightRays(TankSimulation sim, PixelBuffer buf)
    {
        double t = sim.Time, scale = Math.Max(1, sim.Width / 250.0);
        int top = sim.WaterTop + 1, floor = sim.SubstrateTop;
        for (int k = 0; k < 4; k++)
        {
            double x0 = (k * sim.Width / 3.4 + 8 * scale * Math.Sin(t * 0.4 + k)) % (sim.Width + 30 * scale) - 15 * scale;
            double wid = (6 + 3 * Math.Sin(t * 0.7 + k * 2)) * scale;
            for (int y = top; y < floor; y++)
            {
                double depth = (y - top) / (double)(floor - top);
                double xs = x0 + (y - top) * 0.45;
                for (int x = (int)(xs - wid); x <= (int)(xs + wid); x++)
                {
                    double f = 1 - Math.Abs(x - xs) / wid;
                    if (f > 0 && f * (1 - depth) > Bayer[(y & 3) * 4 + (x & 3)]) buf.BlendAlpha(x, y, 0xDCF5FF, 0.12 * f + 0.04);
                }
            }
        }
    }

    /// <summary>Soft patches of light that wander over the top of the substrate.</summary>
    private static void DrawCaustics(TankSimulation sim, PixelBuffer buf)
    {
        double t = sim.Time;
        for (int y = sim.SubstrateTop; y < sim.SubstrateTop + 6 && y < sim.Height; y++)
        for (int x = 0; x < sim.Width; x++)
        {
            double v = Math.Sin(x * 0.21 + t * 1.3) + Math.Sin(x * 0.09 - t * 0.8 + y) + Math.Sin((x + y * 3) * 0.13 + t * 0.6);
            if (v > 1.6) buf.BlendAlpha(x, y, 0xFFFFFF, Math.Min(0.3, (v - 1.6) * 0.35) * (1 - (y - sim.SubstrateTop) / 6.0));
        }
    }

    /// <summary>Little specks of drifting matter, each slowly sinking and swaying.</summary>
    private static void DrawParticles(TankSimulation sim, PixelBuffer buf)
    {
        int n = sim.Width * sim.Height / 900;
        double span = sim.SubstrateTop - sim.WaterTop - 2;
        for (int i = 0; i < n; i++)
        {
            double h1 = PixelBuffer.Hash(i, 1, 41), h2 = PixelBuffer.Hash(i, 2, 41), h3 = PixelBuffer.Hash(i, 3, 41);
            double y = sim.WaterTop + 2 + ((h2 * span + sim.Time * (0.6 + h3 * 1.2)) % span);
            double x = h1 * sim.Width + Math.Sin(sim.Time * (0.3 + h3 * 0.4) + i) * 3 + sim.CurrentVX(h1 * sim.Width, y) * 0.3;
            buf.BlendAlpha((int)x, (int)y, h3 > 0.5 ? 0xFFFFFFu : 0xC8B890u, 0.25 + h3 * 0.25);
        }
    }

    private static void DrawSubstrate(TankSimulation sim, PixelBuffer buf)
    {
        var sub = Palettes.Substrate(sim.Config.Substrate);
        int w = sim.Width, h = sim.Height;
        var tops = new int[w];
        for (int x = 0; x < w; x++)
        {
            int bump = (int)(PixelBuffer.Hash(x / 3, 0, 7) * 3) - 1;
            int top = sim.SubstrateTop + bump; tops[x] = top;
            for (int y = top; y < h; y++)
            {
                uint c;
                if (y == top) c = Palettes.Outline;
                else if (y == top + 1) c = sub.Light;
                else if (sim.HasBurrows && y > sim.LaneBottom + 1)
                {
                    // Ant-farm cross-section: wavy layers of soil with a few pebbles.
                    int layer = (y + (int)(Math.Sin(x * 0.07) * 2) - sim.LaneBottom) / 6;
                    double n = PixelBuffer.Hash(x / 2, y / 2, 11);
                    uint baseC = layer % 3 == 0 ? sub.Mid : PixelBuffer.Lerp(sub.Mid, sub.Dark, layer % 3 == 1 ? 0.45 : 0.25);
                    c = n < 0.06 ? sub.Light : n > 0.9 ? sub.Dark : baseC;
                }
                else c = PixelBuffer.Lerp(sub.Mid, sub.Dark, 0.35 + 0.4 * (y - top) / Math.Max(1.0, h - top));   // shadow between the stones
                buf.Set(x, y, c);
            }
        }
        // Shaded pebbles, lit from the top left, painted back to front (the showcase gravel).
        int bottom = sim.HasBurrows ? Math.Min(h, sim.LaneBottom + 2) : h;
        if (bottom <= sim.SubstrateTop) return;
        bool fine = sub.Name.Contains("sand", StringComparison.OrdinalIgnoreCase);
        bool soil = sub.Name == "Aquasoil";
        double rMin = fine ? 0.7 : soil ? 0.9 : 1.2, rMax = fine ? 1.3 : soil ? 1.6 : 2.8;
        int count = (int)(w * (bottom - sim.SubstrateTop) / (fine ? 2.2 : soil ? 3.0 : 5.0));
        var rng = new Random(1234 + w * 7 + h);
        uint[] tones = { sub.Light, sub.Mid, sub.Dark, PixelBuffer.Lerp(sub.Light, sub.Mid, 0.5), PixelBuffer.Lerp(sub.Mid, sub.Dark, 0.5), sub.Mid };
        var stones = new (double X, double Y, double Rx, double Ry, uint C)[count];
        for (int i = 0; i < count; i++)
        {
            double rx = rMin + rng.NextDouble() * (rMax - rMin);
            double ry = soil ? rx * (0.85 + rng.NextDouble() * 0.2) : rx * (0.6 + rng.NextDouble() * 0.25);
            stones[i] = (rng.NextDouble() * w, sim.SubstrateTop + rng.NextDouble() * (bottom - sim.SubstrateTop + 1), rx, ry, tones[rng.Next(tones.Length)]);
        }
        Array.Sort(stones, (a, b) => a.Y.CompareTo(b.Y));
        const double lx = -0.45, ly = -0.75, lz = 0.5; double ln = Math.Sqrt(lx * lx + ly * ly + lz * lz);
        foreach (var (cx, cy, rx, ry, c) in stones)
        {
            uint[] ramp = { PixelBuffer.Lerp(c, 0xFF1E1814, 0.55), PixelBuffer.Lerp(c, 0xFF1E1814, 0.3), c, PixelBuffer.Lerp(c, 0xFFFFFAEB, 0.25) };
            for (int y = (int)Math.Floor(cy - ry); y <= (int)Math.Ceiling(cy + ry); y++)
            for (int x = (int)Math.Floor(cx - rx); x <= (int)Math.Ceiling(cx + rx); x++)
            {
                if ((uint)x >= (uint)w || y >= bottom) continue;
                if (y <= tops[x] + 1) continue;                       // keep the clean ground line the critters walk on
                double u = (x + 0.5 - cx) / rx, v = (y + 0.5 - cy) / ry, d2 = u * u + v * v;
                if (d2 > 1) continue;
                double nz = Math.Sqrt(1 - d2);
                double lit = Math.Max(0, (u * lx + v * ly + nz * lz) / ln);
                buf.Set(x, y, ramp[Math.Clamp((int)(lit * 4), 0, 3)]);
            }
        }
    }

    private static void DrawGrass(TankSimulation sim, PixelBuffer buf, PlacedDecor d)
    {
        var rng = new Random(d.Item.Seed);
        int blades = rng.Next(8, 13);
        int baseY = PlantBase(sim, d);
        for (int b = 0; b < blades; b++)
        {
            int bx = d.BaseX + rng.Next(-10, 11);
            int height = rng.Next(18, 46);
            double phase = rng.NextDouble() * 6;
            for (int i = 0; i < height; i++)
            {
                double k = i / (double)height;
                int off = (int)Math.Round(Math.Sin(sim.Time * 1.3 + phase) * 3 * k * k);
                int y = baseY - i;
                buf.Set(bx + off - 1, y, Palettes.Outline);
                buf.Set(bx + off, y, k > 0.7 ? PlantLight : PlantMid);
                buf.Set(bx + off + 1, y, PlantDark);
            }
        }
    }

    /// <summary>Plants on the floor root into the substrate; plants on a platform start on its surface.</summary>
    private static int PlantBase(TankSimulation sim, PlacedDecor d) =>
        d.BaseY >= sim.SubstrateTop + 4 ? sim.SubstrateTop + 2 : d.BaseY;

    /// <summary>A stem plant with alternating leaves. Leaves change colour towards the top (red plants go pink).</summary>
    private static void DrawStemPlant(TankSimulation sim, PixelBuffer buf, PlacedDecor d, uint lowMid, uint lowLight, uint topMid, uint topLight)
    {
        var rng = new Random(d.Item.Seed);
        int stems = rng.Next(2, 4);
        int baseY = PlantBase(sim, d);
        int maxH = baseY - sim.WaterTop - 8;
        for (int st = 0; st < stems; st++)
        {
            int bx = d.BaseX + rng.Next(-5, 6);
            int height = Math.Min(maxH, rng.Next(45, 90));
            double phase = rng.NextDouble() * 6;
            for (int i = 0; i < height; i++)
            {
                double k = i / (double)height;
                int off = (int)Math.Round(Math.Sin(sim.Time * 0.9 + phase + k) * 4 * k * k);
                int x = bx + off, y = baseY - i;
                buf.Set(x, y, PlantDark);
                if (i > 4 && i % 6 == 0)
                {
                    // A leaf, alternating sides: outline, then a lighter fill.
                    int dir = (i / 6) % 2 == 0 ? 1 : -1;
                    for (int l = 1; l <= 5; l++)
                    {
                        int lx = x + dir * l, ly = y - (l > 3 ? 1 : 0);
                        buf.Set(lx, ly - 1, Palettes.Outline);
                        bool high = k > 0.55;
                        buf.Set(lx, ly, l < 4 ? (high ? topMid : lowMid) : (high ? topLight : lowLight));
                        buf.Set(lx, ly + 1, Palettes.Outline);
                    }
                }
            }
        }
    }

    /// <summary>Broad, dark leaves fanning out from a rhizome. Often tied to wood or rock.</summary>
    private static void DrawJavaFern(TankSimulation sim, PixelBuffer buf, PlacedDecor d)
    {
        var rng = new Random(d.Item.Seed);
        int leaves = rng.Next(5, 8);
        int baseY = PlantBase(sim, d);
        for (int i = 0; i < leaves; i++)
        {
            double angle = -1.0 + 2.0 * i / (leaves - 1) + (rng.NextDouble() - 0.5) * 0.3; // radians from straight up
            int len = rng.Next(14, 26);
            double phase = rng.NextDouble() * 6;
            int bx = d.BaseX + rng.Next(-3, 4);
            for (int pass = 0; pass < 2; pass++) // pass 0: outline, pass 1: fill
            for (int s = 0; s < len; s++)
            {
                double t = s / (double)len;
                double a = angle * (0.6 + t * 0.6) + Math.Sin(sim.Time * 0.8 + phase) * 0.08 * t;
                double cx = bx + Math.Sin(a) * s, cy = baseY - Math.Cos(a) * s;
                int half = (int)Math.Round(Math.Sin(Math.PI * Math.Min(1, t * 1.2)) * 2.2);
                for (int w = -half - 1; w <= half + 1; w++)
                {
                    int x = (int)Math.Round(cx + Math.Cos(a) * w), y = (int)Math.Round(cy + Math.Sin(a) * w);
                    if (pass == 0) buf.Set(x, y, Palettes.Outline);
                    else if (Math.Abs(w) <= half) buf.Set(x, y, w == 0 ? 0xFF7CC870 : (w < 0 ? 0xFF3C8A4A : 0xFF2A6A3A));
                }
            }
        }
    }

    /// <summary>A low lawn of tiny blades across the front of the substrate.</summary>
    private static void DrawCarpet(TankSimulation sim, PixelBuffer buf, PlacedDecor d)
    {
        var rng = new Random(d.Item.Seed);
        int width = rng.Next(44, 72);
        for (int x = d.BaseX - width / 2; x < d.BaseX + width / 2; x++)
        {
            double edgeFade = 1 - Math.Abs(x - d.BaseX) / (width / 2.0);
            for (int row = 0; row < 3; row++)
            {
                if (PixelBuffer.Hash(x, row, d.Item.Seed) > 0.3 + edgeFade) continue;
                int baseY = (int)sim.FloorY(0.15 + row * 0.35) + 1;
                int h = 2 + (int)(PixelBuffer.Hash(x, row + 7, d.Item.Seed) * 4 * (0.5 + edgeFade));
                int sway = Math.Sin(sim.Time * 1.5 + x * 0.3) > 0.7 ? 1 : 0;
                for (int i = 0; i < h; i++)
                    buf.Set(x + (i == h - 1 ? sway : 0), baseY - i, i == h - 1 ? PlantLight : (i == 0 ? PlantDark : PlantMid));
            }
        }
    }


    /// <summary>Tiny floating leaves along the water surface with little roots hanging down.</summary>
    private static void DrawDuckweed(TankSimulation sim, PixelBuffer buf, PlacedDecor d)
    {
        var rng = new Random(d.Item.Seed);
        int width = rng.Next(40, 80);
        int count = width / 4;
        double drift = Math.Sin(sim.Time * 0.15 + d.Item.Seed) * 4;
        for (int i = 0; i < count; i++)
        {
            int x = (int)Math.Round(d.BaseX - width / 2 + i * 4 + rng.Next(-1, 2) + drift + Math.Sin(sim.Time * 0.5 + i) * 0.6);
            int y = sim.WaterTop + (rng.Next(3) == 0 ? 1 : 0);
            bool big = rng.Next(2) == 0;
            int lw = big ? 3 : 2;
            // Leaf: light top row, darker underside, dark outline round the bottom.
            for (int lx = -1; lx < lw - 1; lx++)
            {
                buf.Set(x + lx, y, lx == -1 ? PlantMid : PlantLight);
                buf.Set(x + lx, y + 1, PlantMid);
                buf.Set(x + lx, y + 2, Palettes.Outline);
            }
            buf.Set(x - 2, y + 1, Palettes.Outline);
            buf.Set(x + lw - 1, y + 1, Palettes.Outline);
            int root = rng.Next(2, 7);
            for (int r = 3; r < 3 + root; r++) buf.BlendAlpha(x, y + r, 0xD8F0E0, 0.5);
        }
    }

    /// <summary>
    /// The burrow's hide on top of the soil: a rounded mound of packed substrate with a dark doorway,
    /// which critters pop into like a hut. The tunnel it leads to is under the walkable soil.
    /// </summary>
    private static void DrawBurrowMound(TankSimulation sim, PixelBuffer buf, int cx, int groundY, SubstratePreset sub, uint inside)
    {
        const int rx = 13, ry = 10;
        for (int y = groundY - ry; y <= groundY; y++)
        for (int x = cx - rx; x <= cx + rx; x++)
        {
            double nx = (x + 0.5 - cx) / rx, ny = (y + 0.5 - groundY) / ry;
            double dd = nx * nx + ny * ny;
            if (dd > 1) continue;
            bool edge = (nx * nx + ((y - 0.5 - groundY) / ry) * ((y - 0.5 - groundY) / ry) > 1) || Math.Abs(x - cx) == rx ||
                        ((x + 1.5 - cx) / rx) * ((x + 1.5 - cx) / rx) + ny * ny > 1 || ((x - 0.5 - cx) / rx) * ((x - 0.5 - cx) / rx) + ny * ny > 1;
            uint c = edge ? Palettes.Outline
                : ny < -0.6 || (nx < -0.3 && ny < -0.2) ? PixelBuffer.Lerp(sub.Light, 0xFFFFFFFF, 0.15)
                : nx > 0.55 ? sub.Mid
                : sub.Light;
            // Grains and pebbles pressed into the mound.
            if (!edge && PixelBuffer.Hash(x, y, 7) < 0.12) c = PixelBuffer.Lerp(c, sub.Light, 0.6);
            if (!edge && PixelBuffer.Hash(x, y, 11) < 0.06) c = PixelBuffer.Lerp(c, Palettes.Outline, 0.5);
            buf.Set(x, y, c);
        }
        // The doorway: a dark arch at the front, like the clay huts.
        for (int y = groundY - 6; y <= groundY; y++)
        for (int x = cx - 3; x <= cx + 3; x++)
        {
            int dx = Math.Abs(x - cx);
            bool inArch = y >= groundY - 4 || dx <= 3 - (groundY - 4 - y) * 2;
            if (!inArch) continue;
            bool rim = dx == 3 || (y == groundY - 6) || (y == groundY - 5 && dx >= 2);
            buf.Set(x, y, rim ? Palettes.Outline : inside);
        }
    }

    /// <summary>Tunnels and chambers in cross-section, plus a little mound and hole at each burrow's mouth.</summary>
    private static void DrawBurrows(TankSimulation sim, PixelBuffer buf)
    {
        var sub = Palettes.Substrate(sim.Config.Substrate);
        var t = sim.TunnelMask;
        uint inside = PixelBuffer.Lerp(sub.Dark, 0xFF120A0E, 0.55);
        uint floor = PixelBuffer.Lerp(inside, sub.Mid, 0.35);
        bool T(int x, int y) => x >= 0 && y >= 0 && x < sim.Width && y < sim.Height && t[x, y];
        for (int y = sim.SubstrateTop; y < sim.Height; y++)
        for (int x = 0; x < sim.Width; x++)
        {
            if (!t[x, y]) continue;
            bool edge = !T(x - 1, y) || !T(x + 1, y) || !T(x, y + 1) || (!T(x, y - 1) && y > sim.SubstrateTop + 2);
            if (edge) buf.Set(x, y, Palettes.Outline);
            else if (!T(x, y + 2)) buf.Set(x, y, floor); // packed tunnel floor
            else buf.Set(x, y, inside);
        }

        foreach (var b in sim.Burrows) DrawBurrowMound(sim, buf, b.Decor.BaseX, sim.SubstrateTop + 3, sub, inside);
    }

    /// <summary>Uses the type's longer walk / filter / idle loops when it has them, else the two-frame art.</summary>
    private static PixelSprite PickSprite(Shrimp s)
    {
        var (name, frameTime) = s.State switch
        {
            ShrimpState.Flee when s.Type.IsCrab || s.Type.RunsWhenScared => ("walk", 0.06),           // scuttling away fast
            ShrimpState.Wander or ShrimpState.SeekFood or ShrimpState.GoHide or ShrimpState.Burrowing or ShrimpState.Swim or ShrimpState.ClimbDecor => ("walk", 0.15),
            ShrimpState.Graze when s.Type.IsCrab => ("idle", 0.32),     // crabs only use the eating loop on real food
            ShrimpState.Graze or ShrimpState.Eat or ShrimpState.EatCucumber => ("feed", 0.24),
            _ => ("idle", 0.32),
        };
        if (s.AtSurface && SpriteLibrary.GetLoop(s.Type.Id, "surface") is { } air)
            return air[(int)(s.AnimClock / 0.3) % air.Length];
        // Critters with their own swimming loop use it while swimming or darting off.
        if (s.State is ShrimpState.Swim or ShrimpState.Flee && SpriteLibrary.GetLoop(s.Type.Id, "swim") is { } swim)
            return swim[(int)(s.AnimClock / (s.Type.Boatman ? 0.05 : 0.08)) % swim.Length];   // boatmen row fast
        var loop = SpriteLibrary.GetLoop(s.Type.Id, name);
        if (loop is null) return SpriteLibrary.GetFrame(s.Type.Id, s.Frame);
        int i = (int)(s.AnimClock / frameTime) % loop.Length;
        return loop[i];
    }

    private static uint[] _shimmerScratch = new uint[4096];

    /// <summary>
    /// Draws a critter, then plays light over it like the showcases: rippling water light (caustics) slides over
    /// its body and the brightest bits of the shell twinkle. Only pixels the critter itself painted are touched.
    /// </summary>
    private static void DrawShrimp(Shrimp s, PixelBuffer buf, TankSimulation sim)
    {
        var art = SpriteLibrary.GetFrame(s.Type.Id, 0);
        int d = Math.Max(art.Width, art.Height) + 6;
        int x0 = Math.Max(0, (int)s.X - d), x1 = Math.Min(buf.Width - 1, (int)s.X + d);
        int y0 = Math.Max(0, (int)s.Y - d - 4), y1 = Math.Min(buf.Height - 1, (int)s.Y + d / 2 + 2);
        int bw = x1 - x0 + 1, bh = y1 - y0 + 1;
        if (bw <= 0 || bh <= 0) { DrawShrimpCore(s, buf, sim); return; }
        if (_shimmerScratch.Length < bw * bh) _shimmerScratch = new uint[bw * bh];
        var px = buf.Pixels; int W = buf.Width;
        for (int y = 0; y < bh; y++) Array.Copy(px, (y + y0) * W + x0, _shimmerScratch, y * bw, bw);
        DrawShrimpCore(s, buf, sim);
        if (!sim.Config.Shimmer) return;
        double t = sim.Time; int tick = (int)(t * 7);
        for (int y = 0; y < bh; y++)
        for (int x = 0; x < bw; x++)
        {
            int i = (y + y0) * W + x + x0;
            uint c = px[i];
            if (c == _shimmerScratch[y * bw + x]) continue;
            int wx = x + x0, wy = y + y0;
            int r = (int)((c >> 16) & 255), g = (int)((c >> 8) & 255), b = (int)(c & 255);
            double lum = (r * 0.3 + g * 0.59 + b * 0.11) / 255.0;
            // Water light rippling over the body (same pattern as on the gravel, so it reads as one light).
            double v = Math.Sin(wx * 0.35 + t * 2.1) + Math.Sin(wx * 0.23 - wy * 0.9 - t * 1.7) + Math.Sin((wx + wy) * 0.17 + t * 1.3);
            double k = v > 1.5 ? Math.Min(0.28, (v - 1.5) * 0.3) : 0;
            // Twinkles on the shiny, light parts of the shell.
            if (lum > 0.55 && PixelBuffer.Hash(wx + tick * 17, wy, 91) < 0.035) k += 0.45;
            if (k <= 0) continue;
            k *= 0.35 + 0.65 * lum;                               // dark outlines barely catch it
            px[i] = PixelBuffer.Lerp(c, 0xFFFFFFF4, k);
        }
    }

    private static void DrawShrimpCore(Shrimp s, PixelBuffer buf, TankSimulation sim)
    {
        var sprite = PickSprite(s);
        // Tail-draggers standing on something: the front turns to the slope and the tail bends onto the ground.
        if (!double.IsNaN(s.Type.TailBendFrom) && (s.IsPerched || s.IsOnFloor) && s.BuryDepth <= 0
            && s.State is not (ShrimpState.ClimbDecor or ShrimpState.Swim or ShrimpState.Sink or ShrimpState.Flee or ShrimpState.ClimbWall or ShrimpState.Ceiling))
        {
            TailBender.Draw(s, sprite, buf, sim);
            return;
        }
        if (TailFlick.Wants(s))
        {
            TailFlick.Draw(s, sprite, buf);
            return;
        }
        int fx = (int)Math.Round(s.X), fy = (int)Math.Round(s.Y);
        bool flip = s.DrawFacing < 0;
        // Out in open water they bob gently as they paddle, like the showcase animations.
        if (s.State is ShrimpState.Swim or ShrimpState.Sink && !s.IsOnFloor && !s.IsPerched && s.RidingOn is null && !s.Type.Plankton && !s.AtSurface)
            fy += (int)Math.Round(Math.Sin(s.AnimClock * 4.5 + (System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(s) % 97) * 0.13) * 0.9);

        if (s.BuryDepth > 0)
        {
            // Trumpet snail digging in: slide the sprite down and hide what's below the ground line.
            int sink = (int)s.BuryDepth;
            buf.DrawSprite(sprite, fx - sprite.Width / 2, fy - sprite.Height + 1 + sink, flip, maxY: fy);
            return;
        }
        if (Math.Abs(s.Tilt) < 7.5)
        {
            buf.DrawSprite(sprite, fx - sprite.Width / 2, fy - sprite.Height + 1, flip);
            return;
        }
        // Turned to match a slope, wall or ceiling.
        var turned = SpriteRotator.Get(sprite, flip, s.Tilt);
        buf.DrawSprite(turned.Sprite, fx - turned.AnchorX, fy - turned.AnchorY, false);
    }

    /// <summary>A food pellet; it gets smaller as critters nibble it.</summary>
    private static void DrawFood(FoodPellet f, PixelBuffer buf, TankSimulation sim)
    {
        switch (f.Kind)
        {
            case FoodKind.Bloodworm: DrawBloodworm(f, buf, sim); return;
            case FoodKind.AlgaeWafer: DrawWafer(f, buf); return;
            case FoodKind.AlmondLeaf: DrawAlmondLeaf(f, buf); return;
        }
        int x = (int)f.X, y = (int)f.Y;
        if (f.Amount > 0.66)
        {
            buf.FillRect(x - 1, y - 1, 3, 2, 0xFF7A4A22);
            buf.Set(x - 1, y - 1, 0xFFC08040);
            buf.Set(x, y - 2, 0xFF5A3418);
        }
        else if (f.Amount > 0.33)
        {
            buf.FillRect(x, y - 1, 2, 2, 0xFF7A4A22);
            buf.Set(x, y - 1, 0xFFC08040);
        }
        else buf.Set(x, y, 0xFF7A4A22);
    }

    /// <summary>A thin red worm, wriggling as it sinks and still twitching a little on the floor.</summary>
    private static void DrawBloodworm(FoodPellet f, PixelBuffer buf, TankSimulation sim)
    {
        int len = (int)Math.Round(4 + 7 * Math.Clamp(f.Amount / f.Full, 0, 1));
        double wig = f.Landed ? 0.6 : 1.6;
        int prevY = int.MinValue;
        for (int i = 0; i < len; i++)
        {
            int x = (int)f.X - len / 2 + i;
            int y = (int)Math.Round(f.Y + Math.Sin(i * 0.8 + sim.Time * 6 + f.Seed) * wig);
            uint c = i % 3 == 0 ? 0xFF8A1418 : 0xFFC82A2A;
            buf.Set(x, y, c);
            if (prevY != int.MinValue && Math.Abs(y - prevY) > 1) buf.Set(x, (y + prevY) / 2, c);   // keep it joined up
            if (i % 4 == 1) buf.Set(x, y - 1, 0xFFE85A4A);
            prevY = y;
        }
    }

    /// <summary>A green algae wafer lying flat; it gets smaller as it's eaten.</summary>
    private static void DrawWafer(FoodPellet f, PixelBuffer buf)
    {
        double rx = f.HalfWidth + 0.5, ry = 2.2;
        int cx = (int)f.X, cy = (int)f.Y - 1;
        for (int y = cy - 3; y <= cy + 3; y++)
        for (int x = cx - (int)rx - 1; x <= cx + (int)rx + 1; x++)
        {
            double nx = (x + 0.5 - f.X) / rx, ny = (y + 0.5 - cy) / ry, d = nx * nx + ny * ny;
            if (d > 1.35) continue;
            uint c = d > 1 ? Palettes.Outline
                : PixelBuffer.Hash(x - cx, y - cy, 5) < 0.15 ? 0xFF3E5A22
                : y < cy ? 0xFF8AAA52 : y == cy ? 0xFF6A8A3A : 0xFF4E6E2E;
            buf.Set(x, y, c);
        }
    }

    /// <summary>A brown almond leaf lying on the floor, seen edge-on with its midrib; it shrinks as it breaks down.</summary>
    private static void DrawAlmondLeaf(FoodPellet f, PixelBuffer buf)
    {
        double hw = f.HalfWidth + 2;
        int cx = (int)f.X, cy = (int)f.Y - 2;
        // drifting down it rocks a little
        double tilt = f.Landed ? 0 : Math.Sin(f.Y * 0.15 + f.Seed) * 0.25;
        for (int x = cx - (int)hw - 1; x <= cx + (int)hw + 1; x++)
        {
            double u = (x + 0.5 - f.X) / hw;
            if (Math.Abs(u) > 1.05) continue;
            double thick = 3.2 * Math.Sqrt(Math.Max(0, 1 - u * u)) + 0.6;
            double mid = cy + u * hw * tilt;
            for (int y = (int)(mid - thick) - 1; y <= (int)(mid + thick) + 1; y++)
            {
                double v = (y + 0.5 - mid) / thick;
                if (Math.Abs(v) > 1.25 || Math.Abs(u) > 1) { if (Math.Abs(v) <= 1.25 && Math.Abs(u) <= 1.05) buf.Set(x, y, Palettes.Outline); continue; }
                uint c = Math.Abs(v) > 1 ? Palettes.Outline
                    : Math.Abs(y - mid) < 0.5 ? 0xFFC87A3A                       // midrib
                    : PixelBuffer.Hash(x, y, 9) < 0.2 ? 0xFF8A4420
                    : v < 0 ? 0xFFA85A2A : 0xFF6E3418;
                buf.Set(x, y, c);
            }
        }
        buf.Set(cx + (int)hw + 1, cy, 0xFF7A4A2A);   // stalk
        buf.Set(cx + (int)hw + 2, cy, 0xFF7A4A2A);
    }

    private static void DrawCrumbs(TankSimulation sim, PixelBuffer buf)
    {
        foreach (var c in sim.Crumbs) buf.BlendAlpha((int)c.X, (int)c.Y, 0xA06A3A, Math.Min(1, c.Life));
    }

    /// <summary>A wooden skewer pushed into the substrate with a slice of cucumber on it.</summary>
    private static void DrawCucumber(Cucumber c, PixelBuffer buf)
    {
        int x = (int)c.X;
        for (int y = (int)c.StickTop; y <= (int)c.StickBottom; y++)
        {
            buf.Set(x - 1, y, Palettes.Outline);
            buf.Set(x, y, 0xFFE0B880);
            buf.Set(x + 1, y, 0xFFA87A4E);
            buf.Set(x + 2, y, Palettes.Outline);
        }
        double r = c.Radius;
        int cy = (int)c.SliceY;
        for (int y = (int)(cy - r - 1); y <= cy + r + 1; y++)
        for (int xx = (int)(x - r - 1); xx <= x + r + 2; xx++)
        {
            double d = Math.Sqrt((xx - x) * (xx - x) + (y - cy) * (y - cy));
            if (d > r + 0.5) continue;
            uint col =
                d > r - 0.5 ? Palettes.Outline :
                d > r - 1.5 ? 0xFF2E7A3A :                                          // dark green skin
                d > r - 2.5 ? 0xFF7CC870 :                                          // light rind
                Math.Abs(d - r * 0.45) < 0.6 && ((xx + y) & 1) == 0 ? 0xFFF8FFE0 : // ring of seeds
                0xFFD8EEA8;                                                         // pale flesh
            buf.Set(xx, y, col);
        }
        // The skewer through the middle.
        buf.Set(x, cy, 0xFFE0B880);
        buf.Set(x + 1, cy, 0xFFA87A4E);
    }

    /// <summary>Faint lighter dashes sliding along with the wave maker's jet.</summary>
    private static void DrawCurrentStreaks(TankSimulation sim, PixelBuffer buf)
    {
        foreach (var s in sim.Streaks)
        {
            if (s.Life <= 0) continue;
            double vx = sim.CurrentVX(s.X, s.Y);
            int len = 3 + (int)(Math.Abs(vx) / 5);
            int x = (int)s.X, y = (int)s.Y, back = -Math.Sign(vx);
            double fade = Math.Min(1, s.Life);           // fade out at the end of its life
            for (int i = 0; i < len; i++)
                buf.BlendAlpha(x + back * i, y, 0xF0FCFF, 0.5 * fade * (1 - i / (double)len));
        }
    }

    /// <summary>The wave maker pump: a grey box with an intake grille, stuck to the side glass by suction cups.</summary>
    private static void DrawWaveMaker(TankSimulation sim, PixelBuffer buf)
    {
        int cy = sim.CurrentY, dir = sim.CurrentDir;
        int glass = (dir > 0 ? sim.RowLeft(cy) : sim.RowRight(cy)) + dir * 2;   // just inside the glass outline
        const uint dark = 0xFF2E323B, mid = 0xFF555C6A, light = 0xFF8A94A6, grille = 0xFF1A1D24, cup = 0xFFBCDCE4;
        // Columns counted out from the glass: 0 = suction cups, 1..9 = body, 10..12 = nozzle.
        for (int c = 0; c <= 12; c++)
        {
            int x = glass + dir * c;
            int half = c == 0 ? 6 : c <= 9 ? (c == 1 || c == 9 ? 6 : 7) : 3;
            for (int r = -half; r <= half; r++)
            {
                int y = cy + r;
                uint col;
                if (c == 0)
                {
                    if (Math.Abs(r) is 1 or 2 or 3) continue;               // two cups, top and bottom
                    col = Math.Abs(r) == 6 || Math.Abs(r) == 4 ? Palettes.Outline : cup;
                }
                else if (c <= 9)
                {
                    bool edge = Math.Abs(r) == half || c == 1 || (c == 9 && Math.Abs(r) > 3);
                    col = edge ? Palettes.Outline
                        : r == -half + 1 ? light
                        : (c == 3 || c == 5 || c == 7) && Math.Abs(r) <= 4 ? grille   // intake slots
                        : r >= half - 1 ? dark
                        : c == 2 ? light : mid;
                }
                else
                {
                    bool edge = Math.Abs(r) == 3 || c == 12;
                    col = edge ? Palettes.Outline : c == 11 && Math.Abs(r) <= 1 ? grille : r < 0 ? light : mid;
                    if (c == 12 && Math.Abs(r) <= 1) col = grille;               // the outlet
                }
                buf.Set(x, y, col);
            }
        }
        // The power cable running up to the rim.
        int cx = glass + dir * 5;
        for (int y = sim.RimY + 1; y < cy - 7; y++) buf.Set(cx, y, y % 4 == 0 ? 0xFF1E1E22 : 0xFF3C3C44);
    }

    private static void DrawBubble(Bubble b, PixelBuffer buf)
    {
        int x = (int)b.X, y = (int)b.Y;
        buf.BlendAlpha(x, y - 1, 0xE8FFFF, 0.8);
        buf.BlendAlpha(x - 1, y, 0xE8FFFF, 0.8);
        buf.BlendAlpha(x + 1, y, 0xE8FFFF, 0.6);
        buf.BlendAlpha(x, y + 1, 0xE8FFFF, 0.6);
        buf.BlendAlpha(x, y, 0xFFFFFF, 0.25);
    }

}

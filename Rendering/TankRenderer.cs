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
        DrawSurfaceRipple(sim, buf);
        if (sim.Config.LightRays) DrawLightRays(sim, buf);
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
        foreach (var f in sim.Food) DrawFood(f, buf);
        foreach (var s in front) DrawShrimp(s, buf, sim);
        DrawCrumbs(sim, buf);
        foreach (var d in sim.Decor) if (d.Item.Kind == DecorKind.Duckweed) DrawDuckweed(sim, buf, d);
        foreach (var b in sim.Bubbles) DrawBubble(b, buf);
        if (sim.HasCurrent) DrawWaveMaker(sim, buf);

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

        cache.InsideGlass = inside;
        cache.InsideTunnels = tunnels;
        cache.Background = (uint[])buf.Pixels.Clone();
    }

    private static void DrawSurfaceRipple(TankSimulation sim, PixelBuffer buf)
    {
        for (int x = 0; x < sim.Width; x++)
        {
            int wave = Math.Sin(x * 0.25 + sim.Time * 2) > 0.6 ? 1 : 0;
            buf.BlendAlpha(x, sim.WaterTop + wave, 0xFFFFFF, 0.55);
        }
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
        for (int i = 0; i < 3; i++)
        {
            double baseX = (i * 0.33 + 0.1) * sim.Width + Math.Sin(sim.Time * 0.3 + i * 2) * 10;
            int width = 6 + i * 3;
            for (int y = sim.WaterTop; y < sim.SubstrateTop; y++)
            {
                double fade = 1 - (y - sim.WaterTop) / (double)(sim.SubstrateTop - sim.WaterTop);
                int x0 = (int)(baseX + y * 0.4);
                for (int x = x0; x < x0 + width; x++)
                    buf.BlendAlpha(x, y, 0xFFFFFF, 0.07 * fade);
            }
        }
    }

    private static void DrawSubstrate(TankSimulation sim, PixelBuffer buf)
    {
        var sub = Palettes.Substrate(sim.Config.Substrate);
        for (int x = 0; x < sim.Width; x++)
        {
            int bump = (int)(PixelBuffer.Hash(x / 3, 0, 7) * 3) - 1;
            int top = sim.SubstrateTop + bump;
            for (int y = top; y < sim.Height; y++)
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
                else
                {
                    double n = PixelBuffer.Hash(x / 2, y / 2, 3);
                    c = n < 0.15 ? sub.Light : n > 0.8 ? sub.Dark : sub.Mid;
                }
                buf.Set(x, y, c);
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
            ShrimpState.Wander or ShrimpState.SeekFood or ShrimpState.GoHide or ShrimpState.Burrowing or ShrimpState.Swim or ShrimpState.ClimbDecor => ("walk", 0.15),
            ShrimpState.Graze when s.Type.IsCrab => ("idle", 0.32),     // crabs only use the eating loop on real food
            ShrimpState.Graze or ShrimpState.Eat or ShrimpState.EatCucumber => ("feed", 0.24),
            _ => ("idle", 0.32),
        };
        var loop = SpriteLibrary.GetLoop(s.Type.Id, name);
        if (loop is null) return SpriteLibrary.GetFrame(s.Type.Id, s.Frame);
        int i = (int)(s.AnimClock / frameTime) % loop.Length;
        return loop[i];
    }

    private static void DrawShrimp(Shrimp s, PixelBuffer buf, TankSimulation sim)
    {
        var sprite = PickSprite(s);
        // Tail-draggers standing on something: the front turns to the slope and the tail bends onto the ground.
        if (!double.IsNaN(s.Type.TailBendFrom) && (s.IsPerched || s.IsOnFloor) && s.BuryDepth <= 0
            && s.State is not (ShrimpState.ClimbDecor or ShrimpState.Swim or ShrimpState.Sink or ShrimpState.Flee or ShrimpState.ClimbWall or ShrimpState.Ceiling))
        {
            TailBender.Draw(s, sprite, buf, sim);
            return;
        }
        int fx = (int)Math.Round(s.X), fy = (int)Math.Round(s.Y);
        bool flip = s.DrawFacing < 0;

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
    private static void DrawFood(FoodPellet f, PixelBuffer buf)
    {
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

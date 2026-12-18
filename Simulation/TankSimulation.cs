using Desktop_Shrimptank.Models;
using Desktop_Shrimptank.Rendering;
using Desktop_Shrimptank.Services;

namespace Desktop_Shrimptank.Simulation;

/// <summary>A decor item placed in the tank.</summary>
public sealed class PlacedDecor
{
    public required DecorItem Item { get; init; }
    /// <summary>Centre x of the item.</summary>
    public int BaseX { get; init; }
    /// <summary>The y it stands on: the floor, or the top of a platform under it.</summary>
    public int BaseY { get; init; }
    public int Left { get; init; }
    public int Top { get; init; }
    /// <summary>Solid art for rocks, wood, huts and moss; null for plants and burrows.</summary>
    public PixelSprite? Sprite { get; init; }

    /// <summary>For huts and burrows: where critters go in (tank pixels, at their feet).</summary>
    public (int X, int Y)? Entrance { get; init; }
}

public enum FoodKind { Pellet, Bloodworm, AlgaeWafer, AlmondLeaf }

public sealed class FoodPellet
{
    public double X, Y, FloorY;
    public double Amount = 1;
    public bool Landed;
    public FoodKind Kind = FoodKind.Pellet;
    /// <summary>What Amount started at (big foods last much longer than a pellet).</summary>
    public double Full = 1;
    public double Seed;
    /// <summary>How far either side of X critters can find a spot to eat.</summary>
    public double HalfWidth => Kind switch
    {
        FoodKind.AlmondLeaf => 20 * Math.Max(0.55, Amount / Full),
        FoodKind.AlgaeWafer => 6 * Math.Sqrt(Math.Max(0.15, Amount / Full)),
        _ => 0,
    };
}

public sealed class Bubble
{
    public double X, Y, Phase;
}

/// <summary>A slice of blanched cucumber on a skewer pushed into the substrate. Critters cling to it and nibble it away.</summary>
public sealed class Cucumber
{
    public double X;
    /// <summary>Centre of the slice.</summary>
    public double SliceY;
    public double StickTop, StickBottom;
    /// <summary>1 = whole slice, 0 = eaten.</summary>
    public double Amount = 1;
    public double Radius => 3 + 6 * Math.Sqrt(Math.Max(0, Amount));
}

/// <summary>A tiny bit of food knocked loose while eating; drifts and fades.</summary>
public struct Crumb
{
    public double X, Y, Life;
}

/// <summary>Owns everything that moves in the tank and advances it each frame.</summary>
public sealed partial class TankSimulation
{
    public TankConfig Config { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }

    /// <summary>Row of the water surface. Above it the tank is open air (transparent).</summary>
    public int WaterTop => 4;
    /// <summary>Top of the substrate. It is much deeper when there are burrows, so the tunnels show.</summary>
    public int SubstrateTop { get; private set; }
    /// <summary>Lowest row critters walk on. Below it, with burrows, is the cross-section of soil.</summary>
    public int LaneBottom => Math.Min(Height - 3, SubstrateTop + 21);
    public bool HasBurrows => Burrows.Count > 0;

    public List<Burrow> Burrows { get; } = new();
    /// <summary>During a rebuild: old burrow to its unchanged replacement.</summary>
    internal Dictionary<Burrow, Burrow> BurrowRemap { get; } = new();
    /// <summary>Pixels of tunnel and chamber, for drawing and for clipping critters inside.</summary>
    public bool[,] TunnelMask { get; private set; } = new bool[1, 1];
    /// <summary>Which burrow (index + 1) dug each tunnel pixel, so chambers don't grow into each other.</summary>
    public int[,] TunnelOwner { get; private set; } = new int[1, 1];
    /// <summary>Goes up whenever a crawdad digs, so the renderer repaints the soil.</summary>
    public int TunnelVersion { get; set; }
    /// <summary>Soil kicked up by digging crawdads.</summary>
    public List<Crumb> DigDust { get; } = new();

    public List<Shrimp> Shrimp { get; } = new();
    public List<PlacedDecor> Decor { get; } = new();
    public List<FoodPellet> Food { get; } = new();
    public List<Bubble> Bubbles { get; } = new();
    public Cucumber? Cucumber { get; private set; }
    public List<Crumb> Crumbs { get; } = new();
    public double Time { get; private set; }
    public Random Rng { get; } = new();

    /// <summary>
    /// Every pixel covered by rocks, wood, huts and moss. A critter can stand on any solid pixel
    /// with open water above it, so stacked decor makes platforms at many heights.
    /// </summary>
    private bool[,] _solid = new bool[1, 1];

    /// <summary>Pixels inside the glass. Depends on the tank shape.</summary>
    public bool[,] Mask { get; private set; } = new bool[1, 1];
    /// <summary>Row of the top rim of the glass.</summary>
    public int RimY => WaterTop - 3;
    private int[] _rowLeft = Array.Empty<int>(), _rowRight = Array.Empty<int>();

    private double _bubbleTimer;

    /// <summary>When set (wallpaper mode), the tank uses this size in pixels instead of the Size setting.</summary>
    public (int Width, int Height)? SizeOverride { get; set; }

    public TankSimulation(TankConfig config)
    {
        Config = config;
        Rebuild(config);
    }

    /// <summary>Re-reads the config. Critters that are still in the tank keep their place and mood.</summary>
    public void Rebuild(TankConfig config)
    {
        Config = config;
        (Width, Height) = SizeOverride ?? config.PixelDimensions;
        bool anyBurrow = config.Decor.Any(d => d.Kind == DecorKind.Burrow);
        SubstrateTop = Height - (anyBurrow ? (int)(Height * 0.4) : Math.Max(18, Height / 6));
        _solid = new bool[Width, Height];
        TunnelMask = new bool[Width, Height];
        TunnelOwner = new int[Width, Height];
        TunnelVersion++;
        var oldBurrows = Burrows.ToList();
        Burrows.Clear();
        Mask = TankShapes.BuildMask(config.Shape, Width, Height, RimY);
        _rowLeft = new int[Height];
        _rowRight = new int[Height];
        for (int y = 0; y < Height; y++)
        {
            int l = 0, r = Width - 1;
            while (l < Width && !Mask[l, y]) l++;
            while (r >= 0 && !Mask[r, y]) r--;
            (_rowLeft[y], _rowRight[y]) = l <= r ? (l, r) : (Width / 2, Width / 2);
        }

        Decor.Clear();
        int floorY = SubstrateTop + 4;

        // Platforms first (they sit on the floor), then the things that sit on top of them.
        // Anything stacked on something else comes after it, however tall the stack.
        var byId = config.Decor.ToDictionary(d => d.Id);
        int StackDepth(DecorItem d)
        {
            int depth = 0;
            for (var cur = d; cur.ParentId is Guid pid && byId.TryGetValue(pid, out var up) && depth < 16; cur = up) depth++;
            return depth;
        }
        var order = config.Decor
            .OrderBy(StackDepth)
            .ThenBy(d => DecorInfo.Placement(d.Kind) == DecorPlacement.Platform ? 0 : 1)
            .ToList();
        foreach (var item in order)
        {
            int bx = (int)Math.Round(item.X * Width);
            var sprite = DecorArt.GetSprite(item);
            var placement = DecorInfo.Placement(item.Kind);

            int baseY = floorY;
            var parent = item.ParentId is Guid pid && placement is DecorPlacement.Topper or DecorPlacement.Platform
                ? Decor.FirstOrDefault(d => d.Item.Id == pid && d.Sprite is not null)
                : null;
            if (parent is null) item.ParentId = null; // its platform was removed: back to the ground
            if (parent is not null)
            {
                // Sits on the platform it was dragged onto, and moves with it.
                bx = parent.BaseX + (int)Math.Round(item.OffsetX);
                item.X = bx / (double)Width;
                int half = sprite is null ? 1 : Math.Max(1, sprite.Width / 4);
                for (int x = bx - half; x <= bx + half; x++)
                    if (TopSolid(x) is int t && t + 1 < baseY) baseY = t + 1;
            }
            else if (placement == DecorPlacement.Surface)
            {
                baseY = WaterTop;
            }

            int left = sprite is null ? bx : bx - sprite.Width / 2;
            int sink = baseY == floorY ? 0 : 1; // sit snugly into a platform rather than float on it
            int top = sprite is null ? baseY : baseY - sprite.Height + sink;

            (int, int)? entrance = null;
            if (item.Kind == DecorKind.ClayHut && sprite?.DoorX is int door) entrance = (left + door, top + sprite.Height - 1);
            var placed = new PlacedDecor { Item = item, BaseX = bx, BaseY = baseY, Left = left, Top = top, Sprite = sprite, Entrance = entrance };
            Decor.Add(placed);
            if (sprite is not null) Stamp(placed);
            if (item.Kind == DecorKind.Burrow && Burrows.Count < TankConfig.MaxBurrows)
                Burrows.Add(Burrow.Dig(placed, this, TunnelMask, Burrows.Count + 1));
        }

        // A burrow that's still dug the same way keeps whoever is inside it.
        BurrowRemap.Clear();
        foreach (var ob in oldBurrows)
        {
            var nb = Burrows.FirstOrDefault(n => n.Decor.Item.Id == ob.Decor.Item.Id && n.SameLayout(ob));
            if (nb is null) continue;
            BurrowRemap[ob] = nb;
            nb.Resident = ob.Resident;
        }

        var old = Shrimp.ToDictionary(s => s.Instance.Id);
        Shrimp.Clear();
        config.Shrimp.RemoveAll(i => !ShrimpCatalog.Exists(i.TypeId));   // types removed from the app
        foreach (var inst in config.Shrimp)
        {
            if (old.TryGetValue(inst.Id, out var existing))
            {
                existing.OnTankChanged(this);
                Shrimp.Add(existing);
            }
            else
            {
                Shrimp.Add(new Shrimp(inst, this));
            }
        }

        Food.RemoveAll(f => f.X >= Width);
        if (!config.Bubbler) Bubbles.Clear();
    }

    private void Stamp(PlacedDecor d)
    {
        var s = d.Sprite!;
        for (int y = 0; y < s.Height; y++)
        for (int x = 0; x < s.Width; x++)
        {
            int tx = d.Left + x, ty = d.Top + y;
            if ((uint)tx < (uint)Width && (uint)ty < (uint)Height && (s.Pixels[y * s.Width + x] >> 24) > 128)
                _solid[tx, ty] = true;
        }
    }

    /// <summary>Keeps a critter inside the glass: its feet row and body row must both fit.</summary>
    public double ClampX(double x, double feetY, double edge)
    {
        int f = Math.Clamp((int)Math.Round(feetY), 0, Height - 1);
        int b = Math.Clamp(f - 10, RimY, Height - 1);
        double l = Math.Max(_rowLeft[f], _rowLeft[b]) + edge;
        double r = Math.Min(_rowRight[f], _rowRight[b]) - edge;
        return l > r ? (l + r) / 2 : Math.Clamp(x, l, r);
    }

    public int RowLeft(int y) => _rowLeft[Math.Clamp(y, 0, Height - 1)];
    public int RowRight(int y) => _rowRight[Math.Clamp(y, 0, Height - 1)];

    public bool IsSolid(int x, int y) => (uint)x < (uint)Width && (uint)y < (uint)Height && _solid[x, y];

    /// <summary>The highest solid pixel in a column, or null if the column is open down to the floor.</summary>
    public int? TopSolid(int x)
    {
        if ((uint)x >= (uint)Width) return null;
        for (int y = WaterTop; y < Height; y++) if (_solid[x, y]) return y;
        return null;
    }

    /// <summary>True if a critter's feet can rest at (x, y): solid just below, open water at its feet.</summary>
    public bool IsStandSpot(int x, int y) => IsSolid(x, y + 1) && !IsSolid(x, y);

    /// <summary>Finds a place to stand in column x within `reach` pixels of y (used when walking over bumps).</summary>
    public int? StandSpotNear(int x, double y, int reach)
    {
        int y0 = (int)Math.Round(y);
        for (int d = 0; d <= reach; d++)
        {
            if (IsStandSpot(x, y0 - d)) return y0 - d;
            if (d > 0 && IsStandSpot(x, y0 + d)) return y0 + d;
        }
        return null;
    }

    /// <summary>A random spot on top of any platform, or null if there are none.</summary>
    public (int X, int Y)? RandomPerch(double edge)
    {
        var solids = Decor.Where(d => d.Sprite is not null).ToList();
        if (solids.Count == 0) return null;
        for (int tries = 0; tries < 20; tries++)
        {
            var d = solids[Rng.Next(solids.Count)];
            int x = d.Left + Rng.Next(d.Sprite!.Width);
            // Collect every ledge in this column that a critter fits on, and pick one.
            var spots = new List<int>();
            for (int y = d.Top - 1; y < d.Top + d.Sprite.Height; y++)
                if (y > WaterTop + 20 && IsStandSpot(x, y) && Math.Abs(ClampX(x, y, edge) - x) < 1) spots.Add(y);
            if (spots.Count > 0) return (x, spots[Rng.Next(spots.Count)]);
        }
        return null;
    }

    public IEnumerable<PlacedDecor> Hideouts => Decor.Where(d => d.Entrance is not null);

    /// <summary>Feet height on the floor for a critter at the given depth (0 = back glass, 1 = front glass).</summary>
    public double FloorY(double depth) => SubstrateTop + 3 + depth * (LaneBottom - (SubstrateTop + 3));

    /// <summary>The depth (0..1) that puts a critter's feet at row y.</summary>
    public double DepthAt(double y) => Math.Clamp((y - (SubstrateTop + 3)) / (LaneBottom - (SubstrateTop + 3)), 0, 1);

    public void Update(double dt)
    {
        dt = Math.Min(dt, 0.1);
        Time += dt;

        UpdateCurrent(dt);
        foreach (var s in Shrimp) s.Update(dt, this);

        // Crabs make the shrimp jumpy too (but not the snails, the crawdads, or the big calm bamboo shrimp).
        foreach (var crab in Shrimp)
        {
            if (!crab.Type.IsCrab || crab.IsHidden || crab.InBurrow) continue;
            foreach (var s in Shrimp)
            {
                if (s == crab || s.IsHidden || s.InBurrow || s.State == ShrimpState.Flee || s.Type.IsCrab || s.Type.IsSnail
                    || s.Type.Territorial || (s.Type.FilterFeeder && s.Type.FanDX > 0)) continue;
                if (Math.Abs(s.X - crab.X) < 14 && Math.Abs(s.Y - crab.Y) < 8) s.Startle(crab.X);
            }
        }

        // The big bamboo shrimp looms over the little shrimp, and they scatter when it comes close.
        foreach (var big in Shrimp)
        {
            if (!(big.Type.FilterFeeder && big.Type.FanDX > 0) || big.IsHidden || big.InBurrow) continue;
            // Only while it's on the move: a bamboo shrimp sitting fanning is just furniture to them.
            if (big.State is not (ShrimpState.Wander or ShrimpState.Swim or ShrimpState.Sink or ShrimpState.Flee
                or ShrimpState.ClimbDecor or ShrimpState.SeekFood or ShrimpState.GoHide)) continue;
            foreach (var s in Shrimp)
            {
                if (s == big || s.IsHidden || s.InBurrow || s.State == ShrimpState.Flee || s.Type.IsCrab || s.Type.IsSnail
                    || s.Type.Territorial || (s.Type.FilterFeeder && s.Type.FanDX > 0)) continue;
                if (s.RidingOn == big) continue;
                if (Math.Abs(s.X - big.X) < 34 && Math.Abs(s.Y - big.Y) < 12) s.Startle(big.X);
            }
        }

        // Territorial critters (the crawdad) spook anything that gets too close.
        foreach (var bully in Shrimp)
        {
            if (!bully.Type.Territorial || bully.IsHidden || bully.InBurrow) continue;
            foreach (var s in Shrimp)
            {
                if (s == bully || s.IsHidden || s.InBurrow || s.State == ShrimpState.Flee || s.Type.Territorial
                    || (s.Type.FilterFeeder && s.Type.FanDX > 0)) continue;   // bamboo shrimp aren't bothered by crawdads
                if (Math.Abs(s.X - bully.X) < 16 && Math.Abs(s.Y - bully.Y) < 8) s.Startle(bully.X);
            }
        }

        foreach (var f in Food)
        {
            if (f.Kind == FoodKind.AlmondLeaf) f.Amount -= dt / 900;   // slowly breaks down over about a quarter hour
            if (f.Landed) continue;
            double sink = f.Kind switch { FoodKind.AlgaeWafer => 22, FoodKind.AlmondLeaf => 7, FoodKind.Bloodworm => 11, _ => 14 };
            double sway = f.Kind switch { FoodKind.AlmondLeaf => 12, FoodKind.Bloodworm => 6, FoodKind.AlgaeWafer => 1, _ => 4 };
            f.Y += sink * dt;
            f.X += Math.Sin(Time * (f.Kind == FoodKind.AlmondLeaf ? 1.2 : 3) + f.FloorY) * sway * dt + CurrentVX(f.X, f.Y) * 0.8 * dt;
            f.X = Math.Clamp(f.X, RowLeft((int)f.Y) + 4, RowRight((int)f.Y) - 4);
            if (f.Y >= f.FloorY) { f.Y = f.FloorY; f.Landed = true; }
        }
        Food.RemoveAll(f => f.Amount <= 0);
        if (Cucumber is { Amount: <= 0 }) Cucumber = null;

        for (int i = DigDust.Count - 1; i >= 0; i--)
        {
            var d = DigDust[i];
            d.Life -= dt;
            d.Y += 9 * dt;
            if (d.Life <= 0) DigDust.RemoveAt(i); else DigDust[i] = d;
        }

        for (int i = Crumbs.Count - 1; i >= 0; i--)
        {
            var c = Crumbs[i];
            c.Life -= dt;
            c.Y += 3 * dt;
            c.X += Math.Sin(Time * 4 + i) * 3 * dt + CurrentVX(c.X, c.Y) * dt;
            if (c.Life <= 0) Crumbs.RemoveAt(i); else Crumbs[i] = c;
        }

        if (Config.Bubbler)
        {
            _bubbleTimer -= dt;
            if (_bubbleTimer <= 0)
            {
                _bubbleTimer = 0.15 + Rng.NextDouble() * 0.5;
                Bubbles.Add(new Bubble { X = RowRight(SubstrateTop) - 12, Y = SubstrateTop, Phase = Rng.NextDouble() * 6 });
            }
        }
        foreach (var b in Bubbles)
        {
            b.Y -= 28 * dt;
            b.X += Math.Sin(Time * 5 + b.Phase) * 6 * dt + CurrentVX(b.X, b.Y) * 0.7 * dt;
        }
        Bubbles.RemoveAll(b => b.Y <= WaterTop + 2 || !Mask[Math.Clamp((int)b.X, 0, Width - 1), Math.Clamp((int)b.Y, 0, Height - 1)]);
    }

    /// <summary>Drops a pinch of food. x is in tank pixels; null drops it somewhere random.</summary>
    public void DropFood(double? x = null)
    {
        double cx = x ?? Width * (0.2 + Rng.NextDouble() * 0.6);
        for (int i = 0; i < 3; i++)
        {
            Food.Add(new FoodPellet
            {
                X = Math.Clamp(cx + Rng.Next(-10, 11), RowLeft(SubstrateTop) + 16, RowRight(SubstrateTop) - 16),
                Y = WaterTop + 2,
                FloorY = FloorY(0.3 + Rng.NextDouble() * 0.5),
            });
        }
    }

    /// <summary>A few frozen bloodworms that wriggle down and lie on the floor. Crawdads and crabs go for them first.</summary>
    public void DropBloodworms(double? x = null)
    {
        double cx = x ?? Width * (0.2 + Rng.NextDouble() * 0.6);
        for (int i = 0; i < 4; i++)
            Food.Add(new FoodPellet
            {
                Kind = FoodKind.Bloodworm, Amount = 0.8, Full = 0.8, Seed = Rng.NextDouble() * 10,
                X = Math.Clamp(cx + Rng.Next(-14, 15), RowLeft(SubstrateTop) + 16, RowRight(SubstrateTop) - 16),
                Y = WaterTop + 2 + Rng.Next(0, 6),
                FloorY = FloorY(0.3 + Rng.NextDouble() * 0.5),
            });
    }

    /// <summary>An algae wafer: sinks quickly, and many critters can share it. Snails love it.</summary>
    public void DropAlgaeWafer(double? x = null)
    {
        double cx = x ?? Width * (0.25 + Rng.NextDouble() * 0.5);
        Food.Add(new FoodPellet
        {
            Kind = FoodKind.AlgaeWafer, Amount = 3, Full = 3,
            X = Math.Clamp(cx, RowLeft(SubstrateTop) + 20, RowRight(SubstrateTop) - 20),
            Y = WaterTop + 2,
            FloorY = FloorY(0.55),
        });
    }

    /// <summary>
    /// An Indian almond leaf: drifts down and lies on the floor, where the shrimp graze it for a long time.
    /// It stains the water a little tea-coloured while it's in. Only one at a time.
    /// </summary>
    public void AddAlmondLeaf(double? x = null)
    {
        Food.RemoveAll(f => f.Kind == FoodKind.AlmondLeaf);
        double cx = x ?? Width * (0.25 + Rng.NextDouble() * 0.5);
        Food.Add(new FoodPellet
        {
            Kind = FoodKind.AlmondLeaf, Amount = 10, Full = 10, Seed = Rng.NextDouble() * 10,
            X = Math.Clamp(cx, RowLeft(SubstrateTop) + 30, RowRight(SubstrateTop) - 30),
            Y = WaterTop + 2,
            FloorY = FloorY(0.7),
        });
    }

    public bool HasAlmondLeaf => Food.Any(f => f.Kind == FoodKind.AlmondLeaf);

    /// <summary>Pushes a cucumber slice on a stick into the substrate. Replaces any cucumber already in the tank.</summary>
    public void AddCucumber(double? x = null)
    {
        int ground = SubstrateTop + 2;
        double cx = x ?? (RowLeft(ground) + (RowRight(ground) - RowLeft(ground)) * (0.3 + Rng.NextDouble() * 0.4));
        cx = Math.Clamp(cx, RowLeft(ground) + 20, RowRight(ground) - 20);
        Cucumber = new Cucumber
        {
            X = Math.Round(cx),
            SliceY = SubstrateTop - 16,
            StickTop = RimY + 1,
            StickBottom = SubstrateTop + 5,
        };
    }

    public void AddDigDust(double x, double y)
    {
        if (DigDust.Count < 80) DigDust.Add(new Crumb { X = x + (Rng.NextDouble() - 0.5) * 4, Y = y - Rng.NextDouble() * 6, Life = 0.4 + Rng.NextDouble() * 0.5 });
    }

    public void AddCrumb(double x, double y)
    {
        if (Crumbs.Count < 60) Crumbs.Add(new Crumb { X = x, Y = y, Life = 0.8 + Rng.NextDouble() * 0.8 });
    }

    /// <summary>Critters close to a tap on the glass dart away.</summary>
    public void Startle(double x, double y)
    {
        foreach (var s in Shrimp)
        {
            double dx = s.X - x, dy = (s.Y - 10) - y;
            if (!s.IsHidden && !s.InBurrow && dx * dx + dy * dy < 40 * 40) s.Startle(x);
        }
    }

    public FoodPellet? NearestLandedFood(double x, ShrimpType? who = null)
    {
        FoodPellet? best = null;
        double bestD = double.MaxValue;
        foreach (var f in Food)
        {
            if (!f.Landed) continue;
            // Favourites look closer than they are.
            double like = who is null ? 1 : f.Kind switch
            {
                FoodKind.Bloodworm => who.Territorial || who.IsCrab ? 4 : 1.5,
                FoodKind.AlgaeWafer => who.IsSnail ? 4 : 1.2,
                FoodKind.AlmondLeaf => who.IsSnail ? 2 : 1.3,
                _ => 1,
            };
            double d = Math.Max(0, Math.Abs(f.X - x) - f.HalfWidth) / like;
            if (d < bestD) { bestD = d; best = f; }
        }
        return best;
    }
}

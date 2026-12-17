namespace Desktop_Shrimptank.Simulation;

/// <summary>A streak of moving water drawn inside the wave maker's current.</summary>
public struct CurrentStreak
{
    public double X, Y, Life;
}

/// <summary>
/// The wave maker: a little pump stuck to the side glass that pushes a jet of water across the tank.
/// The jet spreads out and weakens as it travels and pulses gently, like a real wave maker.
/// Floating food, bubbles, crumbs and drifting critters get carried along, and filter feeders seek it out.
/// </summary>
public sealed partial class TankSimulation
{
    public bool HasCurrent => Config.WaveMaker;
    /// <summary>+1 = the pump is on the left glass pushing right, -1 = on the right glass pushing left.</summary>
    public int CurrentDir => Config.WaveMakerRight ? -1 : 1;
    /// <summary>The row the pump's nozzle sits at.</summary>
    public int CurrentY => WaterTop + (SubstrateTop - WaterTop) * 11 / 20;
    /// <summary>Where the jet comes out (just inside the glass).</summary>
    public int PumpX => Config.WaveMakerRight ? RowRight(CurrentY) - 15 : RowLeft(CurrentY) + 15;
    /// <summary>0.4..1: the pump surges and eases off.</summary>
    public double CurrentPulse { get; private set; } = 1;

    private const double CurrentBand = 15;
    private const double CurrentSpeed = 34;
    public readonly CurrentStreak[] Streaks = new CurrentStreak[26];

    /// <summary>How much of the jet reaches (x, y), 0..1, ignoring the pulse.</summary>
    public double CurrentShape(double x, double y)
    {
        if (!HasCurrent) return 0;
        double down = (x - PumpX) * CurrentDir / Math.Max(1.0, Width);   // 0 at the nozzle, ~1 at the far glass
        if (down < -0.03) return 0;
        down = Math.Max(0, down);
        double spread = 1 + down * 1.6;                                    // the jet fans out...
        double dy = (y - CurrentY) / (CurrentBand * spread);
        return Math.Exp(-dy * dy) * (1 - down * 0.5) / Math.Sqrt(spread);  // ...and slows down
    }

    /// <summary>Sideways speed of the water at (x, y) in pixels per second.</summary>
    public double CurrentVX(double x, double y) => HasCurrent ? CurrentShape(x, y) * CurrentPulse * CurrentSpeed * CurrentDir : 0;

    /// <summary>
    /// Where a filter feeder should climb to: the top ledge of a log, rock or hut. With the wave maker on it is the
    /// nearest ledge the flow reaches; without, just a nearby ledge. Ledges others are already on count less.
    /// </summary>
    public (int X, int Y)? BestClimbSpot(Shrimp self, double edge)
    {
        (int X, int Y)? best = null;
        double bestScore = double.MinValue;
        foreach (var d in Decor)
        {
            if (d.Sprite is null) continue;
            for (int x = d.Left; x < d.Left + d.Sprite.Width; x += 2)
            for (int y = Math.Max(WaterTop + 20, d.Top - 1); y < d.Top + d.Sprite.Height; y++)
            {
                if (!IsStandSpot(x, y)) continue;
                if (Math.Abs(ClampX(x, y, edge) - x) < 1)
                {
                    double dist = Math.Abs(x - self.X);
                    double score = HasCurrent
                        ? CurrentShape(x - CurrentDir * self.Type.FanDX, y + self.Type.FanDY) * 3 - dist * 0.004 + Rng.NextDouble() * 0.05   // flow first, then nearness
                        : -dist * 0.02 + Rng.NextDouble() * 0.6;                                 // nearby, some variety
                    foreach (var o in Shrimp)
                        if (o != self && o.Type.FilterFeeder && Math.Abs(o.X - x) < 18 && Math.Abs(o.Y - y) < 10) score -= 1;
                    if (score > bestScore) { bestScore = score; best = (x, y); }
                }
                break;                                                    // only the top ledge of each column
            }
        }
        return best;
    }

    private void UpdateCurrent(double dt)
    {
        if (!HasCurrent) return;
        CurrentPulse = 0.7 + 0.3 * Math.Sin(Time * 0.9);
        for (int i = 0; i < Streaks.Length; i++)
        {
            ref var s = ref Streaks[i];
            s.Life -= dt;
            double vx = CurrentVX(s.X, s.Y);
            s.X += vx * 1.4 * dt;
            int ix = (int)s.X, iy = (int)s.Y;
            if (s.Life <= 0 || Math.Abs(vx) < 3 || (uint)ix >= (uint)Width || (uint)iy >= (uint)Height || !Mask[ix, iy])
            {
                // Start a new streak near the nozzle, spread across the jet.
                s.X = PumpX + CurrentDir * Rng.NextDouble() * Width * 0.35;
                s.Y = CurrentY + (Rng.NextDouble() + Rng.NextDouble() - 1) * CurrentBand * 1.1;
                s.Life = 1 + Rng.NextDouble() * 3;
            }
        }
    }
}

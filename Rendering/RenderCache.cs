using Desktop_Shrimptank.Simulation;

namespace Desktop_Shrimptank.Rendering;

/// <summary>
/// Things the renderer keeps between frames so it doesn't redo work: the painted background,
/// the glass and tunnel masks, and reusable lists. Call <see cref="Invalidate"/> when the tank changes.
/// </summary>
public sealed class RenderCache
{
    public uint[]? Background;
    /// <summary>The tank's tunnel version the background was painted for.</summary>
    public int TunnelVersion = -1;
    public bool[]? InsideGlass;
    public bool[]? InsideTunnels;
    /// <summary>Open water (not substrate, rocks or decor): where the far-off plant silhouettes show.</summary>
    public bool[]? IsWater;
    /// <summary>Per row: red, green, blue multipliers that tint things the colour of the water at that depth.</summary>
    public float[] RowTint = Array.Empty<float>();
    public readonly List<int> GlassOutline = new();
    public readonly List<(int Index, double Alpha)> GlassShine = new();

    public readonly List<Shrimp> Burrowed = new(), Back = new(), Front = new();
    public readonly Comparison<Shrimp> ByDepth = (a, b) => Key(a).CompareTo(Key(b));
    private static double Key(Shrimp s) => s.IsOnFloor ? s.Depth : 0.5;

    public void Invalidate() => Background = null;
}

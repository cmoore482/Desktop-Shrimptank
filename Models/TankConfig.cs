namespace Desktop_Shrimptank.Models;

public enum TankSize { Small, Medium, Large }
public enum TankShape { Rectangle, Rounded, Bowl, Hexagon, Octagon, Bowfront, Flared, Capsule }
public enum ScreenCorner { BottomRight, BottomLeft, TopRight, TopLeft, FullScreen }

/// <summary>Always in front of other windows, or pinned behind all of them.</summary>
public enum TankLayer { AlwaysInFront, BehindAllWindows }

public enum DecorKind
{
    // Platforms: sit on the floor, things can be put on top of them.
    Rock, Driftwood, LargeLog, StoneTower, Spiderwood,
    // Toppers: sit on whatever platform is under them, or on the floor.
    Moss, ClayHut, Grass, TallPlant, JavaFern, RedStem,
    // Floor only.
    Carpet, Burrow,
    // Floats at the water surface.
    Duckweed,
    // Another platform (kept at the end so saved tanks keep their meaning).
    Bonsai,
}

public enum DecorPlacement { Platform, Topper, FloorOnly, Surface }

public static class DecorInfo
{
    public static DecorPlacement Placement(DecorKind k) => k switch
    {
        DecorKind.Rock or DecorKind.Driftwood or DecorKind.LargeLog or DecorKind.StoneTower or DecorKind.Spiderwood or DecorKind.Bonsai => DecorPlacement.Platform,
        DecorKind.Carpet or DecorKind.Burrow => DecorPlacement.FloorOnly,
        DecorKind.Duckweed => DecorPlacement.Surface,
        _ => DecorPlacement.Topper,
    };

    /// <summary>Plants are drawn live (they sway); everything else is a solid sprite shrimp can stand on.</summary>
    public static bool IsPlant(DecorKind k) =>
        k is DecorKind.Grass or DecorKind.TallPlant or DecorKind.JavaFern or DecorKind.RedStem or DecorKind.Carpet or DecorKind.Duckweed;

    /// <summary>Critters can go inside these.</summary>
    public static bool IsHideout(DecorKind k) => k is DecorKind.ClayHut or DecorKind.Burrow;

    public static string Name(DecorKind k) => k switch
    {
        DecorKind.TallPlant => "Tall plant",
        DecorKind.LargeLog => "Large log",
        DecorKind.StoneTower => "Stone tower",
        DecorKind.ClayHut => "Clay hut",
        DecorKind.JavaFern => "Java fern",
        DecorKind.RedStem => "Red stem plant",
        DecorKind.Carpet => "Carpet grass",
        _ => k.ToString(),
    };
}

public sealed class DecorItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DecorKind Kind { get; set; }
    /// <summary>Horizontal position as a fraction of the tank width (0..1).</summary>
    public double X { get; set; } = 0.5;
    /// <summary>Random seed so each rock or plant gets its own shape.</summary>
    public int Seed { get; set; } = Random.Shared.Next();
    /// <summary>The platform this item was dragged onto, or null if it sits on the ground.</summary>
    public Guid? ParentId { get; set; }
    /// <summary>When on a platform: pixels from the platform's centre.</summary>
    public double OffsetX { get; set; }

    /// <summary>Burrows only: which way the tunnel runs (0 = towards the middle, -1 = left, 1 = right).</summary>
    public int BurrowDirection { get; set; }
    /// <summary>Burrows only: tunnel length, 0 short, 1 medium, 2 long.</summary>
    public int BurrowLength { get; set; } = 1;
    /// <summary>Burrows only: chamber size, 0 small, 1 medium, 2 large.</summary>
    public int BurrowChamber { get; set; } = 1;
    /// <summary>Burrows only: pixels the resident crawdad has dug the chamber out by, on each side.</summary>
    public int BurrowWidenLeft { get; set; }
    public int BurrowWidenRight { get; set; }

    public override string ToString() => DecorInfo.Name(Kind);
}

public sealed class ShrimpInstance
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TypeId { get; set; } = "red-cherry";

    public override string ToString() => ShrimpCatalog.Get(TypeId).Name;
}

public sealed class DisplaySettings
{
    public bool ShowOnDesktop { get; set; }
    /// <summary>Animation frames per second: 10, 20 or 30. Lower uses less power.</summary>
    public int FrameRate { get; set; } = 20;
    public ScreenCorner Corner { get; set; } = ScreenCorner.BottomRight;
    /// <summary>The corner to go back to when leaving full screen.</summary>
    public ScreenCorner WindowedCorner { get; set; } = ScreenCorner.BottomRight;
    public TankLayer Layer { get; set; } = TankLayer.AlwaysInFront;
    /// <summary>How many screen pixels each tank pixel uses (1 to 4).</summary>
    public int PixelSize { get; set; } = 2;
    public double Opacity { get; set; } = 1.0;
    /// <summary>When on, mouse clicks go straight through the tank to whatever is underneath.</summary>
    public bool ClickThrough { get; set; }
}

public sealed class TankConfig
{
    public TankSize Size { get; set; } = TankSize.Medium;
    public TankShape Shape { get; set; } = TankShape.Rectangle;
    public string Water { get; set; } = Palettes.WaterPresets[0].Name;
    public string Substrate { get; set; } = Palettes.SubstratePresets[0].Name;
    public bool Bubbler { get; set; } = true;
    public bool LightRays { get; set; } = true;
    /// <summary>Ripples along the water surface.</summary>
    public bool Ripples { get; set; } = true;
    /// <summary>Tiny specks drifting in the water.</summary>
    public bool Particles { get; set; }
    /// <summary>Shimmering patches of light on the substrate.</summary>
    public bool Caustics { get; set; }
    /// <summary>Light ripples and twinkles over the critters' shells.</summary>
    public bool Shimmer { get; set; } = true;
    /// <summary>A pump on the side glass that makes a current across the tank.</summary>
    public bool WaveMaker { get; set; }
    /// <summary>Pump on the right glass (pushing left) instead of the left glass.</summary>
    public bool WaveMakerRight { get; set; }
    public List<DecorItem> Decor { get; set; } = new();
    public List<ShrimpInstance> Shrimp { get; set; } = new();
    public DisplaySettings Display { get; set; } = new();

    public const int MaxShrimp = 40;
    public const int MaxBurrows = 2;

    /// <summary>Puts the tank back to the starter layout (or empty), keeping the desktop settings.</summary>
    public void Reset(bool empty) => CopyTankFrom(empty ? new TankConfig() : CreateStarter());

    /// <summary>Takes the tank (size, look, decor, critters) from another config; desktop settings stay as they are.</summary>
    public void CopyTankFrom(TankConfig fresh)
    {
        Size = fresh.Size;
        Shape = fresh.Shape;
        Water = fresh.Water;
        Substrate = fresh.Substrate;
        Bubbler = fresh.Bubbler;
        LightRays = fresh.LightRays;
        Ripples = fresh.Ripples;
        Particles = fresh.Particles;
        Caustics = fresh.Caustics;
        Shimmer = fresh.Shimmer;
        WaveMaker = fresh.WaveMaker;
        WaveMakerRight = fresh.WaveMakerRight;
        Decor = fresh.Decor;
        Shrimp = fresh.Shrimp;
    }

    public (int Width, int Height) PixelDimensions => Size switch
    {
        TankSize.Small => (224, 128),
        TankSize.Large => (384, 216),
        _ => (288, 160),
    };

    public static TankConfig CreateStarter()
    {
        var log = new DecorItem { Kind = DecorKind.LargeLog, X = 0.42 };
        var tower = new DecorItem { Kind = DecorKind.StoneTower, X = 0.86 };
        return new TankConfig
        {
            Decor =
            {
                new DecorItem { Kind = DecorKind.Carpet, X = 0.22 },
                new DecorItem { Kind = DecorKind.Grass, X = 0.08 },
                new DecorItem { Kind = DecorKind.RedStem, X = 0.18 },
                log,
                new DecorItem { Kind = DecorKind.ClayHut, ParentId = log.Id, OffsetX = -22 },
                new DecorItem { Kind = DecorKind.JavaFern, ParentId = log.Id, OffsetX = 24 },
                tower,
                new DecorItem { Kind = DecorKind.Moss, ParentId = tower.Id },
                new DecorItem { Kind = DecorKind.Burrow, X = 0.68 },
                new DecorItem { Kind = DecorKind.Duckweed, X = 0.3 },
            },
        Shrimp =
        {
            new ShrimpInstance { TypeId = "red-cherry" },
            new ShrimpInstance { TypeId = "red-cherry" },
            new ShrimpInstance { TypeId = "blue-dream" },
            new ShrimpInstance { TypeId = "crystal-red" },
        },
        };
    }
}

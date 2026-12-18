namespace Desktop_Shrimptank.Models;

public enum ShrimpGenus { Neocaridina, Caridina, Other, Snail }

/// <summary>
/// One of the shrimp varieties. The art comes from Assets/Shrimp/&lt;Id&gt;.png;
/// the numbers below tune how the behaviour system treats this variety.
/// </summary>
public sealed record ShrimpType(
    string Id,
    string Name,
    ShrimpGenus Genus,
    double WalkSpeed,   // pixels per second when walking
    double Activity,    // 0..1, how often it moves instead of resting
    double SwimChance,  // 0..1, how likely a "move" is a swim instead of a walk
    double Appetite,    // 0..1, how quickly it notices food (0 = never goes to pellets or the cucumber)
    double PerchChance, // 0..1, how much it likes climbing onto rocks and wood
    double HideChance = 0.08,   // 0..1, how much it likes going into huts and burrows
    bool FilterFeeder = false,  // sits up high fanning the water instead of grazing
    bool CanSwim = true,        // crawdads walk and climb but don't swim about
    bool Territorial = false,   // chases other critters away
    bool IsSnail = false,       // crawls slowly, climbs the glass, pulls into its shell when startled
    bool Burrower = false,      // digs itself into the substrate now and then (trumpet snails)
    double ClimbChance = 0,     // 0..1, how much a snail likes climbing the side glass
    bool IsCrab = false,        // drawn face-on, walks sideways and eats from right underneath
    double FanDX = 0,           // filter feeders: where the fans are, from the feet (forwards, in pixels)
    double FanDY = -8,          //   ... and up (negative = above the feet)
    double TailBendFrom = double.NaN,  // tail-draggers: where the tail starts (px from the sprite middle, negative = behind); it bends to follow the ground
    double BodyWidth = double.NaN,     // when the art is wider than the animal (long antennae), its real length in px
    bool Boatman = false,              // water boatman: swims up for air now and then, and points where it swims
    bool RunsWhenScared = false,       // no tail to flick (isopods): turns and scurries off along the ground instead
    bool Plankton = false              // daphnia: hops and sinks out in open water, never settles
)
{
    /// <summary>Shown in the editor under the name.</summary>
    public string Description => Genus is ShrimpGenus.Other or ShrimpGenus.Snail ? Kind : Genus.ToString();

    /// <summary>Species name for the "Other" group.</summary>
    public string Kind { get; init; } = "";
}

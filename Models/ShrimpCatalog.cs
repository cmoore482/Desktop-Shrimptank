namespace Desktop_Shrimptank.Models;

/// <summary>All shrimp types the user can add. Ids match the sprite file names.</summary>
public static class ShrimpCatalog
{
    private static ShrimpType Neo(string id, string name, double speed = 12, double activity = 0.6, double swim = 0.15, double appetite = 0.7, double perch = 0.25)
        => new(id, name, ShrimpGenus.Neocaridina, speed, activity, swim, appetite, perch);

    private static ShrimpType Cari(string id, string name, double speed = 10, double activity = 0.5, double swim = 0.1, double appetite = 0.6, double perch = 0.3)
        => new(id, name, ShrimpGenus.Caridina, speed, activity, swim, appetite, perch);

    public static IReadOnlyList<ShrimpType> All { get; } = new List<ShrimpType>
    {
        // Neocaridina davidi: hardy, busy, a little more likely to swim about.
        Neo("red-cherry",        "Red Cherry"),
        Neo("bloody-mary",       "Bloody Mary"),
        Neo("orange-sakura",     "Orange Sakura"),
        Neo("yellow-goldenback", "Yellow Golden Back"),
        Neo("blue-dream",        "Blue Dream", activity: 0.55),
        Neo("blue-velvet",       "Blue Velvet", activity: 0.55),
        Neo("green-jade",        "Green Jade"),
        Neo("black-rose",        "Black Rose", activity: 0.5),
        Neo("chocolate",         "Chocolate"),
        Neo("snowball",          "Snowball", swim: 0.2),
        Neo("red-rili",          "Red Rili", swim: 0.2),
        Neo("wild-type",         "Wild Type", speed: 14, activity: 0.7, swim: 0.25, appetite: 0.8),
        Neo("blue-rili",         "Blue Rili", swim: 0.2),
        Neo("orange-rili",       "Orange Rili", swim: 0.2),
        Neo("carbon-rili",       "Carbon Rili", swim: 0.2),
        Neo("blue-diamond",      "Blue Diamond", activity: 0.55),
        Neo("fire-red",          "Fire Red"),
        Neo("jelly",             "Jelly"),
        Neo("blue-jelly",        "Blue Jelly"),
        Neo("yellow-neon",       "Yellow Neon"),
        Neo("white-pearl",       "White Pearl"),
        Neo("sunkist", "Sunkist"),
        Neo("pumpkin", "Pumpkin"),
        Neo("green-babaulti", "Green Babaulti"),
        Neo("yellow-fire", "Yellow Fire"),
        Neo("black-diamond", "Black Diamond"),
        Neo("green-rili", "Green Rili"),
        Neo("red-goldenback", "Red Golden Back"),
        Neo("aqua-blue", "Aqua Blue"),
        Neo("rainbow-rili", "Rainbow Rili"),
        Neo("red-sakura", "Red Sakura"),
        Neo("camo", "Camo"),
        Neo("emerald", "Emerald"),
        Neo("blue-pearl", "Blue Pearl"),
        Neo("purple-rili", "Purple Rili"),
        Neo("black-goldenback", "Black Golden Back"),

        // Caridina: calmer, graze more, like to sit on rocks.
        Cari("crystal-red",      "Crystal Red"),
        Cari("crystal-black",    "Crystal Black"),
        Cari("blue-bolt",        "Blue Bolt", activity: 0.45),
        Cari("panda",            "Panda", activity: 0.45),
        Cari("king-kong",        "King Kong", activity: 0.4, perch: 0.4),
        Cari("wine-red",         "Wine Red", activity: 0.45),
        Cari("blue-shadow",      "Blue Shadow"),
        Cari("galaxy-pinto",     "Galaxy Pinto", activity: 0.45),
        Cari("tiger",            "Tiger", speed: 12, activity: 0.6, swim: 0.15),
        Cari("orange-eye-blue-tiger", "Orange Eye Blue Tiger", speed: 12, activity: 0.55),
        Cari("tangerine-tiger",  "Tangerine Tiger", speed: 12, activity: 0.6),
        Cari("red-mosura",       "Red Mosura", activity: 0.45),
        Cari("black-mosura",     "Black Mosura", activity: 0.45),
        Cari("snow-white",       "Snow White"),
        Cari("golden-bee",       "Golden Bee"),
        Cari("red-ruby",         "Red Ruby", activity: 0.45),
        Cari("shadow-panda",     "Shadow Panda", activity: 0.45),
        Cari("red-pinto",        "Red Pinto", activity: 0.45),
        Cari("sulawesi-cardinal","Sulawesi Cardinal", speed: 11, activity: 0.55),
        Cari("red-tiger",        "Red Tiger", speed: 12, activity: 0.6, swim: 0.15),
        Cari("red-shadow", "Red Shadow"),
        Cari("blue-zebra", "Blue Zebra"),
        Cari("fishbone-red", "Fishbone Red"),
        Cari("skunk-pinto", "Skunk Pinto"),
        Cari("black-tiger", "Black Tiger"),
        Cari("blue-tiger", "Blue Tiger"),
        Cari("tibee", "Tibee"),
        Cari("yellow-nose", "Yellow Nose"),
        Cari("harlequin", "Harlequin"),
        Cari("blue-leg-poso", "Blue Leg Poso"),
        Cari("white-orchid", "White Orchid"),
        Cari("red-line", "Red Line"),
        Cari("galaxy-fishbone", "Galaxy Fishbone"),
        Cari("blue-bee", "Blue Bee"),
        Cari("aura-blue", "Aura Blue"),
        Cari("amano",            "Amano", speed: 16, activity: 0.8, swim: 0.2, appetite: 1.0, perch: 0.2),

        // Others: filter feeders that perch and fan, and a small crawdad.
        new ShrimpType("bamboo-shrimp", "Bamboo Shrimp", ShrimpGenus.Other, 8, 0.3, 0.1, 0, 0.95, HideChance: 0, FilterFeeder: true, FanDX: 38, FanDY: -16, TailBendFrom: -9) { Kind = "Atyopsis, filter feeder" },
        new ShrimpType("thai-micro-crab", "Thai Micro Crab", ShrimpGenus.Other, 9, 0.5, 0, 0.6, 0.2, HideChance: 0.35, CanSwim: false, IsCrab: true) { Kind = "Limnopilos, tiny hairy crab" },
        new ShrimpType("scud", "Scud", ShrimpGenus.Other, 12, 0.85, 0.35, 0.9, 0.1, HideChance: 0.12) { Kind = "Gammarus, amphipod that scurries on its side" },
        new ShrimpType("triops", "Triops", ShrimpGenus.Other, 16, 0.9, 0.5, 0.95, 0.05, HideChance: 0.04, Burrower: true, BodyWidth: 34) { Kind = "Tadpole shrimp, ploughs the gravel and digs in" },
        new ShrimpType("isopod", "Water Louse", ShrimpGenus.Other, 8, 0.7, 0, 0.8, 0.3, HideChance: 0.07, CanSwim: false, BodyWidth: 22, RunsWhenScared: true) { Kind = "Asellus isopod, crawls over leaves and gravel" },
        new ShrimpType("orange-isopod", "Orange Water Louse", ShrimpGenus.Other, 8, 0.7, 0, 0.8, 0.3, HideChance: 0.07, CanSwim: false, BodyWidth: 22, RunsWhenScared: true) { Kind = "Asellus isopod, orange morph" },
        new ShrimpType("white-isopod", "White Water Louse", ShrimpGenus.Other, 8, 0.7, 0, 0.8, 0.3, HideChance: 0.07, CanSwim: false, BodyWidth: 22, RunsWhenScared: true) { Kind = "Asellus isopod, white morph" },
        new ShrimpType("daphnia", "Daphnia", ShrimpGenus.Other, 7, 1, 1, 0, 0, HideChance: 0, Plankton: true) { Kind = "Water flea, hops about in open water" },
        new ShrimpType("ghost-shrimp", "Ghost Shrimp", ShrimpGenus.Other, 17, 0.8, 0.3, 1.0, 0.3, HideChance: 0.1) { Kind = "Palaemonetes, see-through scavenger" },
        // Snails: slow crawlers that clean up, climb the glass and rocks, and hide in their shells.
        new ShrimpType("trumpet-snail", "Trumpet Snail", ShrimpGenus.Snail, 3, 0.5, 0, 0.6, 0.1, HideChance: 0, CanSwim: false, IsSnail: true, Burrower: true, ClimbChance: 0.15) { Kind = "Malaysian trumpet, digs in" },
        new ShrimpType("bladder-snail", "Bladder Snail", ShrimpGenus.Snail, 5, 0.75, 0, 0.8, 0.3, HideChance: 0, CanSwim: false, IsSnail: true, ClimbChance: 0.45) { Kind = "Physa, small and quick" },
        new ShrimpType("ramshorn-snail", "Ramshorn Snail", ShrimpGenus.Snail, 3, 0.55, 0, 0.8, 0.35, HideChance: 0, CanSwim: false, IsSnail: true, ClimbChance: 0.3) { Kind = "Planorbid, red coiled shell" },
        new ShrimpType("nerite-snail", "Nerite Snail", ShrimpGenus.Snail, 3, 0.6, 0, 0.5, 0.35, HideChance: 0, CanSwim: false, IsSnail: true, ClimbChance: 0.5) { Kind = "Zebra nerite, algae eater" },
        new ShrimpType("dwarf-crawdad", "Dwarf Crawdad", ShrimpGenus.Other, 11, 0.6, 0, 0.9, 0, HideChance: 0.25, CanSwim: false, Territorial: true, BodyWidth: 62) { Kind = "Cambarellus, orange dwarf crayfish" },
        new ShrimpType("blue-dwarf-crawdad", "Blue Dwarf Crawdad", ShrimpGenus.Other, 11, 0.6, 0, 0.9, 0, HideChance: 0.25, CanSwim: false, Territorial: true, BodyWidth: 62) { Kind = "Cambarellus, blue dwarf crayfish" },
    };

    private static readonly Dictionary<string, ShrimpType> ById = All.ToDictionary(t => t.Id);

    /// <summary>False for types that were removed from the app (old saved tanks may still list them).</summary>
    public static bool Exists(string id) => ById.ContainsKey(id);

    public static ShrimpType Get(string id) => ById.TryGetValue(id, out var t) ? t : All[0];
}

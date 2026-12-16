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
        Cari("amano",            "Amano", speed: 16, activity: 0.8, swim: 0.2, appetite: 1.0, perch: 0.2),

        // Others: filter feeders that perch and fan, and a small crawdad.
        new ShrimpType("bamboo-shrimp", "Bamboo Shrimp", ShrimpGenus.Other, 8, 0.3, 0.1, 0.2, 0.95, FilterFeeder: true) { Kind = "Atyopsis, filter feeder" },
        new ShrimpType("vampire-shrimp", "Vampire Shrimp", ShrimpGenus.Other, 7, 0.25, 0.05, 0.2, 0.9, HideChance: 0.15, FilterFeeder: true) { Kind = "Atya, filter feeder" },
        new ShrimpType("ghost-shrimp", "Ghost Shrimp", ShrimpGenus.Other, 17, 0.8, 0.3, 1.0, 0.3, HideChance: 0.1) { Kind = "Palaemonetes, see-through scavenger" },
        // Snails: slow crawlers that clean up, climb the glass and rocks, and hide in their shells.
        new ShrimpType("rabbit-snail", "Rabbit Snail", ShrimpGenus.Snail, 3, 0.5, 0, 0.7, 0.3, HideChance: 0, CanSwim: false, IsSnail: true, ClimbChance: 0.15) { Kind = "Tylomelania, big and gentle" },
        new ShrimpType("trumpet-snail", "Trumpet Snail", ShrimpGenus.Snail, 3, 0.5, 0, 0.6, 0.1, HideChance: 0, CanSwim: false, IsSnail: true, Burrower: true, ClimbChance: 0.15) { Kind = "Malaysian trumpet, digs in" },
        new ShrimpType("bladder-snail", "Bladder Snail", ShrimpGenus.Snail, 5, 0.75, 0, 0.8, 0.3, HideChance: 0, CanSwim: false, IsSnail: true, ClimbChance: 0.45) { Kind = "Physa, small and quick" },
        new ShrimpType("ramshorn-snail", "Ramshorn Snail", ShrimpGenus.Snail, 3, 0.55, 0, 0.8, 0.35, HideChance: 0, CanSwim: false, IsSnail: true, ClimbChance: 0.3) { Kind = "Planorbid, red coiled shell" },
        new ShrimpType("nerite-snail", "Nerite Snail", ShrimpGenus.Snail, 3, 0.6, 0, 0.5, 0.35, HideChance: 0, CanSwim: false, IsSnail: true, ClimbChance: 0.5) { Kind = "Zebra nerite, algae eater" },
        new ShrimpType("dwarf-crawdad", "Dwarf Crawdad", ShrimpGenus.Other, 11, 0.6, 0, 0.9, 0, HideChance: 0.25, CanSwim: false, Territorial: true) { Kind = "Cambarellus, orange dwarf crayfish" },
        new ShrimpType("blue-dwarf-crawdad", "Blue Dwarf Crawdad", ShrimpGenus.Other, 11, 0.6, 0, 0.9, 0, HideChance: 0.25, CanSwim: false, Territorial: true) { Kind = "Cambarellus, blue dwarf crayfish" },
    };

    private static readonly Dictionary<string, ShrimpType> ById = All.ToDictionary(t => t.Id);

    public static ShrimpType Get(string id) => ById.TryGetValue(id, out var t) ? t : All[0];
}

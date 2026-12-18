using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Desktop_Shrimptank.Models;

namespace Desktop_Shrimptank.Services;

/// <summary>A saved tank as shown in the open-a-tank list.</summary>
public sealed record SavedTank(string Name, DateTime Saved, int Critters, int Decor)
{
    public string Details => $"{Critters} critters, {Decor} decor · saved {Saved:MMM d, h:mm tt}";
}

/// <summary>
/// Named tanks, one file each in %AppData%\DesktopShrimptank\Tanks\&lt;name&gt;.json.
/// Only the tank itself is stored there; desktop settings stay in tank.json and apply to every tank.
/// </summary>
public static class TankLibrary
{
    public static string Folder { get; } = Path.Combine(SettingsStore.Folder, "Tanks");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Turns what the user typed into a safe file name (and back into a tidy display name).</summary>
    public static string CleanName(string name)
    {
        var bad = Path.GetInvalidFileNameChars();
        var chars = name.Trim().Select(c => bad.Contains(c) ? '-' : c).ToArray();
        var clean = new string(chars).Trim('.', ' ');
        return clean.Length > 60 ? clean[..60] : clean;
    }

    private static string PathFor(string name) => Path.Combine(Folder, CleanName(name) + ".json");

    public static bool Exists(string name) => File.Exists(PathFor(name));

    public static List<SavedTank> List()
    {
        var list = new List<SavedTank>();
        if (!Directory.Exists(Folder)) return list;
        foreach (var file in Directory.EnumerateFiles(Folder, "*.json"))
        {
            var t = Read(file);
            list.Add(new SavedTank(Path.GetFileNameWithoutExtension(file), File.GetLastWriteTime(file),
                t?.Shrimp.Count ?? 0, t?.Decor.Count ?? 0));
        }
        return list.OrderByDescending(t => t.Saved).ToList();
    }

    public static TankConfig? Load(string name) => Read(PathFor(name));

    public static void Save(string name, TankConfig config)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(PathFor(name), JsonSerializer.Serialize(config, Options));
        }
        catch (Exception)
        {
            // Ignore: losing one save is better than crashing.
        }
    }

    public static void Delete(string name)
    {
        try { File.Delete(PathFor(name)); } catch (Exception) { }
    }

    /// <summary>
    /// The first time this version runs, the tank you already had is kept as a saved tank called "My tank",
    /// since the app now starts with a blank tank.
    /// </summary>
    public static void KeepExistingTank(TankConfig current)
    {
        if (Directory.Exists(Folder) && Directory.EnumerateFiles(Folder, "*.json").Any()) return;
        if (current.Decor.Count == 0 && current.Shrimp.Count == 0) return;
        Save("My tank", current);
    }

    private static TankConfig? Read(string path)
    {
        try
        {
            var cfg = File.Exists(path) ? JsonSerializer.Deserialize<TankConfig>(File.ReadAllText(path), Options) : null;
            cfg?.Shrimp.RemoveAll(s => !Desktop_Shrimptank.Models.ShrimpCatalog.Exists(s.TypeId));   // critters that were taken out of the app
            return cfg;
        }
        catch (Exception)
        {
            return null;
        }
    }
}

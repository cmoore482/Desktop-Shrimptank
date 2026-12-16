using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Desktop_Shrimptank.Models;

namespace Desktop_Shrimptank.Services;

/// <summary>Saves the tank to %AppData%\DesktopShrimptank\tank.json so it comes back after a restart.</summary>
public static class SettingsStore
{
    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopShrimptank");

    private static string FilePath => Path.Combine(Folder, "tank.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static TankConfig Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<TankConfig>(File.ReadAllText(FilePath), Options) ?? TankConfig.CreateStarter();
        }
        catch (Exception)
        {
            // A broken settings file should never stop the app from starting.
        }
        return TankConfig.CreateStarter();
    }

    public static void Save(TankConfig config)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(config, Options));
        }
        catch (Exception)
        {
            // Ignore: losing one save is better than crashing.
        }
    }
}

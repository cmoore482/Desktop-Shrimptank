namespace Desktop_Shrimptank.Models;

/// <summary>Colours are packed as 0xAARRGGBB.</summary>
public sealed record WaterPreset(string Name, uint Top, uint Bottom);
public sealed record SubstratePreset(string Name, uint Light, uint Mid, uint Dark);

public static class Palettes
{
    /// <summary>The dark outline colour from the reference shrimp, used for all pixel outlines.</summary>
    public const uint Outline = 0xFF472D3D;

    public static IReadOnlyList<WaterPreset> WaterPresets { get; } = new[]
    {
        new WaterPreset("Clear blue",  0xFF7FD4E8, 0xFF2E6E9E),
        new WaterPreset("Planted green", 0xFF8EDCC0, 0xFF2D6B5A),
        new WaterPreset("Blackwater",  0xFFC9A46A, 0xFF5A3A28),
        new WaterPreset("Night",       0xFF3A4E8C, 0xFF141A38),
    };

    public static IReadOnlyList<SubstratePreset> SubstratePresets { get; } = new[]
    {
        new SubstratePreset("Aquasoil",   0xFF5A4440, 0xFF3D2C2E, 0xFF2A1D22),
        new SubstratePreset("Sand",       0xFFF2DCA0, 0xFFD9B878, 0xFFB08A58),
        new SubstratePreset("Gravel",     0xFFA8A8B0, 0xFF76727E, 0xFF4E4A58),
        new SubstratePreset("White sand", 0xFFFFFFFF, 0xFFE4E8EC, 0xFFBCC4CC),
    };

    public static WaterPreset Water(string name) => WaterPresets.FirstOrDefault(p => p.Name == name) ?? WaterPresets[0];
    public static SubstratePreset Substrate(string name) => SubstratePresets.FirstOrDefault(p => p.Name == name) ?? SubstratePresets[0];
}

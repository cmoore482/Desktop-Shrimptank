namespace Desktop_Shrimptank.Services;

/// <summary>A small image kept as raw 0xAARRGGBB pixels so the renderer can copy it pixel by pixel.</summary>
public sealed class PixelSprite
{
    public int Width { get; }
    public int Height { get; }
    public uint[] Pixels { get; }

    /// <summary>For huts: the x of the doorway inside the sprite, where critters go in.</summary>
    public int? DoorX { get; init; }

    public PixelSprite(int width, int height, uint[] pixels)
    {
        Width = width;
        Height = height;
        Pixels = pixels;
    }
}

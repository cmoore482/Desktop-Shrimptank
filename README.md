# Desktop Shrimptank

A pixel-art shrimp tank that lives in a corner of your screen while you work.
C# / WPF / .NET 10.

## Running it

Open `Desktop Shrimptank.slnx` in Visual Studio and press **F5**.

- The **tank editor** opens first. Pick a tank size, water, substrate and decor, add shrimp, then press **Apply to desktop**.
- The tank then sits in the corner you picked. Right-click it (or the shrimp icon in the system tray) for options:
  **Always in front**, **Behind all windows**, **Let clicks pass through**, **Feed shrimp**, **Open tank editor**, **Exit**.
- Click the glass to startle shrimp. Double-click to drop food at that spot.
- Settings are saved to `%AppData%\DesktopShrimptank\tank.json`.

## How the code is laid out

| Folder | What's in it |
| --- | --- |
| `Models/` | Plain data: the 32 critter types (`ShrimpCatalog.cs`), the saved tank (`TankConfig.cs`), water and substrate colours (`Palettes.cs`). |
| `Simulation/` | Things that move. `Shrimp.cs` is each shrimp's behaviour; `TankSimulation.cs` holds the tank, food and bubbles. |
| `Rendering/` | Pixel drawing. `TankRenderer.cs` paints a frame into a `PixelBuffer`; `DecorArt.cs` makes rocks, driftwood and moss; `TankEngine.cs` runs the 30 fps loop. |
| `Controls/TankView.cs` | Shows the tank with crisp, whole-number pixel scaling and handles clicks and decor dragging. |
| `Windows/OverlayWindow.*` | The borderless desktop tank, its corner placement and the front/behind layering. |
| `Services/` | Saving settings, loading sprites, and the tray icon. |
| `MainWindow.*` | The tank editor. |

## Shrimp behaviour

Each shrimp runs a small state machine (`Simulation/Shrimp.cs`):

- **Graze**: stands and picks at the ground.
- **Rest**: sits still for a while.
- **Wander**: walks along the floor, or along the rock it's on, drifting forwards and back in the tank.
- **Swim**: swims up to a spot in the water, or up onto a rock, driftwood or moss.
- **Sink**: drifts back down and lands on whatever is below.
- **SeekFood / Eat**: walks to food on the floor and eats it until it's gone.
- **Flee**: darts backwards when you tap the glass near it.
- **GoHide / Hidden**: goes into a clay hut for a while, then comes back out.
- **Burrowing**: walks down a burrow's tunnel to the chamber, potters about where you can see it through the soil, then walks back up.

**Feeding:** *Feed pellets* drops pellets; critters line up with their mouths over a pellet and nibble it smaller until it's gone.
*Add cucumber* pushes a cucumber slice on a skewer into the substrate; critters swim over, cling to it and eat it down over a few minutes.

**Snails** (trumpet, bladder, ramshorn, nerite) crawl slowly, climb rocks, the side glass and the "ceiling" (the underside of the
water surface), sometimes let go and float slowly down, and pull into their shells when startled. Trumpet snails dig into the substrate.

**Tilt:** every critter turns to match what it's on (rock slopes, tunnels, walls, ceiling, and nose-up/down while swimming).
`Rendering/SpriteRotator.cs` turns sprites in 15-degree steps with crisp pixels and caches the results.

Filter feeders (bamboo shrimp) head for high perches and fan the water for a long time; bamboo shrimp never go into huts or burrows. The Thai micro crab is a tiny, shy crab that scuttles sideways and likes to hide.
The dwarf crawdad can't swim; it marches at nearby critters, which makes them dart off, and loves burrows.

## Decor and stacking

- **Platforms** (rock, driftwood, large log, stone tower, spiderwood) sit on the floor.
- **Toppers** (clay hut, moss and the plants) sit on the ground, unless you drag them onto a platform. Then they sit on it and move with it.
- **Carpet grass** and **burrows** stay on the floor (carpet leaves burrow mouths clear); **duckweed** floats at the surface.
- **Burrows** (up to 2) are ant-farm style: the substrate gets deeper and shows the tunnels in cross-section.
- Critters are always drawn in front of rocks, wood and huts. Plants can hide critters near the back glass.
- **Reset to starter tank** and **Empty tank** in the editor reset the tank but keep the desktop settings.
- Critters can stand on any ledge of any platform, so towers and spiderwood give perches at many heights.

## Tank shapes

Rectangle, rounded corners, fishbowl and hexagon. The shape is a pixel mask (`Simulation/TankShapes.cs`);
everything outside it is transparent on the desktop, and critters are kept inside it.

Each type's numbers in `ShrimpCatalog.cs` (`Activity`, `SwimChance`, `Appetite`, `PerchChance`, `WalkSpeed`) decide how often it does each one.
Caridina are a bit calmer and like rocks more; Amano are the busiest eaters.

## Shrimp art

Sprites are in `Assets/Shrimp/`, one per type, named after the type id:

- `<id>.png`: standing frame (required)
- `<id>_walk.png`: second frame, used for walking, swimming and grazing (optional)

Rules: face **right**, transparent background, any size (the current ones are 42×22). Feet sit on the bottom row.
To try new art without rebuilding, put PNGs in `%AppData%\DesktopShrimptank\Sprites` (the editor's **Open art folder** button opens it)
and press **Reload art**. Files there win over the built-in ones.

## Desktop background (wallpaper) mode

In the editor, under **On your desktop**, choose **My desktop background (behind icons)** (or use the tray menu's
**Use as desktop background**). The tank is resized to fill the main screen and placed behind the desktop icons
(`Interop/DesktopHost.cs`, which handles both older Windows and Windows 11 24H2+). The pixel size slider sets how chunky it is.
Clicks go to the desktop as normal, so feed the shrimp from the tray icon. Your normal wallpaper comes back when you turn it off or exit.

## Performance

- Everything that doesn't move (water, substrate, tunnels, rocks, wood, huts, glass) is painted once into a cached
  background (`Rendering/RenderCache.cs`). Each frame copies it and draws only critters, plants, food and bubbles.
- The default is 20 frames per second; **Animation** in the editor offers 10 (battery saver), 20 or 30.
- The tank stops completely (0% CPU) when nothing is visible: the editor is closed or minimised and the tank isn't on the desktop,
  the PC is locked, or the tank is behind everything (wallpaper or "behind all windows") and a maximised or full-screen window is covering it.
- No allocations per frame in the renderer; sprite thumbnails are cached.

## Known limits

- "Behind all windows" uses the normal Windows "bottom of the stack" position. **Win+D** (show desktop) will hide the tank until you click back into a window.
- The corner tank and the wallpaper use the main monitor.

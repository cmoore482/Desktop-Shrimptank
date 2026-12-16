using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Desktop_Shrimptank.Models;
using Desktop_Shrimptank.Simulation;

namespace Desktop_Shrimptank.Rendering;

/// <summary>
/// Runs the tank: a few times a second it moves the critters and repaints the shared bitmap.
/// The editor preview and the desktop tank both show this same bitmap.
/// It stops completely while nothing is on screen, so it costs nothing in the background.
/// </summary>
public sealed class TankEngine
{
    public TankConfig Config { get; }
    public TankSimulation Sim { get; }
    public WriteableBitmap Bitmap { get; private set; } = null!;

    /// <summary>The raw pixels of the latest frame (0xAARRGGBB), for the full-screen background window.</summary>
    public PixelBuffer Buffer => _buffer;

    /// <summary>Raised after every new frame is drawn.</summary>
    public event Action? Frame;

    /// <summary>Raised when the tank size changes and views need to re-measure.</summary>
    public event Action? BitmapChanged;

    private PixelBuffer _buffer = null!;
    private readonly RenderCache _cache = new();
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _last;
    private bool _running;

    public TankEngine(TankConfig config)
    {
        Config = config;
        Sim = new TankSimulation(config);
        CreateBitmap();
        _timer = new DispatcherTimer(DispatcherPriority.Render);
        _timer.Tick += (_, _) => Tick();
        ApplyFrameRate();
    }

    /// <summary>Start or stop animating. Stopped, the app uses no CPU for the tank.</summary>
    public bool Running
    {
        get => _running;
        set
        {
            if (_running == value) return;
            _running = value;
            if (value)
            {
                _last = _clock.Elapsed.TotalSeconds; // don't jump ahead after a pause
                _timer.Start();
            }
            else _timer.Stop();
        }
    }

    public void ApplyFrameRate()
    {
        int fps = Config.Display.FrameRate is 10 or 20 or 30 ? Config.Display.FrameRate : 20;
        _timer.Interval = TimeSpan.FromMilliseconds(1000.0 / fps);
    }

    /// <summary>Wallpaper mode sizes the tank to the screen; null goes back to the Size setting.</summary>
    public void SetSizeOverride((int Width, int Height)? size)
    {
        Sim.SizeOverride = size;
        ApplyConfig();
    }

    /// <summary>Call after changing <see cref="Config"/>.</summary>
    public void ApplyConfig()
    {
        Sim.Rebuild(Config);
        _cache.Invalidate();
        ApplyFrameRate();
        if (Bitmap.PixelWidth != Sim.Width || Bitmap.PixelHeight != Sim.Height)
        {
            CreateBitmap();
            BitmapChanged?.Invoke();
        }
        Draw();
    }

    /// <summary>Call when sprite art is reloaded.</summary>
    public void Redraw()
    {
        _cache.Invalidate();
        SpriteRotator.Clear();
        Draw();
    }

    private void CreateBitmap()
    {
        _buffer = new PixelBuffer(Sim.Width, Sim.Height);
        Bitmap = new WriteableBitmap(Sim.Width, Sim.Height, 96, 96, PixelFormats.Bgra32, null);
    }

    private void Tick()
    {
        double now = _clock.Elapsed.TotalSeconds;
        double dt = now - _last;
        _last = now;
        Sim.Update(dt);
        Draw();
    }

    private void Draw()
    {
        TankRenderer.Render(Sim, _buffer, _cache);
        Bitmap.WritePixels(new Int32Rect(0, 0, _buffer.Width, _buffer.Height), _buffer.Pixels, _buffer.Width * 4, 0);
        Frame?.Invoke();
    }
}

using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Desktop_Shrimptank.Models;
using Desktop_Shrimptank.Rendering;
using Desktop_Shrimptank.Simulation;

namespace Desktop_Shrimptank.Controls;

/// <summary>
/// Shows the tank bitmap with hard pixel edges. Each tank pixel becomes a whole number of screen pixels.
/// Click the glass to startle shrimp, double-click to drop food.
/// In edit mode, decor can be dragged left and right.
/// </summary>
public sealed class TankView : FrameworkElement
{
    /// <summary>Screen pixels per tank pixel. 0 means "as big as fits".</summary>
    public static readonly DependencyProperty PixelSizeProperty = DependencyProperty.Register(
        nameof(PixelSize), typeof(int), typeof(TankView),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public int PixelSize
    {
        get => (int)GetValue(PixelSizeProperty);
        set => SetValue(PixelSizeProperty, value);
    }

    public bool EditMode { get; set; }

    /// <summary>Stretch the tank to fill the space, even if that's not a whole number of screen pixels per tank pixel.</summary>
    public bool FillSpace { get => _fill; set { _fill = value; InvalidateMeasure(); InvalidateVisual(); } }
    private bool _fill;

    /// <summary>Raised when a decor drag ends, so the new position can be saved.</summary>
    public event Action? DecorMoved;

    private static TankEngine Engine => App.Engine;
    /// <summary>False in the Visual Studio designer, where the app (and its tank engine) never starts.</summary>
    private static bool Ready => (object?)App.Engine is not null;
    private DecorItem? _dragging;
    private double _grabOffset;

    public TankView()
    {
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        Loaded += (_, _) => { if (Ready) Engine.BitmapChanged += OnBitmapChanged; };
        Unloaded += (_, _) => { if (Ready) Engine.BitmapChanged -= OnBitmapChanged; };
    }

    private void OnBitmapChanged()
    {
        InvalidateMeasure();
        InvalidateVisual();
    }

    private DpiScale Dpi => VisualTreeHelper.GetDpi(this);

    protected override Size MeasureOverride(Size availableSize)
    {
        if (PixelSize <= 0 || FillSpace || !Ready) return new Size(0, 0); // fill whatever space the layout gives us
        var dpi = Dpi;
        return new Size(Engine.Sim.Width * PixelSize / dpi.DpiScaleX, Engine.Sim.Height * PixelSize / dpi.DpiScaleY);
    }

    /// <summary>Where the tank is drawn inside this control, snapped to whole screen pixels.</summary>
    private Rect TankRect()
    {
        var dpi = Dpi;
        int w = Engine.Sim.Width, h = Engine.Sim.Height;
        if (FillSpace)
        {
            double f = Math.Min(ActualWidth / w, ActualHeight / h);
            double fw = w * f, fh = h * f;
            return new Rect((ActualWidth - fw) / 2, (ActualHeight - fh) / 2, fw, fh);
        }
        int scale = PixelSize > 0
            ? PixelSize
            : Math.Max(1, (int)Math.Floor(Math.Min(ActualWidth * dpi.DpiScaleX / w, ActualHeight * dpi.DpiScaleY / h)));
        double width = w * scale / dpi.DpiScaleX, height = h * scale / dpi.DpiScaleY;
        double x = Math.Round((ActualWidth - width) / 2 * dpi.DpiScaleX) / dpi.DpiScaleX;
        double y = Math.Round((ActualHeight - height) / 2 * dpi.DpiScaleY) / dpi.DpiScaleY;
        return new Rect(Math.Max(0, x), Math.Max(0, y), width, height);
    }

    protected override void OnRender(DrawingContext dc)
    {
        // A transparent background so the whole area receives mouse clicks.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (!Ready || Engine.Bitmap is null) return;   // designer preview: nothing to draw
        dc.DrawImage(Engine.Bitmap, TankRect());
    }

    private Point ToTank(Point p)
    {
        var r = TankRect();
        return new Point((p.X - r.X) / r.Width * Engine.Sim.Width, (p.Y - r.Y) / r.Height * Engine.Sim.Height);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (!Ready) return;
        var p = ToTank(e.GetPosition(this));
        if (e.ClickCount == 2)
        {
            Engine.Sim.DropFood(p.X);
            e.Handled = true;
            return;
        }
        if (EditMode && HitDecor(p) is { } d)
        {
            _dragging = d.Item;
            _grabOffset = p.X - d.BaseX;
            CaptureMouse();
            Cursor = Cursors.SizeWE;
        }
        else
        {
            Engine.Sim.Startle(p.X, p.Y);
        }
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!Ready) return;
        if (_dragging is null) return;
        var p = ToTank(e.GetPosition(this));
        var sim = Engine.Sim;
        double x = p.X - _grabOffset;
        var item = _dragging;
        item.X = Math.Clamp(x / sim.Width, 0.04, 0.96);
        item.ParentId = null;

        // Huts, moss and plants only go onto a platform when you drag them onto it.
        // Platforms stack too: drag one up onto the top half of another.
        var placement = DecorInfo.Placement(item.Kind);
        if (placement is DecorPlacement.Topper or DecorPlacement.Platform)
        {
            bool stacking = placement == DecorPlacement.Platform;
            var platform = sim.Decor
                .Where(d => d.Sprite is not null && DecorInfo.Placement(d.Item.Kind) == DecorPlacement.Platform)
                .Where(d => !stacking || !IsSelfOrAbove(d.Item, item))
                .LastOrDefault(d => p.X >= d.Left && p.X < d.Left + d.Sprite!.Width && p.Y >= d.Top - 12
                                    && p.Y < d.Top + (stacking ? d.Sprite.Height * 0.5 : d.Sprite.Height));
            if (platform is not null)
            {
                item.ParentId = platform.Item.Id;
                double half = platform.Sprite!.Width / 2.0 - 2;
                item.OffsetX = Math.Clamp(x - platform.BaseX, -half, half);
            }
        }
        Engine.ApplyConfig();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!Ready) return;
        if (_dragging is null) return;
        _dragging = null;
        ReleaseMouseCapture();
        Cursor = null;
        DecorMoved?.Invoke();
    }

    /// <summary>True if <paramref name="d"/> is <paramref name="item"/> or sits somewhere on top of it (so it can't be its base).</summary>
    private bool IsSelfOrAbove(DecorItem d, DecorItem item)
    {
        var all = Engine.Config.Decor;
        for (int i = 0; i < 16; i++)
        {
            if (d.Id == item.Id) return true;
            if (d.ParentId is not Guid pid || all.FirstOrDefault(x => x.Id == pid) is not { } up) return false;
            d = up;
        }
        return true;
    }

    /// <summary>Finds the decor under a tank point. Plants are hit near their base.</summary>
    private PlacedDecor? HitDecor(Point p)
    {
        foreach (var d in Engine.Sim.Decor.AsEnumerable().Reverse())
        {
            if (d.Sprite is { } s)
            {
                if (p.X >= d.Left && p.X < d.Left + s.Width && p.Y >= d.Top && p.Y < d.Top + s.Height) return d;
            }
            else if (d.Item.Kind == DecorKind.Duckweed)
            {
                if (Math.Abs(p.X - d.BaseX) <= 25 && p.Y < Engine.Sim.WaterTop + 10) return d;
            }
            else
            {
                double reachUp = d.Item.Kind is DecorKind.TallPlant or DecorKind.RedStem ? 60 : 30;
                if (Math.Abs(p.X - d.BaseX) <= 10 && p.Y > d.BaseY - reachUp && p.Y < d.BaseY + 8) return d;
            }
        }
        return null;
    }
}

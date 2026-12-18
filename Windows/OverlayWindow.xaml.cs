using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Desktop_Shrimptank.Interop;
using Desktop_Shrimptank.Models;

namespace Desktop_Shrimptank.Windows;

/// <summary>
/// The small borderless tank that sits in a corner of the screen.
/// It is either always in front of other windows, or kept behind all of them.
/// </summary>
public partial class OverlayWindow : Window
{
    private IntPtr _hwnd;
    private const int HotKeyId = 0x5348;
    private DisplaySettings Display => App.Engine.Config.Display;

    public OverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        SizeChanged += (_, _) => PositionInCorner();
        App.Engine.BitmapChanged += PositionInCornerLater;
        Closed += (_, _) => App.Engine.BitmapChanged -= PositionInCornerLater;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        // Ctrl+Alt+F anywhere: in and out of full screen, even when the tank can't be clicked.
        NativeMethods.RegisterHotKey(_hwnd, HotKeyId, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, 0x46);
        Closed += (_, _) => NativeMethods.UnregisterHotKey(_hwnd, HotKeyId);
        ApplyDisplay();
    }

    /// <summary>Applies layer, size, opacity and click-through from the settings.</summary>
    public void ApplyDisplay()
    {
        bool full = Display.Corner == ScreenCorner.FullScreen;
        View.FillSpace = full;
        View.PixelSize = Math.Clamp(Display.PixelSize, 1, 4);
        SizeToContent = full ? SizeToContent.Manual : SizeToContent.WidthAndHeight;
        Opacity = Math.Clamp(Display.Opacity, 0.2, 1);
        if (_hwnd == IntPtr.Zero) return;

        // App window: the tank has the program's taskbar button. No-activate: clicking it never steals focus.
        long ex = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        ex &= ~NativeMethods.WS_EX_TOOLWINDOW;
        ex |= NativeMethods.WS_EX_APPWINDOW | NativeMethods.WS_EX_NOACTIVATE;
        if (Display.ClickThrough) ex |= NativeMethods.WS_EX_TRANSPARENT;
        else ex &= ~NativeMethods.WS_EX_TRANSPARENT;
        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(ex));

        if (Display.Layer == TankLayer.AlwaysInFront)
        {
            Topmost = true;
        }
        else
        {
            Topmost = false;
            NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_NOTOPMOST, 0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            SendToBack();
        }
        PositionInCornerLater();
    }

    private void SendToBack() =>
        NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_BOTTOM, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);

    private void PositionInCornerLater() =>
        Dispatcher.BeginInvoke(PositionInCorner, System.Windows.Threading.DispatcherPriority.Loaded);

    private void PositionInCorner()
    {
        if (Display.Corner == ScreenCorner.FullScreen)
        {
            // The whole main screen; the tank is stretched to fit and centred.
            if (Left != 0) Left = 0;
            if (Top != 0) Top = 0;
            if (Width != SystemParameters.PrimaryScreenWidth) Width = SystemParameters.PrimaryScreenWidth;
            if (Height != SystemParameters.PrimaryScreenHeight) Height = SystemParameters.PrimaryScreenHeight;
            return;
        }
        var area = SystemParameters.WorkArea; // the screen minus the taskbar
        const double margin = 12;
        bool right = Display.Corner is ScreenCorner.BottomRight or ScreenCorner.TopRight;
        bool bottom = Display.Corner is ScreenCorner.BottomRight or ScreenCorner.BottomLeft;
        Left = right ? area.Right - ActualWidth - margin : area.Left + margin;
        Top = bottom ? area.Bottom - ActualHeight - margin : area.Top + margin;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotKeyId)
        {
            App.Instance.ToggleFullScreen();
            handled = true;
            return IntPtr.Zero;
        }
        // While "behind all windows" is on, any attempt to raise the tank is turned into "go to the bottom".
        if (msg == NativeMethods.WM_WINDOWPOSCHANGING && Display.Layer == TankLayer.BehindAllWindows)
        {
            var pos = Marshal.PtrToStructure<NativeMethods.WINDOWPOS>(lParam);
            if ((pos.flags & NativeMethods.SWP_NOZORDER) == 0)
            {
                pos.hwndInsertAfter = NativeMethods.HWND_BOTTOM;
                Marshal.StructureToPtr(pos, lParam, false);
            }
        }
        return IntPtr.Zero;
    }

    private void Menu_Opened(object sender, RoutedEventArgs e)
    {
        FrontItem.IsChecked = Display.Layer == TankLayer.AlwaysInFront;
        BackItem.IsChecked = Display.Layer == TankLayer.BehindAllWindows;
        ClickThroughItem.IsChecked = Display.ClickThrough;
        FullScreenItem.Visibility = App.Instance.IsFullScreen ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ExitFullScreen_Click(object sender, RoutedEventArgs e) => App.Instance.ExitFullScreen();

    protected override void OnKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape && App.Instance.IsFullScreen) { App.Instance.ExitFullScreen(); e.Handled = true; return; }
        base.OnKeyDown(e);
    }

    private void OpenEditor_Click(object sender, RoutedEventArgs e) => App.Instance.OpenEditor();
    private void Feed_Click(object sender, RoutedEventArgs e) => App.Engine.Sim.DropFood();
    private void Cucumber_Click(object sender, RoutedEventArgs e) => App.Engine.Sim.AddCucumber();
    private void Bloodworms_Click(object sender, RoutedEventArgs e) => App.Engine.Sim.DropBloodworms();
    private void Wafer_Click(object sender, RoutedEventArgs e) => App.Engine.Sim.DropAlgaeWafer();
    private void Leaf_Click(object sender, RoutedEventArgs e) => App.Engine.Sim.AddAlmondLeaf();
    private void Front_Click(object sender, RoutedEventArgs e) => App.Instance.SetLayer(TankLayer.AlwaysInFront);
    private void Back_Click(object sender, RoutedEventArgs e) => App.Instance.SetLayer(TankLayer.BehindAllWindows);
    private void ClickThrough_Click(object sender, RoutedEventArgs e) => App.Instance.SetClickThrough(!Display.ClickThrough);
    private void Hide_Click(object sender, RoutedEventArgs e) => App.Instance.SetShowOnDesktop(false);
    private void Exit_Click(object sender, RoutedEventArgs e) => App.Instance.ExitApp();
}

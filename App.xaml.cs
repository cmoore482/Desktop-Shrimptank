using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Desktop_Shrimptank.Models;
using Desktop_Shrimptank.Rendering;
using Desktop_Shrimptank.Services;
using Desktop_Shrimptank.Windows;

namespace Desktop_Shrimptank;

/// <summary>
/// Starts the app and owns the shared pieces: the running tank, the tray icon,
/// the editor window and the desktop tank window.
/// </summary>
public partial class App : Application
{
    public static App Instance => (App)Current;
    public static TankEngine Engine { get; private set; } = null!;

    private Mutex? _singleInstance;
    private EventWaitHandle? _showSettings;
    private TrayIcon? _tray;
    private MainWindow? _editor;
    private Window? _desktopWindow; // the corner tank (OverlayWindow)
    private DispatcherTimer? _saveTimer;
    private DispatcherTimer? _visibilityTimer;
    private bool _locked, _covered;

    private DisplaySettings Display => Engine.Config.Display;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnCrash;

        // Only one copy of the app at a time. Starting it again (F5, the .exe, a shortcut) brings up the
        // settings window of the copy that is already running, instead of quietly doing nothing.
        _showSettings = new EventWaitHandle(false, EventResetMode.AutoReset, "DesktopShrimptank.ShowSettings");
        _singleInstance = new Mutex(true, "DesktopShrimptank.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            _showSettings.Set();
            Shutdown();
            return;
        }
        ThreadPool.RegisterWaitForSingleObject(_showSettings,
            (_, _) => Dispatcher.BeginInvoke(OpenEditor), null, Timeout.Infinite, executeOnlyOnce: false);

        // The app opens on a blank tank; the tank you had before is kept as a saved tank first.
        var saved = SettingsStore.Load();
        TankLibrary.KeepExistingTank(saved);
        saved.Reset(empty: true);
        Engine = new TankEngine(saved);
        _tray = new TrayIcon();
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SettingsStore.Save(Engine.Config); SaveActiveTank(); };

        // Pause when the PC is locked, and check every couple of seconds whether the tank can be seen at all.
        SystemEvents.SessionSwitch += OnSessionSwitch;
        _visibilityTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _visibilityTimer.Tick += (_, _) => { _covered = DesktopIsCovered(); UpdateRunning(); };
        _visibilityTimer.Start();

        if (Display.ShowOnDesktop) ShowDesktopWindow();
        ShowStartWindow();   // load a saved tank or create a new one
        UpdateRunning();
    }

    // ---------- Saved tanks ----------

    /// <summary>The saved tank being edited (it saves itself as you go), or null for an unsaved blank tank.</summary>
    public string? ActiveTankName { get; private set; }

    private Windows.StartWindow? _start;

    /// <summary>The load-or-create window. Closing it without picking keeps the current tank.</summary>
    public void ShowStartWindow()
    {
        if (_start is null)
        {
            _start = new Windows.StartWindow();
            if (_editor is { IsVisible: true }) _start.Owner = _editor;
            _start.Closed += (_, _) =>
            {
                _start = null;
                if (_editor is null) OpenEditor();
            };
            _start.Show();
        }
        _start.Activate();
    }

    public bool LoadTank(string name)
    {
        var tank = TankLibrary.Load(name);
        if (tank is null) return false;
        SaveActiveTank();
        Engine.Config.CopyTankFrom(tank);
        ActiveTankName = name;
        ConfigChanged();
        _editor?.ReloadFromConfig();
        return true;
    }

    /// <summary>A brand new, completely empty tank, saved straight away under this name.</summary>
    public void NewTank(string name)
    {
        SaveActiveTank();
        Engine.Config.Reset(empty: true);
        ActiveTankName = name;
        TankLibrary.Save(name, Engine.Config);
        ConfigChanged();
        _editor?.ReloadFromConfig();
    }

    public void SaveTankAs(string name)
    {
        ActiveTankName = name;
        TankLibrary.Save(name, Engine.Config);
        _editor?.ReloadFromConfig();
    }

    /// <summary>
    /// Saves the tank that's in the editor now. If it has no name yet (or <paramref name="askName"/> is set),
    /// asks for one first. Returns false if the person cancelled.
    /// </summary>
    public bool SaveCurrentTank(System.Windows.Window? owner, bool askName)
    {
        if (!askName && ActiveTankName is not null) { SaveActiveTank(); return true; }
        string suggestion = ActiveTankName ?? NextFreeName("My tank");
        var dlg = new Windows.NameDialog("Save tank", "Name for this tank:", suggestion);
        if (owner is { IsVisible: true }) dlg.Owner = owner; else dlg.WindowStartupLocation = System.Windows.WindowStartupLocation.CenterScreen;
        if (dlg.ShowDialog() != true) return false;
        string name = TankLibrary.CleanName(dlg.Value);
        if (name.Length == 0) return false;
        if (TankLibrary.Exists(name) && !string.Equals(name, ActiveTankName, StringComparison.OrdinalIgnoreCase) &&
            System.Windows.MessageBox.Show($"Replace the saved tank \"{name}\"?", "Save tank",
                System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question) != System.Windows.MessageBoxResult.Yes)
            return false;
        SaveTankAs(name);
        return true;
    }

    private static string NextFreeName(string baseName)
    {
        if (!TankLibrary.Exists(baseName)) return baseName;
        for (int i = 2; ; i++) if (!TankLibrary.Exists($"{baseName} {i}")) return $"{baseName} {i}";
    }

    /// <summary>True if the current tank has never been saved but has something in it.</summary>
    public bool HasUnsavedTank => ActiveTankName is null && (Engine.Config.Decor.Count > 0 || Engine.Config.Shrimp.Count > 0);

    /// <summary>Before closing: offer to save an unnamed tank. Returns false if the person chose Cancel.</summary>
    public bool OfferToSaveUnsaved(System.Windows.Window? owner)
    {
        if (_exiting || !HasUnsavedTank) return true;
        var answer = System.Windows.MessageBox.Show("This tank hasn't been saved yet. Save it before closing?", "Desktop Shrimptank",
            System.Windows.MessageBoxButton.YesNoCancel, System.Windows.MessageBoxImage.Question);
        if (answer == System.Windows.MessageBoxResult.Cancel) return false;
        if (answer == System.Windows.MessageBoxResult.Yes) return SaveCurrentTank(owner, askName: false);
        return true;
    }

    public void SaveActiveTank()
    {
        if (ActiveTankName is { } name) TankLibrary.Save(name, Engine.Config);
    }

    public void ForgetTankIfActive(string name)
    {
        if (string.Equals(ActiveTankName, name, StringComparison.OrdinalIgnoreCase))
        {
            ActiveTankName = null;
            _editor?.ReloadFromConfig();
        }
    }

    public void OpenEditor()
    {
        if (_editor is null)
        {
            _editor = new MainWindow();
            // Closing the editor leaves the desktop tank running (Exit in the tray quits everything).
            // With no tank on the desktop there is nothing left to show, so the program closes completely.
            _editor.Closed += (_, _) =>
            {
                _editor = null;
                if (!Display.ShowOnDesktop) ExitApp();
                else UpdateRunning();
            };
            _editor.StateChanged += (_, _) => UpdateRunning();
            _editor.Show();
        }
        if (!_editor.IsVisible) _editor.Show();
        if (_editor.WindowState == WindowState.Minimized) _editor.WindowState = WindowState.Normal;
        _editor.Activate();
        UpdateRunning();
    }

    /// <summary>Call after any change to the config: refreshes the tank, windows and tray, then saves.</summary>
    public void ConfigChanged()
    {
        Engine.ApplyConfig();
        (_desktopWindow as OverlayWindow)?.ApplyDisplay();
        _tray?.Refresh();
        _editor?.RefreshDisplayControls();
        _saveTimer?.Stop();
        _saveTimer?.Start();
    }

    public void SetShowOnDesktop(bool show)
    {
        Display.ShowOnDesktop = show;
        if (show) ShowDesktopWindow();
        else CloseDesktopWindow();
        ConfigChanged();
        UpdateRunning();
        if (!show && _editor is null) OpenEditor(); // keep a window open so the app can still be reached
    }

    public void SetLayer(TankLayer layer)
    {
        Display.Layer = layer;
        ConfigChanged();
    }

    public bool IsFullScreen => Display.Corner == ScreenCorner.FullScreen;

    /// <summary>Back to the small corner tank it was in before (Ctrl+Alt+F, tray or right-click menu).</summary>
    public void ExitFullScreen()
    {
        if (!IsFullScreen) return;
        Display.Corner = Display.WindowedCorner == ScreenCorner.FullScreen ? ScreenCorner.BottomRight : Display.WindowedCorner;
        ConfigChanged();
    }

    /// <summary>Ctrl+Alt+F: switch between full screen and the corner tank.</summary>
    public void ToggleFullScreen()
    {
        if (IsFullScreen) { ExitFullScreen(); return; }
        Display.WindowedCorner = Display.Corner;
        Display.Corner = ScreenCorner.FullScreen;
        ConfigChanged();
    }

    public void SetClickThrough(bool on)
    {
        Display.ClickThrough = on;
        ConfigChanged();
    }

    private void ShowDesktopWindow()
    {
        if (_desktopWindow is not null) return;
        var w = new OverlayWindow();
        _desktopWindow = w;
        w.StateChanged += (_, _) => UpdateRunning();
        // Closing the tank's taskbar button quits the program (the same as Exit in the tray).
        w.Closed += (_, _) =>
        {
            if (_desktopWindow != w) return;   // closed by us, not from the taskbar
            _desktopWindow = null;
            if (!_exiting) Dispatcher.BeginInvoke(() => { if (!OfferToSaveUnsaved(_editor)) { ShowDesktopWindow(); return; } ExitApp(); });
        };
        w.Show();
    }

    private void CloseDesktopWindow()
    {
        var w = _desktopWindow;
        _desktopWindow = null;
        w?.Close();
    }

    /// <summary>Only animate while something is actually on screen.</summary>
    private void UpdateRunning()
    {
        bool editorVisible = _editor is { IsVisible: true } && _editor.WindowState != WindowState.Minimized;
        bool desktopVisible = _desktopWindow is not null && _desktopWindow.WindowState != WindowState.Minimized && !_covered;
        Engine.Running = !_locked && (editorVisible || desktopVisible);
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        _locked = e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect;
        Dispatcher.BeginInvoke(UpdateRunning);
    }

    /// <summary>
    /// True when the tank is "behind all windows" and a maximised
    /// or full-screen window is covering the main screen, so drawing it would be wasted work.
    /// </summary>
    private bool DesktopIsCovered()
    {
        if (_desktopWindow is null) return false;
        if (Display.Layer == TankLayer.AlwaysInFront) return false;
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || !IsWindowVisible(fg) || IsIconic(fg)) return false;
        // The desktop itself, the taskbar and our own windows don't count.
        var cls = new System.Text.StringBuilder(64);
        GetClassName(fg, cls, cls.Capacity);
        if (cls.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;
        GetWindowThreadProcessId(fg, out uint pid);
        if (pid == (uint)Environment.ProcessId) return false;
        if (!GetWindowRect(fg, out var r)) return false;
        var s = System.Windows.Forms.Screen.PrimaryScreen?.Bounds ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
        bool coversScreen = r.Left <= s.Left && r.Top <= s.Top && r.Right >= s.Right && r.Bottom >= s.Bottom;
        bool maximisedHere = IsZoomed(fg) && r.Left < s.Right && r.Right > s.Left && r.Top < s.Bottom && r.Bottom > s.Top;
        return coversScreen || maximisedHere;
    }

    /// <summary>Exit from the tray: offer to save an unnamed tank first.</summary>
    public void ExitFromTray()
    {
        if (!OfferToSaveUnsaved(_editor)) return;
        ExitApp();
    }

    private bool _exiting;

    public void ExitApp()
    {
        _exiting = true;
        SettingsStore.Save(Engine.Config);
        SaveActiveTank();
        CloseDesktopWindow();
        _tray?.Dispose();
        _tray = null;
        _visibilityTimer?.Stop();
        _saveTimer?.Stop();
        Shutdown();
    }

    /// <summary>Anything unexpected: write it to crash.log next to the settings and say where it is, instead of vanishing.</summary>
    private void OnCrash(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopShrimptank");
        string log = Path.Combine(dir, "crash.log");
        try { Directory.CreateDirectory(dir); File.AppendAllText(log, $"{DateTime.Now}\n{e.Exception}\n\n"); } catch { }
        MessageBox.Show($"Desktop Shrimptank hit a problem:\n\n{e.Exception.Message}\n\nDetails were saved to {log}",
            "Desktop Shrimptank", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        _tray?.Dispose();
        _singleInstance?.Dispose();
        _showSettings?.Dispose();
        base.OnExit(e);
        // Make sure nothing keeps the process alive once the program is closed.
        Environment.Exit(e.ApplicationExitCode);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsZoomed(IntPtr hWnd);
    [DllImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")][return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindowVisible(IntPtr hWnd);
}

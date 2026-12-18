using Desktop_Shrimptank.Models;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace Desktop_Shrimptank.Services;

/// <summary>
/// The shrimp icon in the system tray. It stays reachable even when the tank is
/// behind other windows or set to let clicks pass through.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ToolStripMenuItem _show, _front, _back, _clickThrough, _fullScreen;

    public TrayIcon()
    {
        _show = new Forms.ToolStripMenuItem("Show tank on desktop", null, (_, _) => App.Instance.SetShowOnDesktop(!App.Engine.Config.Display.ShowOnDesktop));
        _front = new Forms.ToolStripMenuItem("Always in front", null, (_, _) => App.Instance.SetLayer(TankLayer.AlwaysInFront));
        _back = new Forms.ToolStripMenuItem("Behind all windows", null, (_, _) => App.Instance.SetLayer(TankLayer.BehindAllWindows));
        _clickThrough = new Forms.ToolStripMenuItem("Let clicks pass through", null, (_, _) => App.Instance.SetClickThrough(!App.Engine.Config.Display.ClickThrough));

        _fullScreen = new Forms.ToolStripMenuItem("Full screen", null, (_, _) => App.Instance.ToggleFullScreen()) { ShortcutKeyDisplayString = "Ctrl+Alt+F" };
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(new Forms.ToolStripMenuItem("Open tank editor", null, (_, _) => App.Instance.OpenEditor()) { Font = new Drawing.Font(menu.Font, Drawing.FontStyle.Bold) });
        menu.Items.Add(new Forms.ToolStripMenuItem("Feed pellets", null, (_, _) => App.Engine.Sim.DropFood()));
        menu.Items.Add(new Forms.ToolStripMenuItem("Add cucumber on a stick", null, (_, _) => App.Engine.Sim.AddCucumber()));
        menu.Items.Add(new Forms.ToolStripMenuItem("Drop bloodworms", null, (_, _) => App.Engine.Sim.DropBloodworms()));
        menu.Items.Add(new Forms.ToolStripMenuItem("Drop an algae wafer", null, (_, _) => App.Engine.Sim.DropAlgaeWafer()));
        menu.Items.Add(new Forms.ToolStripMenuItem("Add an Indian almond leaf", null, (_, _) => App.Engine.Sim.AddAlmondLeaf()));
        menu.Items.Add(new Forms.ToolStripMenuItem("Save tank", null, (_, _) => App.Instance.SaveCurrentTank(null, askName: false)));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(_show);
        menu.Items.Add(_front);
        menu.Items.Add(_back);
        menu.Items.Add(_clickThrough);
        menu.Items.Add(_fullScreen);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("Exit", null, (_, _) => App.Instance.ExitFromTray()));
        menu.Opening += (_, _) => Refresh();

        _icon = new Forms.NotifyIcon
        {
            Text = "Desktop Shrimptank",
            Icon = MakeIcon(),
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => App.Instance.OpenEditor();
    }

    public void Refresh()
    {
        var d = App.Engine.Config.Display;
        _show.Checked = d.ShowOnDesktop;
        _front.Checked = d.Layer == TankLayer.AlwaysInFront;
        _back.Checked = d.Layer == TankLayer.BehindAllWindows;
        _clickThrough.Checked = d.ClickThrough;
        _fullScreen.Checked = d.Corner == ScreenCorner.FullScreen;
    }

    /// <summary>Uses the app logo; if it's missing, builds one from the red cherry sprite.</summary>
    private static Drawing.Icon MakeIcon()
    {
        var path = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (System.IO.File.Exists(path))
        {
            try { return new Drawing.Icon(path, Forms.SystemInformation.SmallIconSize); } catch (Exception) { }
        }
        var s = SpriteLibrary.GetFrame("red-cherry", 0);
        using var bmp = new Drawing.Bitmap(32, 32);
        double scale = 32.0 / s.Width;
        for (int y = 0; y < 32; y++)
        for (int x = 0; x < 32; x++)
        {
            int sx = (int)(x / scale), sy = (int)((y - (32 - s.Height * scale) / 2) / scale);
            if (sy < 0 || sy >= s.Height) continue;
            bmp.SetPixel(x, y, Drawing.Color.FromArgb(unchecked((int)s.Pixels[sy * s.Width + sx])));
        }
        return Drawing.Icon.FromHandle(bmp.GetHicon());
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}

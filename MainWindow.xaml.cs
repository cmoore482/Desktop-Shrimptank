using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Desktop_Shrimptank.Models;
using Desktop_Shrimptank.Services;
using Desktop_Shrimptank.Simulation;

namespace Desktop_Shrimptank;

/// <summary>One row in the "Add shrimp" list.</summary>
public sealed class ShrimpTypeItem
{
    public required ShrimpType Type { get; init; }
    public string Name => Type.Name;
    public string Description => Type.Description;
    public BitmapSource Thumbnail => SpriteLibrary.GetThumbnail(Type.Id);
}

/// <summary>The tank editor: build the tank, pick shrimp, then put it on the desktop.</summary>
public partial class MainWindow : Window
{
    private static TankConfig Config => App.Engine.Config;
    private bool _loading;

    public MainWindow()
    {
        _loading = true;
        InitializeComponent();

        // The shrimp tank logo, shown in the title bar and on the taskbar.
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(iconPath))
        {
            try { Icon = BitmapFrame.Create(new Uri(iconPath)); } catch (Exception) { }
        }

        SizeBox.ItemsSource = Enum.GetValues<TankSize>();
        ShapeBox.ItemsSource = Enum.GetValues<TankShape>().Select(TankShapes.Name).ToList();
        WaterBox.ItemsSource = Palettes.WaterPresets.Select(p => p.Name).ToList();
        SubstrateBox.ItemsSource = Palettes.SubstratePresets.Select(p => p.Name).ToList();
        CornerBox.ItemsSource = new[] { "Bottom right", "Bottom left", "Top right", "Top left", "Full screen" };
        FpsBox.ItemsSource = new[] { "Battery saver (10 fps)", "Balanced (20 fps)", "Smooth (30 fps)" };
        GenusFilter.ItemsSource = new[] { "All", "Neocaridina", "Caridina", "Other", "Snail" };
        GenusFilter.SelectedIndex = 0;

        SizeBox.SelectedItem = Config.Size;
        ShapeBox.SelectedIndex = (int)Config.Shape;
        WaterBox.SelectedItem = Palettes.Water(Config.Water).Name;
        SubstrateBox.SelectedItem = Palettes.Substrate(Config.Substrate).Name;
        BubblerBox.IsChecked = Config.Bubbler;
        RaysBox.IsChecked = Config.LightRays;
        RipplesBox.IsChecked = Config.Ripples;
        ParticlesBox.IsChecked = Config.Particles;
        CausticsBox.IsChecked = Config.Caustics;
        ShimmerBox.IsChecked = Config.Shimmer;
        WaveSideBox.ItemsSource = new[] { "On left glass", "On right glass" };
        LoadWaveMaker();
        _loading = false;

        RefreshCatalog();
        RefreshDecorList();
        RefreshTankList();
        RefreshDisplayControls();
        UpdateTankName();

        Preview.DecorMoved += () => App.Instance.ConfigChanged();
        SpriteLibrary.Reloaded += OnArtReloaded;
        Closed += (_, _) => SpriteLibrary.Reloaded -= OnArtReloaded;
    }

    // ---------- Tank ----------

    private void Tank_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (SizeBox.SelectedItem is TankSize size) Config.Size = size;
        if (ShapeBox.SelectedIndex >= 0) Config.Shape = (TankShape)ShapeBox.SelectedIndex;
        if (WaterBox.SelectedItem is string water) Config.Water = water;
        if (SubstrateBox.SelectedItem is string sub) Config.Substrate = sub;
        Config.Bubbler = BubblerBox.IsChecked == true;
        Config.LightRays = RaysBox.IsChecked == true;
        Config.Ripples = RipplesBox.IsChecked == true;
        Config.Particles = ParticlesBox.IsChecked == true;
        Config.Caustics = CausticsBox.IsChecked == true;
        Config.Shimmer = ShimmerBox.IsChecked == true;
        Config.WaveMaker = WaveBox.IsChecked == true;
        Config.WaveMakerRight = WaveSideBox.SelectedIndex == 1;
        WaveSideBox.IsEnabled = Config.WaveMaker;
        App.Instance.ConfigChanged();
    }

    private void LoadWaveMaker()
    {
        WaveBox.IsChecked = Config.WaveMaker;
        WaveSideBox.SelectedIndex = Config.WaveMakerRight ? 1 : 0;
        WaveSideBox.IsEnabled = Config.WaveMaker;
    }

    private void ResetTank_Click(object sender, RoutedEventArgs e) => ResetTank(empty: false);
    private void EmptyTank_Click(object sender, RoutedEventArgs e) => ResetTank(empty: true);

    private void ResetTank(bool empty)
    {
        string what = empty ? "remove all decor and critters" : "put the tank back to the starter layout";
        if (MessageBox.Show(this, $"This will {what}. Your desktop settings stay the same. Continue?",
                "Reset tank", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        Config.Reset(empty);
        App.Instance.ConfigChanged();
        ReloadFromConfig();
    }

    /// <summary>Re-reads every control from the tank (after reset, loading or creating a tank).</summary>
    public void ReloadFromConfig()
    {
        _loading = true;
        SizeBox.SelectedItem = Config.Size;
        ShapeBox.SelectedIndex = (int)Config.Shape;
        WaterBox.SelectedItem = Palettes.Water(Config.Water).Name;
        SubstrateBox.SelectedItem = Palettes.Substrate(Config.Substrate).Name;
        BubblerBox.IsChecked = Config.Bubbler;
        RaysBox.IsChecked = Config.LightRays;
        RipplesBox.IsChecked = Config.Ripples;
        ParticlesBox.IsChecked = Config.Particles;
        CausticsBox.IsChecked = Config.Caustics;
        ShimmerBox.IsChecked = Config.Shimmer;
        LoadWaveMaker();
        _loading = false;
        RefreshDecorList();
        RefreshTankList();
        UpdateTankName();
    }

    // ---------- Saved tanks ----------

    private void UpdateTankName()
    {
        string? name = App.Instance.ActiveTankName;
        TankNameText.Text = name ?? "Unsaved tank";
        TankNameHint.Text = name is null
            ? "This tank isn't saved yet. Use Save as to keep it."
            : "Changes save to this tank automatically.";
        Title = name is null ? "Desktop Shrimptank Settings" : $"Desktop Shrimptank Settings - {name}";
    }

    private void SaveTank_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Instance.SaveCurrentTank(this, askName: false)) return;
        TankNameHint.Text = $"Saved at {DateTime.Now:h:mm tt}. Changes also save automatically.";
    }

    private void SaveTankAs_Click(object sender, RoutedEventArgs e) => App.Instance.SaveCurrentTank(this, askName: true);

    protected override void OnKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        // Ctrl+S saves, Ctrl+Shift+S saves under a new name.
        if (e.Key == System.Windows.Input.Key.S && System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control))
        {
            bool asNew = System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift);
            if (App.Instance.SaveCurrentTank(this, askName: asNew)) TankNameHint.Text = $"Saved at {DateTime.Now:h:mm tt}. Changes also save automatically.";
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Don't lose a tank that was built but never named.
        // (Only when closing quits the app: with the tank on the desktop it keeps running.)
        if (!App.Engine.Config.Display.ShowOnDesktop && !App.Instance.OfferToSaveUnsaved(this)) e.Cancel = true;
        base.OnClosing(e);
    }

    private void OpenTank_Click(object sender, RoutedEventArgs e) => App.Instance.ShowStartWindow();

    // ---------- Decor ----------

    private void AddDecor_Click(object sender, RoutedEventArgs e)
    {
        var kind = Enum.Parse<DecorKind>((string)((Button)sender).Tag);
        if (kind == DecorKind.Burrow && Config.Decor.Count(d => d.Kind == DecorKind.Burrow) >= TankConfig.MaxBurrows)
        {
            MessageBox.Show(this, $"A tank can have up to {TankConfig.MaxBurrows} burrows.", "Desktop Shrimptank");
            return;
        }
        var item = new DecorItem { Kind = kind, X = 0.1 + Random.Shared.NextDouble() * 0.8 };
        Config.Decor.Add(item);
        App.Instance.ConfigChanged();
        RefreshDecorList();
        DecorList.SelectedItem = item;
    }

    private void RemoveDecor_Click(object sender, RoutedEventArgs e)
    {
        if (DecorList.SelectedItem is not DecorItem item) return;
        Config.Decor.Remove(item);
        App.Instance.ConfigChanged();
        RefreshDecorList();
    }

    private void ReshapeDecor_Click(object sender, RoutedEventArgs e)
    {
        if (DecorList.SelectedItem is not DecorItem item) return;
        item.Seed = Random.Shared.Next();
        if (item.Kind == DecorKind.Burrow)
        {
            // A fresh random layout: direction, length and chamber size.
            item.BurrowDirection = Random.Shared.Next(3) - 1;
            item.BurrowLength = Random.Shared.Next(3);
            item.BurrowChamber = Random.Shared.Next(3);
            item.BurrowWidenLeft = item.BurrowWidenRight = 0;   // a fresh dig
            ShowBurrowShape(item);
        }
        App.Instance.ConfigChanged();
    }

    private bool _showingBurrow;

    private void DecorList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => ShowBurrowShape(DecorList.SelectedItem as DecorItem);

    private void ShowBurrowShape(DecorItem? item)
    {
        bool burrow = item?.Kind == DecorKind.Burrow;
        BurrowPanel.Visibility = burrow ? Visibility.Visible : Visibility.Collapsed;
        if (!burrow) return;
        _showingBurrow = true;
        BurrowDirBox.SelectedIndex = item!.BurrowDirection switch { < 0 => 1, > 0 => 2, _ => 0 };
        BurrowLenBox.SelectedIndex = Math.Clamp(item.BurrowLength, 0, 2);
        BurrowRoomBox.SelectedIndex = Math.Clamp(item.BurrowChamber, 0, 2);
        _showingBurrow = false;
    }

    private void BurrowShape_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_showingBurrow || DecorList?.SelectedItem is not DecorItem { Kind: DecorKind.Burrow } item) return;
        item.BurrowDirection = BurrowDirBox.SelectedIndex switch { 1 => -1, 2 => 1, _ => 0 };
        if (BurrowLenBox.SelectedIndex >= 0) item.BurrowLength = BurrowLenBox.SelectedIndex;
        if (BurrowRoomBox.SelectedIndex >= 0) item.BurrowChamber = BurrowRoomBox.SelectedIndex;
        item.BurrowWidenLeft = item.BurrowWidenRight = 0;   // a fresh dig
        App.Instance.ConfigChanged();
    }

    private void RefreshDecorList()
    {
        DecorList.ItemsSource = null;
        DecorList.ItemsSource = Config.Decor;
    }

    // ---------- Shrimp ----------

    private void GenusFilter_Changed(object sender, SelectionChangedEventArgs e) => RefreshCatalog();

    private void RefreshCatalog()
    {
        if (CatalogList is null) return;
        var filter = GenusFilter.SelectedItem as string ?? "All";
        CatalogList.ItemsSource = ShrimpCatalog.All
            .Where(t => filter == "All" || t.Genus.ToString() == filter)
            .Select(t => new ShrimpTypeItem { Type = t })
            .ToList();
    }

    private void CatalogList_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => AddSelectedShrimp();
    private void AddShrimp_Click(object sender, RoutedEventArgs e) => AddSelectedShrimp();

    private void AddSelectedShrimp()
    {
        if (CatalogList.SelectedItem is not ShrimpTypeItem item) return;
        if (Config.Shrimp.Count >= TankConfig.MaxShrimp)
        {
            MessageBox.Show(this, $"The tank is full ({TankConfig.MaxShrimp} critters).", "Desktop Shrimptank");
            return;
        }
        Config.Shrimp.Add(new ShrimpInstance { TypeId = item.Type.Id });
        App.Instance.ConfigChanged();
        RefreshTankList();
    }

    private void RemoveShrimp_Click(object sender, RoutedEventArgs e)
    {
        foreach (var s in TankList.SelectedItems.Cast<ShrimpInstance>().ToList()) Config.Shrimp.Remove(s);
        App.Instance.ConfigChanged();
        RefreshTankList();
    }

    private void RemoveAllShrimp_Click(object sender, RoutedEventArgs e)
    {
        Config.Shrimp.Clear();
        App.Instance.ConfigChanged();
        RefreshTankList();
    }

    private void RefreshTankList()
    {
        TankList.ItemsSource = null;
        TankList.ItemsSource = Config.Shrimp;
        InTankHeader.Text = $"In your tank ({Config.Shrimp.Count}/{TankConfig.MaxShrimp})";
    }

    private void OpenArtFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(SpriteLibrary.UserFolder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{SpriteLibrary.UserFolder}\"") { UseShellExecute = true });
    }

    private void ReloadArt_Click(object sender, RoutedEventArgs e) => SpriteLibrary.Reload();

    private void OnArtReloaded()
    {
        RefreshCatalog();
        App.Engine.Redraw();
    }

    private void Feed_Click(object sender, RoutedEventArgs e) => App.Engine.Sim.DropFood();
    private void Cucumber_Click(object sender, RoutedEventArgs e) => App.Engine.Sim.AddCucumber();
    private void Bloodworms_Click(object sender, RoutedEventArgs e) => App.Engine.Sim.DropBloodworms();
    private void Wafer_Click(object sender, RoutedEventArgs e) => App.Engine.Sim.DropAlgaeWafer();
    private void Leaf_Click(object sender, RoutedEventArgs e) => App.Engine.Sim.AddAlmondLeaf();

    // ---------- Desktop ----------

    private static readonly int[] FrameRates = { 10, 20, 30 };

    private void Display_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var d = Config.Display;

        if (FpsBox.SelectedIndex >= 0) d.FrameRate = FrameRates[FpsBox.SelectedIndex];
        d.Corner = (ScreenCorner)Math.Max(0, CornerBox.SelectedIndex);
        if (d.Corner != ScreenCorner.FullScreen) d.WindowedCorner = d.Corner;
        d.Layer = BackRadio.IsChecked == true ? TankLayer.BehindAllWindows : TankLayer.AlwaysInFront;
        d.PixelSize = (int)PixelSizeSlider.Value;
        d.Opacity = OpacitySlider.Value;
        d.ClickThrough = ClickThroughBox.IsChecked == true;
        PixelSizeSlider.IsEnabled = d.Corner != ScreenCorner.FullScreen;   // full screen sizes itself
        App.Instance.ConfigChanged();
    }

    private void Apply_Click(object sender, RoutedEventArgs e) =>
        App.Instance.SetShowOnDesktop(!Config.Display.ShowOnDesktop);

    /// <summary>Updates the desktop controls from the settings (they can also change from the tray menu).</summary>
    public void RefreshDisplayControls()
    {
        _loading = true;
        var d = Config.Display;
        CornerBox.SelectedIndex = (int)d.Corner;
        FrontRadio.IsChecked = d.Layer == TankLayer.AlwaysInFront;
        BackRadio.IsChecked = d.Layer == TankLayer.BehindAllWindows;
        OpacitySlider.Value = d.Opacity;
        ClickThroughBox.IsChecked = d.ClickThrough;
        OpacityLabel.Content = $"Opacity: {d.Opacity:P0}";

        PixelSizeSlider.Maximum = 4;
        PixelSizeSlider.Value = d.PixelSize;
        PixelSizeLabel.Content = $"Pixel size: {d.PixelSize}x";
        PixelSizeSlider.IsEnabled = d.Corner != ScreenCorner.FullScreen;
        FpsBox.SelectedIndex = Math.Max(0, Array.IndexOf(FrameRates, d.FrameRate));

        ApplyButton.Content = d.ShowOnDesktop ? "Remove from desktop" : "Apply to desktop";
        _loading = false;
    }
}

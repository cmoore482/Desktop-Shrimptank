using System.Windows;
using System.Windows.Input;
using Desktop_Shrimptank.Services;

namespace Desktop_Shrimptank.Windows;

/// <summary>Shown when the app opens (and from the editor): load a saved tank or create a new, empty one.</summary>
public partial class StartWindow : Window
{
    public StartWindow()
    {
        InitializeComponent();
        Refresh();
        NewName.Text = NextFreeName();
    }

    private void Refresh()
    {
        TankList.ItemsSource = TankLibrary.List();
        if (TankList.Items.Count > 0) TankList.SelectedIndex = 0;
    }

    private static string NextFreeName()
    {
        for (int i = 1; ; i++)
        {
            string name = i == 1 ? "New tank" : $"New tank {i}";
            if (!TankLibrary.Exists(name)) return name;
        }
    }

    private void Load_Click(object sender, RoutedEventArgs e) => LoadSelected();

    private void TankList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => LoadSelected();

    private void LoadSelected()
    {
        if (TankList.SelectedItem is not SavedTank t) return;
        if (App.Instance.LoadTank(t.Name)) Close();
        else MessageBox.Show(this, $"\"{t.Name}\" couldn't be opened.", "Desktop Shrimptank");
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (TankList.SelectedItem is not SavedTank t) return;
        if (MessageBox.Show(this, $"Delete the saved tank \"{t.Name}\"? This can't be undone.", "Delete tank",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        TankLibrary.Delete(t.Name);
        App.Instance.ForgetTankIfActive(t.Name);
        Refresh();
    }

    private void Create_Click(object sender, RoutedEventArgs e) => Create();

    private void NewName_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Create();
    }

    private void Create()
    {
        string name = TankLibrary.CleanName(NewName.Text);
        if (name.Length == 0) { MessageBox.Show(this, "Give the tank a name first.", "Desktop Shrimptank"); return; }
        if (TankLibrary.Exists(name))
        {
            MessageBox.Show(this, $"There's already a tank called \"{name}\". Pick another name, or load that one.", "Desktop Shrimptank");
            return;
        }
        App.Instance.NewTank(name);
        Close();
    }
}

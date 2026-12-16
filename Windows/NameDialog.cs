using System.Windows;
using System.Windows.Controls;

namespace Desktop_Shrimptank.Windows;

/// <summary>A small "type a name" box, styled like the rest of the app.</summary>
public sealed class NameDialog : Window
{
    private readonly TextBox _box;

    public string Value => _box.Text;

    public NameDialog(string title, string prompt, string initial)
    {
        Title = title;
        Width = 360;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (System.Windows.Media.Brush)Application.Current.Resources["BackgroundBrush"];
        Foreground = (System.Windows.Media.Brush)Application.Current.Resources["TextBrush"];

        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = prompt, Margin = new Thickness(0, 0, 0, 6) });
        _box = new TextBox { Text = initial, Padding = new Thickness(4) };
        panel.Children.Add(_box);
        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = "Save", IsDefault = true, Style = (Style)Application.Current.Resources["AccentButton"] };
        ok.Click += (_, _) => { DialogResult = true; };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        Content = panel;
        Loaded += (_, _) => { _box.Focus(); _box.SelectAll(); };
    }
}

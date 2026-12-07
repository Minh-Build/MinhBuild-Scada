using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Scada.UI.Services;

namespace Scada.UI.Views;

/// <summary>Hộp nhập giá trị để ghi 1 word từ khu INTERFACE.</summary>
public sealed class WriteValueWindow : Window
{
    private readonly TextBox _box;

    private WriteValueWindow(string address, string comment, string current, string format)
    {
        Title = Loc.T("Wr.Title");
        Width = 380;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Owner = Application.Current.MainWindow;
        Background = (System.Windows.Media.Brush)FindResource("PanelBrush");
        Foreground = (System.Windows.Media.Brush)FindResource("TextBrush");
        FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
        FontSize = 14;

        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = $"{address}  ·  {comment}", FontWeight = FontWeights.Bold, FontSize = 16, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = $"{Loc.T("Wr.Current")}: {current}   ({format})", Margin = new Thickness(0, 6, 0, 12), Foreground = (System.Windows.Media.Brush)FindResource("SubTextBrush") });
        panel.Children.Add(new TextBlock { Text = Loc.T("Wr.NewValue"), Margin = new Thickness(0, 0, 0, 4) });
        _box = new TextBox { Text = current == "---" ? "" : current, Height = 34, FontSize = 16, VerticalContentAlignment = VerticalAlignment.Center };
        panel.Children.Add(_box);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var cancel = new Button { Content = Loc.T("Wr.Cancel"), MinWidth = 90, Height = 34, Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        var ok = new Button { Content = Loc.T("Wr.Ok"), MinWidth = 90, Height = 34, IsDefault = true, Style = (Style)FindResource("AccentButton") };
        ok.Click += (_, _) => DialogResult = true;
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        panel.Children.Add(buttons);
        Content = panel;

        Loaded += (_, _) => { _box.Focus(); _box.SelectAll(); Keyboard.Focus(_box); };
    }

    /// <summary>Hỏi giá trị mới. Null = hủy.</summary>
    public static string? Ask(string address, string comment, string current, string format)
    {
        var w = new WriteValueWindow(address, comment, current, format);
        return w.ShowDialog() == true ? w._box.Text : null;
    }
}

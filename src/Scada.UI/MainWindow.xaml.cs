using System.ComponentModel;
using System.Windows;

namespace Scada.UI;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        var answer = MessageBox.Show("Thoát phần mềm SCADA?\nPC sẽ ngừng giám sát và ngừng gửi heartbeat cho PLC.",
            "Xác nhận thoát", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) e.Cancel = true;
    }
}

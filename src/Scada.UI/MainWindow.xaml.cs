using System.ComponentModel;
using System.Windows;
using Scada.Core.Security;
using Scada.UI.ViewModels;

namespace Scada.UI;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (App.IsSessionEnding) return; // Windows tắt máy/đăng xuất: cho phép đóng

        if (DataContext is MainViewModel vm && !vm.Can(Permissions.ExitApp))
        {
            MessageBox.Show($"Cần đăng nhập quyền {Scada.Core.Security.Permissions.LevelName(Scada.Core.Security.Permissions.ExitApp)} để thoát phần mềm.", "Không đủ quyền",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            e.Cancel = true;
            return;
        }

        var answer = MessageBox.Show("Thoát phần mềm SCADA?\nPC sẽ ngừng giám sát và ngừng gửi heartbeat cho PLC.",
            "Xác nhận thoát", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) e.Cancel = true;
    }
}

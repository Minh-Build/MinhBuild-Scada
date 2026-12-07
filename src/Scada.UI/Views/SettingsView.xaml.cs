using System.Windows.Controls;
using System.Windows.Threading;
using Scada.UI.ViewModels;

namespace Scada.UI.Views;

public partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    /// <summary>Sau khi sửa 1 ô trong bảng PLC/Alarm: kiểm tra lỗi lại (chờ giá trị được ghi xong).</summary>
    private void OnCellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
    {
        if (DataContext is SettingsViewModel vm)
            Dispatcher.BeginInvoke(new Action(vm.OnChanged), DispatcherPriority.Background);
    }
}

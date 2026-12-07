using System.Windows.Controls;
using System.Windows.Threading;
using Scada.UI.ViewModels;

namespace Scada.UI.Views;

public partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    /// <summary>
    /// Sau khi sửa 1 ô trong bảng PLC/Alarm: kiểm tra lỗi lại. Chờ đến ContextIdle để giá trị đã ghi xong
    /// (sửa xong bấm Tab / Enter / chuột sang ô khác đều đúng; trước đây Tab làm khung lỗi hiện giá trị cũ).
    /// </summary>
    private void OnCellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction == DataGridEditAction.Commit) ScheduleOnChanged();
    }

    private void OnRowEditEnding(object? sender, DataGridRowEditEndingEventArgs e)
    {
        if (e.EditAction == DataGridEditAction.Commit) ScheduleOnChanged();
    }

    /// <summary>Tick ô "Bật" không qua chế độ sửa ô: kiểm tra lại khi chuyển ô.</summary>
    private void OnCurrentCellChanged(object? sender, EventArgs e)
    {
        if (DataContext is SettingsViewModel vm)
            Dispatcher.BeginInvoke(new Action(vm.Revalidate), DispatcherPriority.ContextIdle);
    }

    private void ScheduleOnChanged()
    {
        if (DataContext is SettingsViewModel vm)
            Dispatcher.BeginInvoke(new Action(vm.OnChanged), DispatcherPriority.ContextIdle);
    }
}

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

    /// <summary>Sửa ô ở tab Chung: cập nhật thanh "thay đổi chưa lưu" (chờ giá trị ghi xong).</summary>
    private void OnOptionEdited(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel vm)
            Dispatcher.BeginInvoke(new Action(vm.OnOptionsEdited), DispatcherPriority.ContextIdle);
    }

    /// <summary>Tick ô "Bật" không qua chế độ sửa ô: kiểm tra lại khi chuyển ô.</summary>
    private void OnCurrentCellChanged(object? sender, EventArgs e)
    {
        if (DataContext is SettingsViewModel vm)
            Dispatcher.BeginInvoke(new Action(vm.Revalidate), DispatcherPriority.ContextIdle);
    }

    /// <summary>Cửa sổ xem trước địa chỉ tag của trạm đang chọn (vàng = sẽ đổi khi lưu).</summary>
    private void OnPreviewTags(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel vm) return;
        var grid = new DataGrid
        {
            ItemsSource = vm.Preview,
            IsReadOnly = true,
            AutoGenerateColumns = false,
            Margin = new System.Windows.Thickness(12),
        };
        grid.Columns.Add(new DataGridTextColumn { Header = "Tag", Binding = new System.Windows.Data.Binding("Name"), Width = 200 });
        grid.Columns.Add(new DataGridTextColumn { Header = "Dải", Binding = new System.Windows.Data.Binding("Range"), Width = 110 });
        grid.Columns.Add(new DataGridTextColumn { Header = "Vị trí", Binding = new System.Windows.Data.Binding("Offset"), Width = 70 });
        grid.Columns.Add(new DataGridTextColumn { Header = "Địa chỉ đang chạy", Binding = new System.Windows.Data.Binding("OldAddress"), Width = 150 });
        grid.Columns.Add(new DataGridTextColumn { Header = "Địa chỉ mới", Binding = new System.Windows.Data.Binding("NewAddress"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        var changed = new System.Windows.Style(typeof(DataGridRow));
        var trigger = new System.Windows.DataTrigger { Binding = new System.Windows.Data.Binding("Changed"), Value = true };
        trigger.Setters.Add(new System.Windows.Setter(BackgroundProperty, FindResource("WarnRowBrush")));
        changed.Triggers.Add(trigger);
        grid.RowStyle = changed;
        var win = new System.Windows.Window
        {
            Title = $"Xem trước địa chỉ tag — {vm.SelectedStation?.DisplayName}",
            Content = grid,
            Width = 760,
            Height = 560,
            Owner = System.Windows.Window.GetWindow(this),
            WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner,
            Background = (System.Windows.Media.Brush)FindResource("BgBrush"),
            Foreground = (System.Windows.Media.Brush)FindResource("TextBrush"),
        };
        win.ShowDialog();
    }

    private void ScheduleOnChanged()
    {
        if (DataContext is SettingsViewModel vm)
            Dispatcher.BeginInvoke(new Action(vm.OnChanged), DispatcherPriority.ContextIdle);
    }
}

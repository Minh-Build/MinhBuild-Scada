using System.Windows.Controls;
using Scada.UI.ViewModels;

namespace Scada.UI.Views;

public partial class DashboardView : UserControl
{
    private InterfaceViewModel? _interface;

    public DashboardView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Hook();
        Unloaded += (_, _) => { if (_interface is not null) _interface.Rebuilt -= OnRebuilt; _interface = null; };
        Loaded += (_, _) => Hook();
    }

    private void Hook()
    {
        if (_interface is not null) _interface.Rebuilt -= OnRebuilt;
        _interface = (DataContext as DashboardViewModel)?.Interface;
        if (_interface is not null) _interface.Rebuilt += OnRebuilt;
    }

    /// <summary>Đổi tab / trạm: cuộn danh sách INTERFACE về địa chỉ đầu dải.</summary>
    private void OnRebuilt(object? sender, EventArgs e)
    {
        if (RowList.Items.Count > 0) RowList.ScrollIntoView(RowList.Items[0]);
    }
}

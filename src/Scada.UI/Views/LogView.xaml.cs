using System.Collections.Specialized;
using System.Windows.Controls;

namespace Scada.UI.Views;

public partial class LogView : UserControl
{
    public LogView()
    {
        InitializeComponent();
        // Tự cuộn xuống dòng log mới nhất
        ((INotifyCollectionChanged)List.Items).CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Add && List.Items.Count > 0)
                List.ScrollIntoView(List.Items[List.Items.Count - 1]);
        };
    }
}

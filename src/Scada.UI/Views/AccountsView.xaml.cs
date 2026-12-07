using System.Windows;
using System.Windows.Controls;
using Scada.UI.ViewModels;

namespace Scada.UI.Views;

public partial class AccountsView : UserControl
{
    public AccountsView() => InitializeComponent();

    private void OnSaveUser(object sender, RoutedEventArgs e)
    {
        if (DataContext is not AccountsViewModel vm) return;
        vm.SaveUser(NewPassword.Password);
        NewPassword.Clear();
    }
}

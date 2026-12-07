using System.Windows;
using Scada.Core.Security;

namespace Scada.UI.Views;

public partial class ChangePasswordWindow : Window
{
    private readonly UserService _users;

    public ChangePasswordWindow(UserService users)
    {
        _users = users;
        InitializeComponent();
        TitleText.Text = $"Đổi mật khẩu: {users.CurrentUsername}";
    }

    private void OnChange(object sender, RoutedEventArgs e)
    {
        string? error = NewBox.Password != ConfirmBox.Password
            ? "Mật khẩu nhập lại không khớp"
            : _users.ChangeOwnPassword(OldBox.Password, NewBox.Password);
        if (error is null)
        {
            MessageBox.Show("Đã đổi mật khẩu.", "Đổi mật khẩu", MessageBoxButton.OK, MessageBoxImage.Information);
            DialogResult = true;
            return;
        }
        ErrorText.Text = error;
        ErrorText.Visibility = Visibility.Visible;
    }
}

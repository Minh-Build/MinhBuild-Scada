using System.Windows;
using Scada.Core.Security;

namespace Scada.UI.Views;

public partial class LoginWindow : Window
{
    private readonly UserService _users;
    private readonly Action<string, string>? _onFailed;

    /// <summary>onFailed(tên đăng nhập, lý do): ghi nhật ký khi đăng nhập sai.</summary>
    public LoginWindow(UserService users, Action<string, string>? onFailed = null)
    {
        _users = users;
        _onFailed = onFailed;
        InitializeComponent();
    }

    private void OnLogin(object sender, RoutedEventArgs e)
    {
        var error = _users.Login(UserBox.Text, PasswordBox.Password);
        if (error is null)
        {
            DialogResult = true;
            return;
        }
        _onFailed?.Invoke(UserBox.Text.Trim(), error);
        ErrorText.Text = error;
        ErrorText.Visibility = Visibility.Visible;
        PasswordBox.Clear();
        PasswordBox.Focus();
    }
}

using System.Windows;
using Scada.Core.Security;

namespace Scada.UI.Views;

public partial class LoginWindow : Window
{
    private readonly UserService _users;

    public LoginWindow(UserService users)
    {
        _users = users;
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
        ErrorText.Text = error;
        ErrorText.Visibility = Visibility.Visible;
        PasswordBox.Clear();
        PasswordBox.Focus();
    }
}

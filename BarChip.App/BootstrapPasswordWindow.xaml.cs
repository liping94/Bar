using System.Windows;
using BarChip.PermissionControl.Models;

namespace BarChip.App;

/// <summary>首次启动收集凭据，只向调用方返回带随机盐的哈希。</summary>
public partial class BootstrapPasswordWindow : Window
{
    public PasswordCredential? Credential { get; private set; }
    public BootstrapPasswordWindow() => InitializeComponent();
    private void Save(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Password.Password) || Password.Password.Length < 8)
        { Error.Text = "密码至少需要 8 个字符。"; return; }
        if (Password.Password != Confirmation.Password)
        { Error.Text = "两次密码不一致。"; return; }
        Credential = PasswordCredential.Create(Password.Password);
        Password.Clear(); Confirmation.Clear();
        DialogResult = true;
    }
}

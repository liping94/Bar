using System.Windows;

namespace BarChip.View.Views;

/// <summary>首次启动收集凭据，只向调用方返回带随机盐的哈希。</summary>
public partial class BootstrapPasswordWindow : Window
{
    public BootstrapPasswordWindow() => InitializeComponent();
}

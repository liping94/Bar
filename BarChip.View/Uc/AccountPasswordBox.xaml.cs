using System.Windows;
using System.Windows.Controls;

namespace BarChip.View.Uc;

public partial class AccountPasswordBox : UserControl
{
    private bool _syncing;
    public static readonly DependencyProperty PasswordProperty = DependencyProperty.Register(nameof(Password), typeof(string), typeof(AccountPasswordBox),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnPasswordValueChanged));
    public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.Register(nameof(Placeholder), typeof(string), typeof(AccountPasswordBox), new PropertyMetadata(""));
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(AccountPasswordBox), new PropertyMetadata(""));
    /// <summary>
    /// 密码。
    /// </summary>
    public string Password { get => (string)GetValue(PasswordProperty); set => SetValue(PasswordProperty, value); }
    /// <summary>
    /// 空输入提示文字。
    /// </summary>
    public string Placeholder { get => (string)GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }
    /// <summary>
    /// 显示标签。
    /// </summary>
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    /// <summary>
    /// 初始化 AccountPasswordBox 实例。
    /// </summary>
    public AccountPasswordBox()
    {
        SetResourceReference(LabelProperty, "DbPassword");
        InitializeComponent();
    }
    /// <summary>
    /// 将键盘焦点移入密码编辑控件。
    /// </summary>
    public void FocusEditor() { if (Reveal.IsChecked == true) Plain.Focus(); else Masked.Focus(); }
    /// <summary>
    /// 将绑定中的密码同步到输入控件。
    /// </summary>
    /// <param name="d">目标依赖对象。</param>
    /// <param name="e">事件参数。</param>
    private static void OnPasswordValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (AccountPasswordBox)d;
        if (control.Masked is null || control._syncing) return;
        control._syncing = true;
        try { control.Masked.Password = (string?)e.NewValue ?? ""; }
        finally { control._syncing = false; }
        if (string.IsNullOrEmpty((string?)e.NewValue)) control.Reveal.IsChecked = false;
    }
    /// <summary>
    /// 在密码变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        _syncing = true;
        try { SetCurrentValue(PasswordProperty, Masked.Password); }
        finally { _syncing = false; }
    }
    /// <summary>
    /// 切换密码的明文或掩码显示。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnRevealChanged(object sender, RoutedEventArgs e)
    {
        if (Masked is null || Plain is null) return;
        var visible = Reveal.IsChecked == true;
        Plain.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        Masked.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
    }
}

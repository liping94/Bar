using System.Windows;
using System.Windows.Controls;

namespace BarChip.View.Uc;

public partial class AccountPasswordBox : UserControl
{
    private bool _syncing;
    public static readonly DependencyProperty PasswordProperty = DependencyProperty.Register(nameof(Password), typeof(string), typeof(AccountPasswordBox),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnPasswordValueChanged));
    public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.Register(nameof(Placeholder), typeof(string), typeof(AccountPasswordBox), new PropertyMetadata(""));
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(AccountPasswordBox), new PropertyMetadata("密码"));
    public string Password { get => (string)GetValue(PasswordProperty); set => SetValue(PasswordProperty, value); }
    public string Placeholder { get => (string)GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public AccountPasswordBox() => InitializeComponent();
    public void FocusEditor() { if (Reveal.IsChecked == true) Plain.Focus(); else Masked.Focus(); }
    private static void OnPasswordValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (AccountPasswordBox)d;
        if (control.Masked is null || control._syncing) return;
        control._syncing = true;
        try { control.Masked.Password = (string?)e.NewValue ?? ""; }
        finally { control._syncing = false; }
        if (string.IsNullOrEmpty((string?)e.NewValue)) control.Reveal.IsChecked = false;
    }
    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        _syncing = true;
        try { SetCurrentValue(PasswordProperty, Masked.Password); }
        finally { _syncing = false; }
    }
    private void OnRevealChanged(object sender, RoutedEventArgs e)
    {
        if (Masked is null || Plain is null) return;
        var visible = Reveal.IsChecked == true;
        Plain.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        Masked.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
    }
}

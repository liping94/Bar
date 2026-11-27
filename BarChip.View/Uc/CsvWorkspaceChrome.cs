using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace BarChip.View.Uc;

/// <summary>管理属性输入框焦点及模板列滚动位置。</summary>
public static class CsvWorkspaceChrome
{
    public static readonly DependencyProperty FocusOnEditProperty = DependencyProperty.RegisterAttached(
        "FocusOnEdit", typeof(string), typeof(CsvWorkspaceChrome),
        new PropertyMetadata(null, OnFocusOnEditChanged));
    public static readonly DependencyProperty FocusOnShowProperty = DependencyProperty.RegisterAttached(
        "FocusOnShow", typeof(bool), typeof(CsvWorkspaceChrome),
        new PropertyMetadata(false, OnFocusOnShowChanged));
    public static readonly DependencyProperty BringColumnIntoViewProperty = DependencyProperty.RegisterAttached(
        "BringColumnIntoView", typeof(bool), typeof(CsvWorkspaceChrome),
        new PropertyMetadata(false, OnBringColumnIntoViewChanged));

    public static string? GetFocusOnEdit(DependencyObject target) => (string?)target.GetValue(FocusOnEditProperty);
    public static void SetFocusOnEdit(DependencyObject target, string? value) => target.SetValue(FocusOnEditProperty, value);
    public static bool GetFocusOnShow(DependencyObject target) => (bool)target.GetValue(FocusOnShowProperty);
    public static void SetFocusOnShow(DependencyObject target, bool value) => target.SetValue(FocusOnShowProperty, value);
    public static bool GetBringColumnIntoView(DependencyObject target) => (bool)target.GetValue(BringColumnIntoViewProperty);
    public static void SetBringColumnIntoView(DependencyObject target, bool value) => target.SetValue(BringColumnIntoViewProperty, value);

    private static void OnFocusOnEditChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not Button button) return;
        button.PreviewKeyDown -= EditOnKey;
        button.PreviewMouseDoubleClick -= EditOnDoubleClick;
        if (args.NewValue is not string) return;
        button.PreviewKeyDown += EditOnKey;
        button.PreviewMouseDoubleClick += EditOnDoubleClick;
    }

    private static void EditOnKey(object sender, KeyEventArgs args)
    {
        if (args.Key == Key.F2 && FocusEditor((Button)sender))
            args.Handled = true;
    }

    private static void EditOnDoubleClick(object sender, MouseButtonEventArgs args)
    {
        if (args.ChangedButton == MouseButton.Left && FocusEditor((Button)sender))
            args.Handled = true;
    }

    private static bool FocusEditor(Button origin)
    {
        if (origin.Command?.CanExecute(origin.CommandParameter) != true || GetFocusOnEdit(origin) is not { } name)
            return false;
        for (DependencyObject? parent = origin; parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is not UserControl view) continue;
            if (view.FindName(name) is not Control editor) return false;
            origin.Command.Execute(origin.CommandParameter);
            editor.BringIntoView();
            editor.Focus();
            if (editor is TextBox textBox)
                textBox.SelectAll();
            return true;
        }
        return false;
    }

    private static void OnFocusOnShowChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not FrameworkElement element) return;
        element.IsVisibleChanged -= FocusOnVisible;
        if (args.NewValue is true)
            element.IsVisibleChanged += FocusOnVisible;
    }

    private static void FocusOnVisible(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (args.NewValue is true && sender is FrameworkElement element)
            element.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (element.IsVisible)
                    element.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            }));
    }

    private static void OnBringColumnIntoViewChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not FrameworkElement element || args.NewValue is not true) return;
        element.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (GetBringColumnIntoView(element) && element.IsVisible)
                element.BringIntoView();
        }));
    }
}

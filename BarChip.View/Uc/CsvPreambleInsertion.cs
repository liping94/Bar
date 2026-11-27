using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using BarChip.View.ViewModels.Csv;

namespace BarChip.View.Uc;

/// <summary>将活动输入框的选区传给 ViewModel，选择字段后仍在原位置插入占位符。</summary>
public static class CsvPreambleInsertion
{
    private static readonly DependencyProperty ActiveInputProperty = DependencyProperty.RegisterAttached(
        "ActiveInput", typeof(TextBox), typeof(CsvPreambleInsertion), new PropertyMetadata(null));
    public static readonly DependencyProperty IsInputProperty = DependencyProperty.RegisterAttached(
        "IsInput", typeof(bool), typeof(CsvPreambleInsertion), new PropertyMetadata(false, OnInputChanged));
    public static readonly DependencyProperty IsScopeProperty = DependencyProperty.RegisterAttached(
        "IsScope", typeof(bool), typeof(CsvPreambleInsertion), new PropertyMetadata(false, OnScopeChanged));
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(CsvPreambleInsertion), new PropertyMetadata(null, OnCommandChanged));
    public static readonly DependencyProperty FallbackProperty = DependencyProperty.RegisterAttached(
        "Fallback", typeof(ICommand), typeof(CsvPreambleInsertion), new PropertyMetadata(null));

    public static bool GetIsInput(DependencyObject target) => (bool)target.GetValue(IsInputProperty);
    public static void SetIsInput(DependencyObject target, bool value) => target.SetValue(IsInputProperty, value);
    public static bool GetIsScope(DependencyObject target) => (bool)target.GetValue(IsScopeProperty);
    public static void SetIsScope(DependencyObject target, bool value) => target.SetValue(IsScopeProperty, value);
    public static ICommand? GetCommand(DependencyObject target) => (ICommand?)target.GetValue(CommandProperty);
    public static void SetCommand(DependencyObject target, ICommand? value) => target.SetValue(CommandProperty, value);
    public static ICommand? GetFallback(DependencyObject target) => (ICommand?)target.GetValue(FallbackProperty);
    public static void SetFallback(DependencyObject target, ICommand? value) => target.SetValue(FallbackProperty, value);

    private static void OnInputChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not TextBox input) return;
        input.GotKeyboardFocus -= RememberInput;
        if (args.NewValue is true) input.GotKeyboardFocus += RememberInput;
    }

    private static void RememberInput(object sender, KeyboardFocusChangedEventArgs args)
    {
        if (sender is TextBox input && FindScope(input) is { } scope)
            scope.SetValue(ActiveInputProperty, input);
    }

    private static void OnScopeChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not FrameworkElement scope) return;
        scope.IsVisibleChanged -= ClearOnHide;
        if (args.NewValue is true) scope.IsVisibleChanged += ClearOnHide;
    }

    private static void ClearOnHide(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (args.NewValue is false)
            ((DependencyObject)sender).ClearValue(ActiveInputProperty);
    }

    private static void OnCommandChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not Button button) return;
        button.Click -= InsertField;
        if (args.NewValue is ICommand) button.Click += InsertField;
    }

    private static void InsertField(object sender, RoutedEventArgs args)
    {
        if (sender is not Button button || GetCommand(button) is not { } command) return;
        if (FindScope(button)?.GetValue(ActiveInputProperty) is TextBox { IsVisible: true, DataContext: CsvWorkspacePreambleRow row } input)
        {
            var start = input.SelectionStart;
            var length = input.SelectionLength;
            var request = new CsvWorkspacePreambleInsertion(row, start, length);
            if (!command.CanExecute(request)) return;
            var previousLength = input.Text.Length;
            command.Execute(request);
            input.Focus();
            input.CaretIndex = Math.Clamp(start + input.Text.Length - previousLength + length, 0, input.Text.Length);
        }
        else if (GetFallback(button) is { } fallback && fallback.CanExecute(null))
        {
            fallback.Execute(null);
        }
    }

    private static DependencyObject? FindScope(DependencyObject origin)
    {
        for (DependencyObject? current = origin; current is not null; current = VisualTreeHelper.GetParent(current))
            if (GetIsScope(current)) return current;
        return null;
    }
}

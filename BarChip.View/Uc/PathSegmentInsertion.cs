using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BarChip.View.Uc;

/// <summary>向 ViewModel 传递待插入的字段键与当前层级输入框的选区范围。</summary>
public sealed record PathFieldInsertionRequest(string FieldKey, int SelectionStart, int SelectionLength);

/// <summary>记录当前层级模板输入框的光标选区，点击字段库按钮后在原位置插入占位符。</summary>
public static class PathSegmentInsertion
{
    private static readonly DependencyProperty ActiveInputProperty = DependencyProperty.RegisterAttached(
        "ActiveInput", typeof(TextBox), typeof(PathSegmentInsertion), new PropertyMetadata(null));

    private static readonly DependencyProperty LastSelectionStartProperty = DependencyProperty.RegisterAttached(
        "LastSelectionStart", typeof(int?), typeof(PathSegmentInsertion), new PropertyMetadata(null));

    private static readonly DependencyProperty LastSelectionLengthProperty = DependencyProperty.RegisterAttached(
        "LastSelectionLength", typeof(int), typeof(PathSegmentInsertion), new PropertyMetadata(0));

    public static readonly DependencyProperty IsInputProperty = DependencyProperty.RegisterAttached(
        "IsInput", typeof(bool), typeof(PathSegmentInsertion), new PropertyMetadata(false, OnInputChanged));

    public static readonly DependencyProperty IsScopeProperty = DependencyProperty.RegisterAttached(
        "IsScope", typeof(bool), typeof(PathSegmentInsertion), new PropertyMetadata(false, OnScopeChanged));

    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(PathSegmentInsertion), new PropertyMetadata(null, OnCommandChanged));

    public static readonly DependencyProperty FieldKeyProperty = DependencyProperty.RegisterAttached(
        "FieldKey", typeof(string), typeof(PathSegmentInsertion), new PropertyMetadata(null));

    public static bool GetIsInput(DependencyObject target) => (bool)target.GetValue(IsInputProperty);
    public static void SetIsInput(DependencyObject target, bool value) => target.SetValue(IsInputProperty, value);

    public static bool GetIsScope(DependencyObject target) => (bool)target.GetValue(IsScopeProperty);
    public static void SetIsScope(DependencyObject target, bool value) => target.SetValue(IsScopeProperty, value);

    public static ICommand? GetCommand(DependencyObject target) => (ICommand?)target.GetValue(CommandProperty);
    public static void SetCommand(DependencyObject target, ICommand? value) => target.SetValue(CommandProperty, value);

    public static string? GetFieldKey(DependencyObject target) => (string?)target.GetValue(FieldKeyProperty);
    public static void SetFieldKey(DependencyObject target, string? value) => target.SetValue(FieldKeyProperty, value);

    private static void OnInputChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not TextBox input) return;
        input.Loaded -= RegisterInput;
        input.GotKeyboardFocus -= RecordInput;
        input.SelectionChanged -= RecordSelection;
        if (args.NewValue is not true) return;
        input.Loaded += RegisterInput;
        input.GotKeyboardFocus += RecordInput;
        input.SelectionChanged += RecordSelection;
    }

    private static void RegisterInput(object sender, RoutedEventArgs args)
    {
        if (sender is TextBox input && FindScope(input) is { } scope)
            scope.SetValue(ActiveInputProperty, input);
    }

    private static void RecordInput(object sender, KeyboardFocusChangedEventArgs args)
    {
        if (sender is TextBox input && FindScope(input) is { } scope)
        {
            scope.SetValue(ActiveInputProperty, input);
            scope.SetValue(LastSelectionStartProperty, input.SelectionStart);
            scope.SetValue(LastSelectionLengthProperty, input.SelectionLength);
        }
    }

    private static void RecordSelection(object sender, RoutedEventArgs args)
    {
        if (sender is TextBox input && input.IsKeyboardFocusWithin && FindScope(input) is { } scope)
        {
            scope.SetValue(ActiveInputProperty, input);
            scope.SetValue(LastSelectionStartProperty, input.SelectionStart);
            scope.SetValue(LastSelectionLengthProperty, input.SelectionLength);
        }
    }

    private static void OnScopeChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not FrameworkElement scope) return;
        scope.IsVisibleChanged -= ClearOnHide;
        if (args.NewValue is true) scope.IsVisibleChanged += ClearOnHide;
    }

    private static void ClearOnHide(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (args.NewValue is false && sender is DependencyObject scope)
        {
            scope.ClearValue(ActiveInputProperty);
            scope.ClearValue(LastSelectionStartProperty);
            scope.ClearValue(LastSelectionLengthProperty);
        }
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
        if (GetFieldKey(button) is not { Length: > 0 } fieldKey) return;

        var scope = FindScope(button);
        var input = scope?.GetValue(ActiveInputProperty) as TextBox;
        var currentText = input?.Text ?? "";
        var start = scope?.GetValue(LastSelectionStartProperty) is int savedStart
            ? Math.Clamp(savedStart, 0, currentText.Length)
            : currentText.Length;
        var length = scope?.GetValue(LastSelectionLengthProperty) is int savedLength
            ? Math.Clamp(savedLength, 0, Math.Max(0, currentText.Length - start))
            : 0;

        var request = new PathFieldInsertionRequest(fieldKey, start, length);
        if (!command.CanExecute(request)) return;

        var previousLength = currentText.Length;
        command.Execute(request);

        if (input is { IsVisible: true })
        {
            var delta = input.Text.Length - previousLength + length;
            var caret = Math.Clamp(start + delta, 0, input.Text.Length);
            input.Focus();
            input.CaretIndex = caret;
            scope?.SetValue(LastSelectionStartProperty, caret);
            scope?.SetValue(LastSelectionLengthProperty, 0);
        }
    }

    private static DependencyObject? FindScope(DependencyObject origin)
    {
        for (DependencyObject? current = origin; current is not null; current = VisualTreeHelper.GetParent(current))
            if (GetIsScope(current)) return current;
        return null;
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using BarChip.View.ViewModels.Csv;

namespace BarChip.View.Uc;

/// <summary>把字段拖放转换为 ViewModel 命令。只允许在当前模板的取值单元格放置。</summary>
public static class CsvFieldDrag
{
    private const string DragFormat = "BarChip.Csv.Field";
    private static readonly DependencyProperty OriginProperty = DependencyProperty.RegisterAttached(
        "Origin", typeof(Point?), typeof(CsvFieldDrag));
    private static readonly DependencyPropertyKey IsDragOverPropertyKey = DependencyProperty.RegisterAttachedReadOnly(
        "IsDragOver", typeof(bool), typeof(CsvFieldDrag), new PropertyMetadata(false));
    public static readonly DependencyProperty IsDragOverProperty = IsDragOverPropertyKey.DependencyProperty;
    public static readonly DependencyProperty FieldIdProperty = DependencyProperty.RegisterAttached(
        "FieldId", typeof(string), typeof(CsvFieldDrag), new PropertyMetadata(null, OnFieldIdChanged));
    public static readonly DependencyProperty DropCommandProperty = DependencyProperty.RegisterAttached(
        "DropCommand", typeof(ICommand), typeof(CsvFieldDrag), new PropertyMetadata(null, OnDropCommandChanged));
    public static readonly DependencyProperty AddCommandProperty = DependencyProperty.RegisterAttached(
        "AddCommand", typeof(ICommand), typeof(CsvFieldDrag), new PropertyMetadata(null, OnAddCommandChanged));

    public static bool GetIsDragOver(DependencyObject element) => (bool)element.GetValue(IsDragOverProperty);
    public static string? GetFieldId(DependencyObject element) => (string?)element.GetValue(FieldIdProperty);
    public static void SetFieldId(DependencyObject element, string? value) => element.SetValue(FieldIdProperty, value);
    public static ICommand? GetDropCommand(DependencyObject element) => (ICommand?)element.GetValue(DropCommandProperty);
    public static void SetDropCommand(DependencyObject element, ICommand? value) => element.SetValue(DropCommandProperty, value);
    public static ICommand? GetAddCommand(DependencyObject element) => (ICommand?)element.GetValue(AddCommandProperty);
    public static void SetAddCommand(DependencyObject element, ICommand? value) => element.SetValue(AddCommandProperty, value);

    private static void OnAddCommandChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not FrameworkElement element) return;
        element.PreviewMouseLeftButtonDown -= AddOnDoubleClick;
        if (args.NewValue is ICommand)
            element.PreviewMouseLeftButtonDown += AddOnDoubleClick;
    }

    private static void AddOnDoubleClick(object sender, MouseButtonEventArgs args)
    {
        var source = (FrameworkElement)sender;
        if (args.ClickCount != 2 || args.OriginalSource is not DependencyObject original
            || IsFromAddButton(original, source)) return;
        var id = GetFieldId(source);
        if (id is not null && GetAddCommand(source) is { } command && command.CanExecute(id))
        {
            source.ClearValue(OriginProperty);
            command.Execute(id);
            args.Handled = true;
        }
    }

    private static void OnFieldIdChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not FrameworkElement element) return;
        element.PreviewMouseLeftButtonDown -= RecordOrigin;
        element.PreviewMouseMove -= StartDrag;
        if (args.NewValue is not string) return;
        element.PreviewMouseLeftButtonDown += RecordOrigin;
        element.PreviewMouseMove += StartDrag;
    }

    private static void RecordOrigin(object sender, MouseButtonEventArgs args)
    {
        var source = (FrameworkElement)sender;
        if (args.OriginalSource is DependencyObject original && IsFromAddButton(original, source)) return;
        source.SetValue(OriginProperty, args.GetPosition(source));
    }

    private static bool IsFromAddButton(DependencyObject? current, DependencyObject source)
    {
        while (current is not null && current != source)
        {
            if (current is Button) return true;
            current = current switch
            {
                FrameworkContentElement content => content.Parent,
                Visual visual => VisualTreeHelper.GetParent(visual),
                _ => null
            };
        }
        return false;
    }

    private static void StartDrag(object sender, MouseEventArgs args)
    {
        var source = (FrameworkElement)sender;
        if (args.LeftButton != MouseButtonState.Pressed)
        {
            source.ClearValue(OriginProperty);
            return;
        }
        if (source.GetValue(OriginProperty) is not Point origin || GetFieldId(source) is not { } fieldId) return;
        Point current = args.GetPosition(source);
        if (Math.Abs(current.X - origin.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(current.Y - origin.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        source.ClearValue(OriginProperty);
        DragDrop.DoDragDrop(source, new DataObject(DragFormat, fieldId), DragDropEffects.Copy);
    }

    private static void OnDropCommandChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not FrameworkElement target) return;
        target.DragOver -= DragOver;
        target.DragLeave -= DragLeave;
        target.Drop -= Drop;
        target.AllowDrop = args.NewValue is ICommand;
        if (!target.AllowDrop) return;
        target.DragOver += DragOver;
        target.DragLeave += DragLeave;
        target.Drop += Drop;
    }

    private static CsvWorkspaceFieldDrop? ResolveDrop(FrameworkElement target, DragEventArgs args) =>
        args.Data.GetDataPresent(DragFormat) && args.Data.GetData(DragFormat) is string fieldId
            && target.DataContext is CsvWorkspaceColumn column
            ? new CsvWorkspaceFieldDrop(fieldId, column)
            : null;

    private static void DragOver(object sender, DragEventArgs args)
    {
        var target = (FrameworkElement)sender;
        var drop = ResolveDrop(target, args);
        var accepted = drop is not null && GetDropCommand(target)?.CanExecute(drop) == true;
        target.SetValue(IsDragOverPropertyKey, accepted);
        args.Effects = accepted ? DragDropEffects.Copy : DragDropEffects.None;
        args.Handled = true;
    }

    private static void DragLeave(object sender, DragEventArgs args) =>
        ((FrameworkElement)sender).ClearValue(IsDragOverPropertyKey);

    private static void Drop(object sender, DragEventArgs args)
    {
        var target = (FrameworkElement)sender;
        target.ClearValue(IsDragOverPropertyKey);
        var drop = ResolveDrop(target, args);
        var command = GetDropCommand(target);
        if (drop is not null && command?.CanExecute(drop) == true)
            command.Execute(drop);
        args.Handled = true;
    }
}

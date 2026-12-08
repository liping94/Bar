using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace BarChip.View.Uc;

/// <summary>将只读单元格的单击或 Enter 转成以当前行数据为参数的命令。</summary>
public static class DataGridCellClick
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(DataGridCellClick), new PropertyMetadata(null, OnCommandChanged));

    private static readonly DependencyProperty PressedItemProperty = DependencyProperty.RegisterAttached(
        "PressedItem", typeof(object), typeof(DataGridCellClick));

    public static ICommand? GetCommand(DependencyObject element) => (ICommand?)element.GetValue(CommandProperty);
    public static void SetCommand(DependencyObject element, ICommand? value) => element.SetValue(CommandProperty, value);

    private static void OnCommandChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not DataGridCell cell) return;
        cell.PreviewMouseLeftButtonDown -= OnMouseDown;
        cell.PreviewMouseLeftButtonUp -= OnMouseUp;
        cell.MouseLeave -= OnMouseLeave;
        cell.PreviewKeyDown -= OnKeyDown;
        cell.ClearValue(PressedItemProperty);
        if (e.NewValue is not ICommand) return;
        cell.PreviewMouseLeftButtonDown += OnMouseDown;
        cell.PreviewMouseLeftButtonUp += OnMouseUp;
        cell.MouseLeave += OnMouseLeave;
        cell.PreviewKeyDown += OnKeyDown;
    }

    private static void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        var cell = (DataGridCell)sender;
        cell.SetValue(PressedItemProperty, e.ClickCount == 1 ? cell.DataContext : null);
    }

    private static void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        var cell = (DataGridCell)sender;
        var item = cell.GetValue(PressedItemProperty);
        cell.ClearValue(PressedItemProperty);
        if (item is null || !ReferenceEquals(item, cell.DataContext)) return;

        // 让 DataGrid 完成本次选择和鼠标事件后再打开模态弹窗。
        cell.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (cell.IsLoaded && ReferenceEquals(item, cell.DataContext)) Execute(cell);
        }));
    }

    private static void OnMouseLeave(object sender, MouseEventArgs e)
        => ((DataGridCell)sender).ClearValue(PressedItemProperty);

    private static void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !e.IsRepeat && Execute((DataGridCell)sender)) e.Handled = true;
    }

    private static bool Execute(DataGridCell cell)
    {
        if (!cell.IsEnabled || cell.DataContext is not { } item || GetCommand(cell) is not { } command
            || !command.CanExecute(item)) return false;
        command.Execute(item);
        return true;
    }
}

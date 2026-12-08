using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace BarChip.View.Uc;

/// <summary>把数据行双击转换为携带该行对象的 ViewModel 命令。</summary>
public static class DataGridRowDoubleClick
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(DataGridRowDoubleClick), new PropertyMetadata(null, OnCommandChanged));

    public static ICommand? GetCommand(DependencyObject element) => (ICommand?)element.GetValue(CommandProperty);
    public static void SetCommand(DependencyObject element, ICommand? value) => element.SetValue(CommandProperty, value);

    private static void OnCommandChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not DataGrid grid) return;
        grid.PreviewMouseDoubleClick -= OnPreviewMouseDoubleClick;
        if (e.NewValue is ICommand)
            grid.PreviewMouseDoubleClick += OnPreviewMouseDoubleClick;
    }

    private static void OnPreviewMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || sender is not DataGrid grid || !grid.IsEnabled
            || GetCommand(grid) is not { } command
            || e.OriginalSource is not DependencyObject source)
            return;

        // 双击行内按钮仍由按钮本身处理，不触发行编辑。
        for (var current = source; current is not null && current != grid; current = ParentOf(current))
            if (current is ButtonBase) return;

        var row = ItemsControl.ContainerFromElement(grid, source) as DataGridRow;
        if (row is null || !command.CanExecute(row.Item)) return;
        command.Execute(row.Item);
        e.Handled = true;
    }

    private static DependencyObject? ParentOf(DependencyObject element) => element switch
    {
        Visual or System.Windows.Media.Media3D.Visual3D => VisualTreeHelper.GetParent(element),
        _ => LogicalTreeHelper.GetParent(element)
    };
}

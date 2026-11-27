using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace BarChip.View.Uc;

/// <summary>在虚拟化列表生成目标行后，将键盘焦点送到该行的常驻输入框。</summary>
public static class InlineGridEditorFocus
{
    public static readonly DependencyProperty ItemProperty = DependencyProperty.RegisterAttached("Item", typeof(object),
        typeof(InlineGridEditorFocus), new PropertyMetadata(null, OnItemChanged));

    public static object? GetItem(DependencyObject element) => element.GetValue(ItemProperty);
    public static void SetItem(DependencyObject element, object? value) => element.SetValue(ItemProperty, value);

    private static void OnItemChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not DataGrid grid || e.NewValue is not { } item) return;
        grid.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (!grid.IsVisible || !ReferenceEquals(GetItem(grid), item) || !grid.Items.Contains(item)) return;
            grid.ScrollIntoView(item);
            grid.UpdateLayout();
            if (grid.ItemContainerGenerator.ContainerFromItem(item) is not DataGridRow row
                || FindEditor(row) is not { } editor) return;
            editor.BringIntoView();
            if (editor.Focus()) editor.SelectAll();
        }));
    }

    private static TextBox? FindEditor(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is TextBox { IsReadOnly: false } editor) return editor;
            if (FindEditor(child) is { } descendant) return descendant;
        }
        return null;
    }
}

using System.Windows;
using System.Windows.Controls;

namespace BarChip.Share.Behaviors;

/// <summary>将通过绑定选中的列表项滚动到可见区域。</summary>
public static class ListSelection
{
    public static readonly DependencyProperty ScrollIntoViewProperty = DependencyProperty.RegisterAttached(
        "ScrollIntoView", typeof(bool), typeof(ListSelection), new PropertyMetadata(false, OnScrollIntoViewChanged));

    public static bool GetScrollIntoView(DependencyObject element) => (bool)element.GetValue(ScrollIntoViewProperty);
    public static void SetScrollIntoView(DependencyObject element, bool value) => element.SetValue(ScrollIntoViewProperty, value);

    private static void OnScrollIntoViewChanged(DependencyObject element, DependencyPropertyChangedEventArgs args)
    {
        if (element is not ListBox list) return;
        if ((bool)args.NewValue)
        {
            list.Loaded += OnLoaded;
            list.SelectionChanged += OnSelectionChanged;
            if (list.IsLoaded) RevealSelection(list);
        }
        else
        {
            list.Loaded -= OnLoaded;
            list.SelectionChanged -= OnSelectionChanged;
        }
    }

    private static void OnLoaded(object sender, RoutedEventArgs args) => RevealSelection((ListBox)sender);

    private static void OnSelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (ReferenceEquals(sender, args.OriginalSource) && sender is ListBox { IsLoaded: true } list)
            RevealSelection(list);
    }

    private static void RevealSelection(ListBox list)
    {
        if (list.SelectedItem is { } selected)
            list.ScrollIntoView(selected);
    }
}

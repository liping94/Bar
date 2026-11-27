using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace BarChip.View.Uc;

/// <summary>宽屏显示字段库、模板和属性三列。较窄时把属性区移至模板下方。</summary>
public sealed class CsvWorkspacePanel : Panel
{
    public static readonly DependencyProperty ViewportHeightProperty = DependencyProperty.Register(
        nameof(ViewportHeight), typeof(double), typeof(CsvWorkspacePanel),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private const double Gap = 14;
    private const double WideCatalogWidth = 238;
    private const double NarrowCatalogWidth = 220;
    private const double InspectorWidth = 225;
    private const double ThreeColumnWidth = 930;
    private const double TwoColumnWidth = 650;
    private const double MinimumPanelHeight = 360;

    public double ViewportHeight
    {
        get => (double)GetValue(ViewportHeightProperty);
        set => SetValue(ViewportHeightProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (InternalChildren.Count != 3)
            return new Size();

        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : ThreeColumnWidth;
        var height = WorkspaceHeight;
        var catalog = InternalChildren[0];
        var template = InternalChildren[1];
        var inspector = InternalChildren[2];
        if (width >= ThreeColumnWidth)
        {
            // 外层可在窗口很矮时滚动，宽屏时内部列表和预览使用同一可视高度。
            catalog.Measure(new Size(WideCatalogWidth, height));
            template.Measure(new Size(width - WideCatalogWidth - InspectorWidth - Gap * 2, height));
            inspector.Measure(new Size(InspectorWidth, height));
            return new Size(width, height);
        }

        var templateWidth = width >= TwoColumnWidth ? width - NarrowCatalogWidth - Gap : width;
        template.Measure(new Size(templateWidth, height));
        inspector.Measure(new Size(templateWidth, double.PositiveInfinity));
        if (width >= TwoColumnWidth)
        {
            height += inspector.DesiredSize.Height + Gap;
            catalog.Measure(new Size(NarrowCatalogWidth, height));
        }
        else
        {
            catalog.Measure(new Size(width, height));
            height += WorkspaceHeight + inspector.DesiredSize.Height + Gap * 2;
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (InternalChildren.Count != 3)
            return finalSize;

        var width = finalSize.Width;
        var height = WorkspaceHeight;
        var catalog = InternalChildren[0];
        var template = InternalChildren[1];
        var inspector = InternalChildren[2];
        if (width >= ThreeColumnWidth)
        {
            var templateWidth = width - WideCatalogWidth - InspectorWidth - Gap * 2;
            catalog.Arrange(new Rect(0, 0, WideCatalogWidth, finalSize.Height));
            template.Arrange(new Rect(WideCatalogWidth + Gap, 0, templateWidth, finalSize.Height));
            inspector.Arrange(new Rect(width - InspectorWidth, 0, InspectorWidth, finalSize.Height));
        }
        else if (width >= TwoColumnWidth)
        {
            var templateWidth = width - NarrowCatalogWidth - Gap;
            catalog.Arrange(new Rect(0, 0, NarrowCatalogWidth, finalSize.Height));
            template.Arrange(new Rect(NarrowCatalogWidth + Gap, 0, templateWidth, height));
            inspector.Arrange(new Rect(NarrowCatalogWidth + Gap, height + Gap, templateWidth, inspector.DesiredSize.Height));
        }
        else
        {
            template.Arrange(new Rect(0, 0, width, height));
            catalog.Arrange(new Rect(0, height + Gap, width, height));
            inspector.Arrange(new Rect(0, height * 2 + Gap * 2, width, inspector.DesiredSize.Height));
        }
        return finalSize;
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (e.Handled || e.Delta == 0 || e.OriginalSource is not DependencyObject source)
            return;

        // 窄窗下内部滚动区到达边界后，把滚轮交给仍可滚动的外层，便于进入下一面板。
        var passedScrollViewer = false;
        for (DependencyObject? current = source; current != null; current = GetParent(current))
        {
            if (current is ComboBox || (ReferenceEquals(current, this) && !passedScrollViewer))
                return;
            if (current is not ScrollViewer scrollViewer)
                continue;

            var canScroll = scrollViewer.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled
                && (e.Delta > 0 ? scrollViewer.VerticalOffset > 0 : scrollViewer.VerticalOffset < scrollViewer.ScrollableHeight);
            if (canScroll)
            {
                if (passedScrollViewer)
                {
                    e.Handled = true;
                    scrollViewer.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                    {
                        RoutedEvent = Mouse.MouseWheelEvent,
                        Source = scrollViewer
                    });
                }
                return;
            }

            passedScrollViewer = true;
        }
    }

    private static DependencyObject? GetParent(DependencyObject element) => element switch
    {
        Visual or Visual3D => VisualTreeHelper.GetParent(element),
        FrameworkContentElement content => content.Parent,
        _ => null
    };

    private double WorkspaceHeight => double.IsFinite(ViewportHeight)
        ? Math.Max(ViewportHeight, MinimumPanelHeight)
        : MinimumPanelHeight;
}

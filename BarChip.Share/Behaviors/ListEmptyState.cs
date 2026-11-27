using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;

namespace BarChip.Share.Behaviors;

/// <summary>在列表内容区显示共享图形，不参与列表的测量和交互。</summary>
public static class ListEmptyState
{
    public static readonly DependencyProperty ShowProperty = DependencyProperty.RegisterAttached(
        "Show", typeof(bool), typeof(ListEmptyState), new PropertyMetadata(false, OnShowChanged));

    private static readonly DependencyProperty AdornerProperty = DependencyProperty.RegisterAttached(
        "Adorner", typeof(EmptyListAdorner), typeof(ListEmptyState));

    public static bool GetShow(DependencyObject element) => (bool)element.GetValue(ShowProperty);
    public static void SetShow(DependencyObject element, bool value) => element.SetValue(ShowProperty, value);

    private static void OnShowChanged(DependencyObject element, DependencyPropertyChangedEventArgs args)
    {
        if (element is not ItemsControl list) return;
        if ((bool)args.NewValue)
        {
            list.Loaded += OnLoaded;
            list.Unloaded += OnUnloaded;
            if (list.IsLoaded) Attach(list);
        }
        else
        {
            list.Loaded -= OnLoaded;
            list.Unloaded -= OnUnloaded;
            Detach(list);
        }
    }

    private static void OnLoaded(object sender, RoutedEventArgs args) => Attach((ItemsControl)sender);
    private static void OnUnloaded(object sender, RoutedEventArgs args) => Detach((ItemsControl)sender);

    private static void Attach(ItemsControl list)
    {
        if (list.GetValue(AdornerProperty) is not null || AdornerLayer.GetAdornerLayer(list) is not { } layer)
            return;
        var adorner = new EmptyListAdorner(list, layer);
        layer.Add(adorner);
        list.SetValue(AdornerProperty, adorner);
    }

    private static void Detach(ItemsControl list)
    {
        if (list.GetValue(AdornerProperty) is not EmptyListAdorner adorner) return;
        adorner.Layer.Remove(adorner);
        list.ClearValue(AdornerProperty);
    }

    private sealed class EmptyListAdorner : Adorner
    {
        private readonly Image _image;

        public EmptyListAdorner(ItemsControl list, AdornerLayer layer) : base(list)
        {
            Layer = layer;
            IsHitTestVisible = false;
            IsClipEnabled = true;
            _image = new Image { DataContext = list };
            _image.SetResourceReference(StyleProperty, "ListEmptyAdornerIllustration");
            AddVisualChild(_image);
        }

        public AdornerLayer Layer { get; }

        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => _image;

        protected override Size MeasureOverride(Size constraint)
        {
            var size = AdornedElement.RenderSize;
            _image.Measure(size);
            return size;
        }

        protected override Size ArrangeOverride(Size size)
        {
            // 表格保留列头，插图只在列头下方的内容区居中。
            var top = 0d;
            if (_image.Visibility == Visibility.Visible && AdornedElement is DataGrid grid && FindHeaders(grid) is { } headers)
                top = Math.Clamp(headers.TranslatePoint(new Point(0, headers.ActualHeight), grid).Y, 0, size.Height);
            _image.Arrange(new Rect(0, top, size.Width, size.Height - top));
            return size;
        }

        private static DataGridColumnHeadersPresenter? FindHeaders(DependencyObject parent)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is DataGridColumnHeadersPresenter { IsVisible: true } headers) return headers;
                if (FindHeaders(child) is { } nested) return nested;
            }
            return null;
        }
    }
}

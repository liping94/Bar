using System.Windows;
using System.Windows.Media;
using BarChip.View.Services.Diagnostics;

namespace BarChip.View.Uc;

/// <summary>记录工作区就绪后的第一帧渲染。</summary>
public static class OperationContentFrame
{
    public static readonly DependencyProperty ObserveReadyProperty = DependencyProperty.RegisterAttached(
        "ObserveReady", typeof(bool), typeof(OperationContentFrame), new PropertyMetadata(false, ReadyChanged));

    private static readonly DependencyPropertyKey HasRenderedPropertyKey = DependencyProperty.RegisterAttachedReadOnly(
        "HasRendered", typeof(bool), typeof(OperationContentFrame),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static readonly DependencyProperty HasRenderedProperty = HasRenderedPropertyKey.DependencyProperty;

    public static bool GetHasRendered(DependencyObject element) => (bool)element.GetValue(HasRenderedProperty);

    public static bool GetObserveReady(DependencyObject element) => (bool)element.GetValue(ObserveReadyProperty);

    public static void SetObserveReady(DependencyObject element, bool value) => element.SetValue(ObserveReadyProperty, value);

    private static void ReadyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not FrameworkElement element || GetHasRendered(element)) return;

        element.Loaded -= Loaded;
        if (args.NewValue is not true) return;
        element.Loaded += Loaded;
        if (element.IsLoaded) ObserveFrame(element);
    }

    private static void Loaded(object sender, RoutedEventArgs args) => ObserveFrame((FrameworkElement)sender);

    private static void ObserveFrame(FrameworkElement element)
    {
        element.Unloaded += Unloaded;
        CompositionTarget.Rendering += Rendering;

        void Detach()
        {
            element.Unloaded -= Unloaded;
            CompositionTarget.Rendering -= Rendering;
        }

        void Unloaded(object _, RoutedEventArgs e) => Detach();

        void Rendering(object? _, EventArgs e)
        {
            if (!GetObserveReady(element)) { Detach(); return; }
            if (!element.IsVisible || element.ActualWidth <= 0 || element.ActualHeight <= 0) return;
            Detach();
            element.Loaded -= Loaded;
            OperationStartupMetrics.Mark("dashboard-content-frame");
            // 画完工作区首帧后，恢复缓存页面和图表切换时的优先绘制。
            element.SetValue(HasRenderedPropertyKey, true);
        }
    }
}

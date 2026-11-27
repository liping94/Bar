using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace BarChip.Share.Behaviors;

/// <summary>统一拦截空提示和重复文字；图标含义及错误详情仍可显式提供。</summary>
public static class ToolTipPolicy
{
    private static bool _initialized;

    /// <summary>在创建窗口前调用一次，同时覆盖登录窗口和业务页面。</summary>
    public static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        EventManager.RegisterClassHandler(typeof(FrameworkElement), ToolTipService.ToolTipOpeningEvent,
            new ToolTipEventHandler(OnOpening));
        EventManager.RegisterClassHandler(typeof(FrameworkContentElement), ToolTipService.ToolTipOpeningEvent,
            new ToolTipEventHandler(OnOpening));
        EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler(OnOpened));
    }

    private static void OnOpening(object sender, ToolTipEventArgs e)
    {
        // 只检查提示所属元素，避免祖先上的空提示误拦截子控件的有效详情。
        if (!ReferenceEquals(sender, e.OriginalSource) || sender is not DependencyObject owner) return;
        var content = ToolTipService.GetToolTip(owner);
        if (content is ToolTip tip)
        {
            if (tip.ContentTemplate is not null || tip.ContentTemplateSelector is not null) return;
            content = tip.Content;
        }
        if (content is null || content is string text && string.IsNullOrWhiteSpace(text))
        {
            e.Handled = true;
            return;
        }
        if (content is not string description) return;
        var visibleText = owner switch
        {
            TextBlock label => label.Text,
            TextBox input => input.Text,
            ContentControl { Content: string caption } => caption,
            _ => null
        };
        if (visibleText is not null && string.Equals(description.Trim(), visibleText.Trim(), StringComparison.Ordinal))
            e.Handled = true;
    }

    private static void OnOpened(object sender, RoutedEventArgs e)
    {
        if (sender is not ToolTip tip || !ReferenceEquals(sender, e.OriginalSource)) return;
        // 组合详情的绑定需等到 Popup 接好数据上下文后再判断，在绘制前关闭空内容。
        tip.Dispatcher.BeginInvoke(DispatcherPriority.DataBind, new Action(() =>
        {
            if (tip.IsOpen && tip.ContentTemplate is null && tip.ContentTemplateSelector is null && !HasContent(tip.Content))
                tip.IsOpen = false;
        }));
    }

    private static bool HasContent(object? content) => content switch
    {
        null => false,
        string text => !string.IsNullOrWhiteSpace(text),
        TextBlock text => !string.IsNullOrWhiteSpace(text.Text),
        Panel panel => panel.Children.Cast<UIElement>().Any(child => child.Visibility == Visibility.Visible && HasContent(child)),
        Decorator decorator => HasContent(decorator.Child),
        ContentControl control => control.ContentTemplate is not null || control.ContentTemplateSelector is not null || HasContent(control.Content),
        Image image => image.Source is not null,
        System.Windows.Shapes.Path path => path.Data is not null,
        _ => true
    };
}

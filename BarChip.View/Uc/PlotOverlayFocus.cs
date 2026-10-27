using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace BarChip.View.Uc;

/// <summary>
/// 仅管理抽屉的视图焦点；业务开关仍由 ViewModel 持有。
/// </summary>
public static class PlotOverlayFocus
{
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.RegisterAttached(
        "IsActive", typeof(bool), typeof(PlotOverlayFocus), new PropertyMetadata(false, Changed));
    private static readonly DependencyProperty ReturnFocusProperty = DependencyProperty.RegisterAttached(
        "ReturnFocus", typeof(IInputElement), typeof(PlotOverlayFocus));
    /// <summary>
    /// 获取是否当前活动状态。
    /// </summary>
    /// <param name="obj">目标依赖对象。</param>
    /// <returns>目标对象是否处于活动状态。</returns>
    public static bool GetIsActive(DependencyObject obj) => (bool)obj.GetValue(IsActiveProperty);
    /// <summary>
    /// 设置是否当前活动状态。
    /// </summary>
    /// <param name="obj">目标依赖对象。</param>
    /// <param name="value">待处理的值。</param>
    public static void SetIsActive(DependencyObject obj, bool value) => obj.SetValue(IsActiveProperty, value);
    /// <summary>
    /// 在配置变化后同步关联状态。
    /// </summary>
    /// <param name="d">目标依赖对象。</param>
    /// <param name="e">事件参数。</param>
    private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) return;
        if ((bool)e.NewValue) element.SetValue(ReturnFocusProperty, Keyboard.FocusedElement);
        element.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if ((bool)e.NewValue != GetIsActive(element)) return;
            if (GetIsActive(element))
            {
                if (element.IsVisible) element.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            }
            else if (element.GetValue(ReturnFocusProperty) is UIElement { IsVisible: true, IsEnabled: true } previous)
                previous.Focus();
        }));
    }
}

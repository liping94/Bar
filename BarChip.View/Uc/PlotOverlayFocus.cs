using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace BarChip.View.Uc;

/// <summary>仅管理抽屉的视图焦点；业务开关仍由 ViewModel 持有。</summary>
public static class PlotOverlayFocus
{
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.RegisterAttached(
        "IsActive", typeof(bool), typeof(PlotOverlayFocus), new PropertyMetadata(false, Changed));
    private static readonly DependencyProperty ReturnFocusProperty = DependencyProperty.RegisterAttached(
        "ReturnFocus", typeof(IInputElement), typeof(PlotOverlayFocus));
    public static bool GetIsActive(DependencyObject obj) => (bool)obj.GetValue(IsActiveProperty);
    public static void SetIsActive(DependencyObject obj, bool value) => obj.SetValue(IsActiveProperty, value);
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

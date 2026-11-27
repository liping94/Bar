using System.Windows;
using System.Windows.Controls.Primitives;

namespace BarChip.Share.Behaviors;

/// <summary>将同一个弹层定位到当前点击的按钮。</summary>
public static class PopupAnchor
{
    public static readonly DependencyProperty PopupProperty = DependencyProperty.RegisterAttached(
        "Popup", typeof(Popup), typeof(PopupAnchor), new PropertyMetadata(null, OnPopupChanged));

    public static Popup? GetPopup(DependencyObject element) => (Popup?)element.GetValue(PopupProperty);

    public static void SetPopup(DependencyObject element, Popup? value) => element.SetValue(PopupProperty, value);

    private static void OnPopupChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not ButtonBase button) return;
        if (e.OldValue is Popup previousPopup)
        {
            button.Click -= SetPlacementTarget;
            button.Unloaded -= OnAnchorUnloaded;
            ClearPlacementTarget(button, previousPopup);
        }

        if (e.NewValue is Popup)
        {
            button.Click += SetPlacementTarget;
            button.Unloaded += OnAnchorUnloaded;
        }
    }

    private static void SetPlacementTarget(object sender, RoutedEventArgs e)
    {
        // Click 先于按钮命令触发，因此弹层在打开时已经拿到当前锚点。
        if (sender is ButtonBase button && ReferenceEquals(e.Source, button) && GetPopup(button) is { } popup)
            popup.SetCurrentValue(Popup.PlacementTargetProperty, button);
    }

    private static void OnAnchorUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is ButtonBase button && GetPopup(button) is { } popup)
            ClearPlacementTarget(button, popup);
    }

    private static void ClearPlacementTarget(ButtonBase button, Popup popup)
    {
        // 点位列表重建或页面卸载时，关闭失去锚点的弹层。
        if (!ReferenceEquals(popup.PlacementTarget, button)) return;
        popup.SetCurrentValue(Popup.IsOpenProperty, false);
        popup.SetCurrentValue(Popup.PlacementTargetProperty, null);
    }
}

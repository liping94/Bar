using System.Windows;
using System.Windows.Controls.Primitives;

namespace BarChip.Share.Behaviors;

/// <summary>为弹层设置按钮锚点，并在需要时跟踪锚点位置。</summary>
public static class PopupAnchor
{
    public static readonly DependencyProperty PopupProperty = DependencyProperty.RegisterAttached(
        "Popup", typeof(Popup), typeof(PopupAnchor), new PropertyMetadata(null, OnPopupChanged));

    public static readonly DependencyProperty FollowPlacementTargetProperty = DependencyProperty.RegisterAttached(
        "FollowPlacementTarget", typeof(bool), typeof(PopupAnchor), new PropertyMetadata(false, OnFollowPlacementTargetChanged));

    private static readonly DependencyProperty PlacementTrackerProperty = DependencyProperty.RegisterAttached(
        "PlacementTracker", typeof(PlacementTracker), typeof(PopupAnchor));

    public static Popup? GetPopup(DependencyObject element) => (Popup?)element.GetValue(PopupProperty);

    public static void SetPopup(DependencyObject element, Popup? value) => element.SetValue(PopupProperty, value);

    public static bool GetFollowPlacementTarget(DependencyObject element) => (bool)element.GetValue(FollowPlacementTargetProperty);

    public static void SetFollowPlacementTarget(DependencyObject element, bool value) => element.SetValue(FollowPlacementTargetProperty, value);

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

    private static void OnFollowPlacementTargetChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not Popup popup) return;
        if (e.NewValue is true)
        {
            popup.Opened += StartTracking;
            popup.Closed += StopTracking;
            if (popup.IsOpen) StartTracking(popup, EventArgs.Empty);
        }
        else
        {
            popup.Opened -= StartTracking;
            popup.Closed -= StopTracking;
            StopTracking(popup, EventArgs.Empty);
        }
    }

    private static void StartTracking(object? sender, EventArgs e)
    {
        if (sender is not Popup { PlacementTarget: FrameworkElement target } popup || Window.GetWindow(target) is not { } window)
            return;

        StopTracking(popup, e);
        popup.SetValue(PlacementTrackerProperty, new PlacementTracker(popup, target, window));
    }

    private static void StopTracking(object? sender, EventArgs e)
    {
        if (sender is not Popup popup || popup.GetValue(PlacementTrackerProperty) is not PlacementTracker tracker)
            return;

        tracker.Dispose();
        popup.ClearValue(PlacementTrackerProperty);
    }

    private sealed class PlacementTracker : IDisposable
    {
        private readonly Popup _popup;
        private readonly FrameworkElement _target;
        private readonly Window _window;
        private Rect _bounds = Rect.Empty;

        public PlacementTracker(Popup popup, FrameworkElement target, Window window)
        {
            _popup = popup;
            _target = target;
            _window = window;
            _target.LayoutUpdated += UpdatePlacement;
            _window.LocationChanged += UpdatePlacement;
        }

        private void UpdatePlacement(object? sender, EventArgs e)
        {
            if (!_popup.IsOpen || PresentationSource.FromVisual(_target) is null) return;
            var bounds = new Rect(_target.PointToScreen(new Point()),
                _target.PointToScreen(new Point(_target.ActualWidth, _target.ActualHeight)));
            if (bounds == _bounds) return;
            _bounds = bounds;

            // Popup 使用独立窗口。锚点移动后触发原生定位，保留系统的屏幕边缘避让。
            var offset = _popup.HorizontalOffset;
            _popup.SetCurrentValue(Popup.HorizontalOffsetProperty, offset + 0.01);
            _popup.SetCurrentValue(Popup.HorizontalOffsetProperty, offset);
        }

        public void Dispose()
        {
            _target.LayoutUpdated -= UpdatePlacement;
            _window.LocationChanged -= UpdatePlacement;
        }
    }
}

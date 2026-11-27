using BarChip.View.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace BarChip.View.Uc;

/// <summary>在添加按钮旁承载设备候选，管理浮层的定位、键盘焦点及关闭。</summary>
public partial class StationDeviceMenu : UserControl
{
    private ScrollViewer? _scrollViewer;
    public static readonly DependencyProperty CandidatesProperty = DependencyProperty.Register(nameof(Candidates), typeof(StationDeviceCandidatesViewModel), typeof(StationDeviceMenu));
    public static readonly DependencyProperty IsOpenProperty = DependencyProperty.Register(nameof(IsOpen), typeof(bool), typeof(StationDeviceMenu));
    public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(nameof(Header), typeof(string), typeof(StationDeviceMenu), new PropertyMetadata(""));

    public StationDeviceCandidatesViewModel? Candidates { get => (StationDeviceCandidatesViewModel?)GetValue(CandidatesProperty); set => SetValue(CandidatesProperty, value); }
    public bool IsOpen { get => (bool)GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }
    public string Header { get => (string)GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }

    public StationDeviceMenu() => InitializeComponent();

    private void PopupOpened(object sender, EventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
    {
        if (DevicePopup.IsOpen) PopupSurface.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }));

    private void PopupClosed(object sender, EventArgs e)
    {
        if (IsEnabled && IsVisible && (PopupSurface.IsKeyboardFocusWithin || Keyboard.FocusedElement is null))
            MenuToggle.Focus();
    }

    private void MenuKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !DevicePopup.IsOpen) return;
        DismissMenu();
        MenuToggle.Focus();
        e.Handled = true;
    }

    private void MenuLoaded(object sender, RoutedEventArgs e)
    {
        for (DependencyObject? parent = VisualTreeHelper.GetParent(this); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is not ScrollViewer scrollViewer) continue;
            _scrollViewer = scrollViewer;
            _scrollViewer.ScrollChanged += ParentScrolled;
            break;
        }
    }

    private void ParentScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, _scrollViewer) && (e.VerticalChange != 0 || e.HorizontalChange != 0))
            DismissMenu();
    }

    private void DismissMenu() => SetCurrentValue(IsOpenProperty, false);

    private void MenuUnloaded(object sender, RoutedEventArgs e)
    {
        DismissMenu();
        if (_scrollViewer is not null) _scrollViewer.ScrollChanged -= ParentScrolled;
        _scrollViewer = null;
    }
    private void MenuVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsVisible) DismissMenu();
    }
    private void MenuEnabledChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsEnabled) DismissMenu();
    }
}

using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace BarChip.View.Uc;

/// <summary>工位设备的单击选择菜单；设备变更通过调用方命令处理。</summary>
public partial class StationDeviceMenu : UserControl
{
    private ScrollViewer? _scrollViewer;
    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(nameof(ItemsSource), typeof(IEnumerable), typeof(StationDeviceMenu));
    public static readonly DependencyProperty SelectDeviceCommandProperty = DependencyProperty.Register(nameof(SelectDeviceCommand), typeof(ICommand), typeof(StationDeviceMenu));
    public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(nameof(Header), typeof(string), typeof(StationDeviceMenu), new PropertyMetadata(""));
    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(nameof(Icon), typeof(Geometry), typeof(StationDeviceMenu));

    public IEnumerable? ItemsSource { get => (IEnumerable?)GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    public ICommand? SelectDeviceCommand { get => (ICommand?)GetValue(SelectDeviceCommandProperty); set => SetValue(SelectDeviceCommandProperty, value); }
    public string Header { get => (string)GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }
    public Geometry? Icon { get => (Geometry?)GetValue(IconProperty); set => SetValue(IconProperty, value); }

    public StationDeviceMenu()
    {
        SetResourceReference(HeaderProperty, "UiAddDevice");
        InitializeComponent();
    }

    private void DeviceClicked(object sender, RoutedEventArgs e)
    {
        var device = ((FrameworkElement)sender).DataContext;
        if (SelectDeviceCommand?.CanExecute(device) != true) return;
        SelectDeviceCommand.Execute(device);
        CloseMenu();
    }

    private void PopupOpened(object sender, EventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
    {
        if (DevicePopup.IsOpen) PopupSurface.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }));

    private void MenuKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !DevicePopup.IsOpen) return;
        CloseMenu(); e.Handled = true;
    }

    private void CloseMenu()
    {
        MenuToggle.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, false);
        MenuToggle.Focus();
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
        if (e.VerticalChange != 0 || e.HorizontalChange != 0) DismissMenu();
    }

    private void DismissMenu() => DevicePopup.SetCurrentValue(System.Windows.Controls.Primitives.Popup.IsOpenProperty, false);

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

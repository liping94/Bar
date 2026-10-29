using System.Windows;
using System.Windows.Controls;

namespace BarChip.View.Views;

/// <summary>
/// 工位配置一级页面。
/// </summary>
public partial class StationConfigurationView : UserControl
{
   public static readonly DependencyProperty DeviceColumnsProperty = DependencyProperty.Register(
      nameof(DeviceColumns), typeof(int), typeof(StationConfigurationView), new PropertyMetadata(3));
   public int DeviceColumns { get => (int)GetValue(DeviceColumnsProperty); private set => SetValue(DeviceColumnsProperty, value); }
   public StationConfigurationView() => InitializeComponent();

   private void ViewSizeChanged(object sender, SizeChangedEventArgs e)
   {
      StationColumn.Width = new GridLength(e.NewSize.Width < 1400 ? 208 : 224);
      StationGap.Width = new GridLength(e.NewSize.Width < 1400 ? 12 : 16);
   }
   private void DeviceAreaSizeChanged(object sender, SizeChangedEventArgs e) => DeviceColumns = e.NewSize.Width >= 900 ? 3 : e.NewSize.Width >= 580 ? 2 : 1;
   private void AddStationClicked(object sender, RoutedEventArgs e) => StationSearch.Clear();
}

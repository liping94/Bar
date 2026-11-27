using System.Windows;
using System.Windows.Controls;

namespace BarChip.View.Views;

/// <summary>
/// 工位配置一级页面。
/// </summary>
public partial class StationConfigurationView : UserControl
{
   public StationConfigurationView() => InitializeComponent();

   private void ViewSizeChanged(object sender, SizeChangedEventArgs e)
   {
      StationColumn.Width = new GridLength(e.NewSize.Width < 1400 ? 208 : 224);
      StationGap.Width = new GridLength(e.NewSize.Width < 1400 ? 12 : 16);
   }
   private void AddStationClicked(object sender, RoutedEventArgs e) => StationSearch.Clear();
}

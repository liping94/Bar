using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BarChip.View.Views
{
    /// <summary>
    /// StationInfoView.xaml 的交互逻辑
    /// </summary>
    public partial class StationInfoView : UserControl
    {
        public StationInfoView()
        {
            InitializeComponent();
        }

        private void StationScrollPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            // 关闭的 ComboBox 只参与页面滚动，避免滚过已聚焦的替换框时误换硬件。
            var source = e.OriginalSource as DependencyObject;
            while (source is not null && source != StationScroll)
            {
                if (source is ComboBox picker)
                {
                    if (!picker.IsDropDownOpen)
                    {
                        e.Handled = true;
                        StationScroll.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                        {
                            RoutedEvent = Mouse.MouseWheelEvent
                        });
                    }
                    return;
                }
                source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
            }
        }

        private void StationScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            // 只处理主滚动区；菜单自身滚动不能关闭菜单。主区域移动时避免浮层留在旧位置。
            if (ReferenceEquals(e.OriginalSource, StationScroll) && e.VerticalChange != 0)
                CloseDevicePickers(StationScroll);
        }

        private static void CloseDevicePickers(DependencyObject parent)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is ComboBox picker) picker.SetCurrentValue(ComboBox.IsDropDownOpenProperty, false);
                else CloseDevicePickers(child);
            }
        }
    }
}

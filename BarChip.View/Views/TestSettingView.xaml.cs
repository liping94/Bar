using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace BarChip.View.Views
{
   /// <summary>
   /// TestSettingView.xaml 的交互逻辑
   /// </summary>
   public partial class TestSettingView : UserControl
   {
      /// <summary>
      /// 初始化 TestSettingView 实例。
      /// </summary>
      public TestSettingView()
      {
         InitializeComponent();
      }

      /// <summary>
      /// 根据视图尺寸变化重新安排布局。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void ViewSizeChanged(object sender, SizeChangedEventArgs e)
      {
         StationColumn.Width = new GridLength(e.NewSize.Width < 1400 ? 208 : 224);
         StationGap.Width = new GridLength(e.NewSize.Width < 1400 ? 12 : 16);
      }

      /// <summary>
      /// 响应工位添加按钮并打开编辑窗口。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void AddStationClicked(object sender, RoutedEventArgs e) => StationSearch.Clear();
   }
}

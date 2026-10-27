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
   /// TemperatureView.xaml 的交互逻辑
   /// </summary>
   public partial class TemperatureView : UserControl
   {
      /// <summary>
      /// 初始化 TemperatureView 实例。
      /// </summary>
      public TemperatureView()
      {
         InitializeComponent();
         Unloaded += (_, _) =>
         {
            if (DataContext is ViewModels.TemperatureViewModel viewModel)
               viewModel.CancelColorCommand.Execute(null);
         };
      }
   }
}

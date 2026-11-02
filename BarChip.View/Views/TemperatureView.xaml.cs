using System.Windows.Controls;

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

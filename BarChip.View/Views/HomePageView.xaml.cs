using System.Windows;

namespace BarChip.View.Views
{
   /// <summary>
   /// HomePageView.xaml 的交互逻辑
   /// </summary>
   public partial class HomePageView : Window
   {
      /// <summary>
      /// 初始化 HomePageView 实例。
      /// </summary>
      public HomePageView()
      {
         InitializeComponent();
         Closing += OnClosing;
      }

      private bool _closeReady, _closing;
      private async void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
      {
         if (_closeReady) return;
         e.Cancel = true;
         if (_closing) return;
         _closing = true;
         IsEnabled = false;
         try { await BarChip.Flow.Runtime.RunCoordinator.Shared.StopAsync(); }
         catch (Exception ex) { Serilog.Log.Error(ex, "应用停止任务时发生异常"); }
         _closeReady = true;
         Application.Current.Shutdown();
      }
   }
}

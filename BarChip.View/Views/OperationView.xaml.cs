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
using System.Windows.Threading;
using BarChip.View.Services;
using BarChip.View.ViewModels;

namespace BarChip.View.Views
{
   /// <summary>
   /// OperationView.xaml 的交互逻辑
   /// </summary>
   public partial class OperationView : UserControl
   {
      private bool _rendered;
      private int _generation;
      public OperationView()
      {
         OperationStartupMetrics.Mark("view-construction-start");
         InitializeComponent();
         OperationStartupMetrics.Mark("view-construction-end");
      }
      private void OnLoaded(object sender, RoutedEventArgs e)
      {
         if (_rendered) QueueInitialization();
         else { CompositionTarget.Rendering -= OnFirstFrame; CompositionTarget.Rendering += OnFirstFrame; }
      }
      private void OnFirstFrame(object? sender, EventArgs e)
      {
         if (!IsVisible || ActualWidth <= 0 || ActualHeight <= 0) return;
         CompositionTarget.Rendering -= OnFirstFrame;
         _rendered = true;
         OperationStartupMetrics.Mark("skeleton-frame");
         QueueInitialization();
      }
      private void QueueInitialization()
      {
         var generation = _generation;
         Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
         {
            if (IsLoaded && generation == _generation && DataContext is OperationViewModel page)
               page.LoadedCommand.Execute(null);
         }));
      }
      private void OnUnloaded(object sender, RoutedEventArgs e)
      {
         _generation++;
         CompositionTarget.Rendering -= OnFirstFrame;
      }
   }
}

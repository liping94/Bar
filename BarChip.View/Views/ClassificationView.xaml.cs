using System;
using System.Windows;
using System.Windows.Controls;
using BarChip.View.ViewModels;

namespace BarChip.View.Views
{
   /// <summary>
   /// ClassificationView.xaml 的交互逻辑
   /// </summary>
   public partial class ClassificationView : UserControl
   {
      private Window? _owner;

      public ClassificationView()
      {
         InitializeComponent();
         Loaded += ViewLoaded;
         Unloaded += ViewUnloaded;
      }

      private void GradeColorClick(object sender, RoutedEventArgs e)
      {
         // Button raises Click before executing its command, so anchor first, then open.
         if (sender is Button button) GradeColorPopup.PlacementTarget = button;
      }

      private void ViewLoaded(object sender, RoutedEventArgs e)
      {
         if (_owner is not null) return;
         _owner = Window.GetWindow(this);
         if (_owner is null) return;
         _owner.LocationChanged += CloseColorPopup;
         _owner.SizeChanged += CloseColorPopup;
      }

      private void ViewUnloaded(object sender, RoutedEventArgs e)
      {
         CloseColorPopup(sender, e);
         GradeColorPopup.PlacementTarget = null;
         if (_owner is null) return;
         _owner.LocationChanged -= CloseColorPopup;
         _owner.SizeChanged -= CloseColorPopup;
         _owner = null;
      }

      private void GradeColorPopupClosed(object sender, EventArgs e) => CloseColorPopup(sender, e);

      private void CloseColorPopup(object? sender, EventArgs e)
      {
         if (DataContext is ClassificationViewModel viewModel) viewModel.CancelColorCommand.Execute(null);
      }
   }
}

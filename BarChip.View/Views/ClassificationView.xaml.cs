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

      /// <summary>
      /// 初始化 ClassificationView 实例。
      /// </summary>
      public ClassificationView()
      {
         InitializeComponent();
         Loaded += ViewLoaded;
         Unloaded += ViewUnloaded;
      }

      /// <summary>
      /// 为选中的档位打开颜色选择弹窗。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void GradeColorClick(object sender, RoutedEventArgs e)
      {
         // Button raises Click before executing its command, so anchor first, then open.
         if (sender is Button button) GradeColorPopup.PlacementTarget = button;
      }

      /// <summary>
      /// 在视图加载后同步布局和数据。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void ViewLoaded(object sender, RoutedEventArgs e)
      {
         if (_owner is not null) return;
         _owner = Window.GetWindow(this);
         if (_owner is null) return;
         _owner.LocationChanged += CloseColorPopup;
         _owner.SizeChanged += CloseColorPopup;
      }

      /// <summary>
      /// 在视图卸载时停止观察和刷新。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void ViewUnloaded(object sender, RoutedEventArgs e)
      {
         CloseColorPopup(sender, e);
         GradeColorPopup.PlacementTarget = null;
         if (_owner is null) return;
         _owner.LocationChanged -= CloseColorPopup;
         _owner.SizeChanged -= CloseColorPopup;
         _owner = null;
      }

      /// <summary>
      /// 在颜色弹窗关闭后清理临时选择。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void GradeColorPopupClosed(object sender, EventArgs e) => CloseColorPopup(sender, e);

      /// <summary>
      /// 关闭档位颜色选择弹窗。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void CloseColorPopup(object? sender, EventArgs e)
      {
         if (DataContext is ClassificationViewModel viewModel) viewModel.CancelColorCommand.Execute(null);
      }
   }
}

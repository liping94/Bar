using System.Windows.Controls;

namespace BarChip.View.Views
{
   using System.Windows;

   /// <summary>
   /// TestConditionView.xaml 的交互逻辑
   /// </summary>
   public partial class TestConditionView : UserControl
   {
      private Window? _previewWindow;

      /// <summary>
      /// 初始化 TestConditionView 实例。
      /// </summary>
      public TestConditionView()
      {
         InitializeComponent();
      }

      private void PreviewPopupOpened(object sender, EventArgs e)
      {
         _previewWindow = Window.GetWindow(this);
         if (_previewWindow is not null)
            _previewWindow.LocationChanged += PreviewWindowMoved;
      }

      private void PreviewPopupClosed(object sender, EventArgs e)
      {
         if (_previewWindow is not null)
            _previewWindow.LocationChanged -= PreviewWindowMoved;
         _previewWindow = null;
      }

      private void PreviewWindowMoved(object? sender, EventArgs e) => RepositionPreview();

      private void PreviewViewportScrolled(object sender, ScrollChangedEventArgs e)
      {
         if (e.VerticalChange != 0)
            RepositionPreview();
      }

      private void RepositionPreview()
      {
         if (PreviewPopup is not { IsOpen: true } popup)
            return;

         // Popup 使用独立窗口，卡片的屏幕位置变化后需要重新计算浮层位置。
         var offset = popup.HorizontalOffset;
         popup.HorizontalOffset = offset + 0.01;
         popup.HorizontalOffset = offset;
      }
   }
}

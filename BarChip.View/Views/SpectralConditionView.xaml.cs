using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using BarChip.View.ViewModels;
using BarChip.View.ViewModels.Metering;

namespace BarChip.View.Views;

public partial class SpectralConditionView : UserControl
{
   public SpectralConditionView()
   {
      InitializeComponent();
      PointEditorPopup.CustomPopupPlacementCallback = PlacePointEditor;
   }

   // 优先在锚点下方显示，空间不足时尝试上方或两侧，避免表单被截断。
   private static CustomPopupPlacement[] PlacePointEditor(Size popupSize, Size targetSize, Point offset) =>
   [
      new(new Point(offset.X, targetSize.Height + offset.Y), PopupPrimaryAxis.None),
      new(new Point(offset.X, -popupSize.Height - offset.Y), PopupPrimaryAxis.None),
      new(new Point(targetSize.Width + offset.Y, 0), PopupPrimaryAxis.None),
      new(new Point(-popupSize.Width - offset.Y, 0), PopupPrimaryAxis.None)
   ];

   // Click 在按钮命令前设置原生 Popup 的锚点。
   private void SetAddEditorAnchor(object sender, RoutedEventArgs e) =>
      PointEditorPopup.SetCurrentValue(Popup.PlacementTargetProperty, AddPointButton);

   private void OpenPointOnClick(object sender, MouseButtonEventArgs e)
   {
      if (e.ChangedButton != MouseButton.Left)
         return;

      // DataGrid 在冒泡 MouseUp 中先释放鼠标，Popup 随后接管捕获，才能响应外部点击。
      for (var current = e.OriginalSource as Visual; current is not null && current != PointGrid;
           current = VisualTreeHelper.GetParent(current) as Visual)
      {
         if (current is ButtonBase)
            return;
         if (current is DataGridRow { Item: MeteringPointViewModel point })
         {
            OpenPointEditor(point);
            return;
         }
      }
   }

   private void OpenPointOnEnter(object sender, KeyEventArgs e)
   {
      if (e.Key == Key.Enter && e.OriginalSource is not ButtonBase && PointGrid.SelectedItem is MeteringPointViewModel point)
      {
         OpenPointEditor(point);
         e.Handled = true;
      }
   }

   private void OpenPointEditor(MeteringPointViewModel point)
   {
      if (DataContext is not SpectralConditionViewModel model)
         return;
      PointEditorPopup.SetCurrentValue(Popup.PlacementTargetProperty, PointGrid);
      model.OpenPointEditorCommand.Execute(point);
   }

   private void FocusEditor(object sender, EventArgs e)
   {
      PointEditorContent.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
   }

   private void ConfirmNewPoint(object sender, RoutedEventArgs e)
   {
      if (DataContext is not SpectralConditionViewModel model || HasInvalidInput(PointEditorContent))
         return;
      model.ConfirmAddPointCommand.Execute(null);
      if (PointGrid.SelectedItem is { } point)
         PointGrid.ScrollIntoView(point);
   }

   private static bool HasInvalidInput(DependencyObject element)
   {
      if (element is TextBox { Name: "FixedIndexInput" } index)
         index.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
      if (System.Windows.Controls.Validation.GetHasError(element))
         return true;
      for (var childIndex = 0; childIndex < VisualTreeHelper.GetChildrenCount(element); childIndex++)
         if (HasInvalidInput(VisualTreeHelper.GetChild(element, childIndex)))
            return true;
      return false;
   }

   private void CommitEditorIndex(object sender, KeyEventArgs e)
   {
      if (e.Key != Key.Enter || e.OriginalSource is not TextBox { Name: "FixedIndexInput" } index)
         return;
      index.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
      e.Handled = true;
   }
}

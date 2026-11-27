using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace BarChip.View.Uc;

/// <summary>将只读表格的行激活转交给编辑命令，并在弹窗打开时聚焦表单。</summary>
public static class RowEditorInteraction
{
   public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
      "Command", typeof(ICommand), typeof(RowEditorInteraction), new PropertyMetadata(null, OnCommandChanged));

   public static ICommand? GetCommand(DependencyObject element) => (ICommand?)element.GetValue(CommandProperty);
   public static void SetCommand(DependencyObject element, ICommand? value) => element.SetValue(CommandProperty, value);

   public static readonly DependencyProperty FocusOnOpenProperty = DependencyProperty.RegisterAttached(
      "FocusOnOpen", typeof(bool), typeof(RowEditorInteraction), new PropertyMetadata(false, OnFocusOnOpenChanged));

   public static bool GetFocusOnOpen(DependencyObject element) => (bool)element.GetValue(FocusOnOpenProperty);
   public static void SetFocusOnOpen(DependencyObject element, bool value) => element.SetValue(FocusOnOpenProperty, value);

   private static void OnCommandChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
   {
      if (element is not DataGrid grid) return;
      if (e.OldValue is not null)
      {
         grid.MouseUp -= OnMouseUp;
         grid.PreviewKeyDown -= OnKeyDown;
      }
      if (e.NewValue is not null)
      {
         grid.MouseUp += OnMouseUp;
         grid.PreviewKeyDown += OnKeyDown;
      }
   }

   private static void OnMouseUp(object sender, MouseButtonEventArgs e)
   {
      // 等 DataGrid 释放鼠标捕获后再打开 Popup，外部点击才能正常关闭弹窗。
      if (e.ChangedButton == MouseButton.Left && sender is DataGrid grid && FindRow(grid, e.OriginalSource) is { } row)
         Activate(grid, row.Item);
   }

   private static void OnKeyDown(object sender, KeyEventArgs e)
   {
      if (e.Key != Key.Enter || sender is not DataGrid grid) return;
      var item = ReferenceEquals(e.OriginalSource, grid) ? grid.SelectedItem : FindRow(grid, e.OriginalSource)?.Item;
      if (item is not null && Activate(grid, item)) e.Handled = true;
   }

   private static DataGridRow? FindRow(DataGrid grid, object source)
   {
      var current = source as DependencyObject;
      while (current is not null && current != grid)
      {
         if (current is ButtonBase) return null;
         if (current is DataGridRow row) return row;
         current = current switch
         {
            Visual visual => VisualTreeHelper.GetParent(visual),
            ContentElement content => ContentOperations.GetParent(content) ?? (content as FrameworkContentElement)?.Parent,
            _ => null
         };
      }
      return null;
   }

   private static bool Activate(DataGrid grid, object item)
   {
      if (GetCommand(grid) is not { } command || !command.CanExecute(item)) return false;
      command.Execute(item);
      return true;
   }

   private static void OnFocusOnOpenChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
   {
      if (element is not Popup popup) return;
      if (e.NewValue is true) popup.Opened += FocusOnOpen;
      else popup.Opened -= FocusOnOpen;
   }

   private static void FocusOnOpen(object? sender, EventArgs e)
   {
      if (sender is Popup { Child: { } content })
         content.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
   }
}

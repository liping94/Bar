using System;
using System.ComponentModel;
using BarChip.View.ViewModels;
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
   /// CurvilinearView.xaml 的交互逻辑
   /// </summary>
   public partial class CurvilinearView : UserControl
   {
      /// <summary>
      /// 初始化 CurvilinearView 实例。
      /// </summary>
      public CurvilinearView()
      {
         InitializeComponent();
         SizeChanged += (_, _) => UpdateDrawerLayout();
         Loaded += (_, _) => UpdateDrawerLayout();
         DataContextChanged += (_, e) =>
         {
            if (e.OldValue is INotifyPropertyChanged old) PropertyChangedEventManager.RemoveHandler(old, OnEditorChanged, "");
            if (e.NewValue is INotifyPropertyChanged current) PropertyChangedEventManager.AddHandler(current, OnEditorChanged, "");
            UpdateDrawerLayout();
         };
      }
      /// <summary>
      /// 在编辑器变化后更新关联状态。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
      {
         if (e.PropertyName is nameof(CurvilinearViewModel.IsInspectorOpen) or nameof(CurvilinearViewModel.IsActionPickerOpen)
             or nameof(CurvilinearViewModel.IsTypeDialogOpen)
             or nameof(CurvilinearViewModel.IsDeleteAxisOpen) or nameof(CurvilinearViewModel.IsDiscardOpen) or nameof(CurvilinearViewModel.IsHelpOpen))
            UpdateDrawerLayout();
      }
      /// <summary>
      /// 根据编辑区域尺寸安排属性抽屉的位置。
      /// </summary>
      private void UpdateDrawerLayout()
      {
         if (EditorViewport is null || DataContext is not CurvilinearViewModel page) return;
         var docked = ActualWidth >= 1200;
         var modal = page.IsActionPickerOpen || page.IsTypeDialogOpen
            || page.IsDeleteAxisOpen || page.IsDiscardOpen || page.IsHelpOpen;
         EditorViewport.Margin = new Thickness(0, 0, docked && page.IsInspectorOpen ? 352 : 0, 0);
         DrawerScrim.Visibility = page.IsInspectorOpen && !docked ? Visibility.Visible : Visibility.Collapsed;
         EditorViewport.IsEnabled = !modal && (!page.IsInspectorOpen || docked);
         ToolbarViewport.IsEnabled = EditorViewport.IsEnabled;
         InspectorDrawer.IsEnabled = !modal;
         InspectorDrawer.Width = Math.Min(340, Math.Max(260, ActualWidth - 16));
      }
   }
}

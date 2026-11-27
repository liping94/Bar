using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using BarChip.View.Enums;
using BarChip.View.ViewModels.Operation;

namespace BarChip.View.Uc;

/// <summary>
/// 把鼠标命中、框选和修饰键转换为命令参数，选择规则由 ViewModel 处理。
/// </summary>
public static class MagazineSelectionBehavior
{
   public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached("Command", typeof(ICommand),
      typeof(MagazineSelectionBehavior), new PropertyMetadata(null, Changed));
   public static readonly DependencyProperty IsRangeSelectionEnabledProperty = DependencyProperty.RegisterAttached(
      "IsRangeSelectionEnabled", typeof(bool), typeof(MagazineSelectionBehavior), new PropertyMetadata(false, RangeSelectionChanged));
   private static readonly DependencyProperty GestureProperty = DependencyProperty.RegisterAttached("Gesture", typeof(Gesture), typeof(MagazineSelectionBehavior));
   private static readonly DependencyProperty AnchorSlotProperty = DependencyProperty.RegisterAttached(
      "AnchorSlot", typeof(int), typeof(MagazineSelectionBehavior), new PropertyMetadata(0));
   /// <summary>
   /// 获取执行命令。
   /// </summary>
   /// <param name="d">目标依赖对象。</param>
   /// <returns>控件绑定的选择命令。</returns>
   public static ICommand? GetCommand(DependencyObject d) => (ICommand?)d.GetValue(CommandProperty);
   /// <summary>
   /// 设置执行命令。
   /// </summary>
   /// <param name="d">目标依赖对象。</param>
   /// <param name="value">待处理的值。</param>
   public static void SetCommand(DependencyObject d, ICommand value) => d.SetValue(CommandProperty, value);
   public static bool GetIsRangeSelectionEnabled(DependencyObject d) => (bool)d.GetValue(IsRangeSelectionEnabledProperty);
   public static void SetIsRangeSelectionEnabled(DependencyObject d, bool value) => d.SetValue(IsRangeSelectionEnabledProperty, value);

   private static void RangeSelectionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
   {
      if (d is not FrameworkElement element || e.NewValue is not false) return;
      // 离开框选模式时立即撤下装饰层并释放捕获，不能保留上一段拖选手势。
      Clear(element);
      element.SetValue(AnchorSlotProperty, 0);
   }
   /// <summary>
   /// 在配置变化后同步关联状态。
   /// </summary>
   /// <param name="d">目标依赖对象。</param>
   /// <param name="e">事件参数。</param>
   private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
   {
      if (d is not FrameworkElement element) return;
      if (e.OldValue is not null) { element.PreviewMouseLeftButtonDown -= Down; element.PreviewMouseMove -= Move; element.PreviewMouseLeftButtonUp -= Up; element.LostMouseCapture -= Lost; element.PreviewKeyDown -= Key; }
      if (e.NewValue is not null) { element.PreviewMouseLeftButtonDown += Down; element.PreviewMouseMove += Move; element.PreviewMouseLeftButtonUp += Up; element.LostMouseCapture += Lost; element.PreviewKeyDown += Key; }
   }
   /// <summary>
   /// 初始化 Gesture 实例。
   /// </summary>
   /// <param name="owner">所属对象。</param>
   /// <param name="start">起始值。</param>
   private sealed class Gesture(FrameworkElement owner, Point start)
   {
      /// <summary>
      /// 起始值。
      /// </summary>
      public Point Start { get; } = start;
      public bool Dragging;
      /// <summary>
      /// 用于绘制选择反馈的装饰层。
      /// </summary>
      public SelectionAdorner Adorner { get; } = new(owner);
   }
   private sealed class SelectionAdorner : Adorner
   {
      private static readonly DependencyProperty FillProperty = DependencyProperty.Register("Fill", typeof(Brush),
         typeof(SelectionAdorner), new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));
      private static readonly DependencyProperty OutlineProperty = DependencyProperty.Register("Outline", typeof(Brush),
         typeof(SelectionAdorner), new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

      /// <summary>
      /// 初始化 SelectionAdorner 实例。
      /// </summary>
      /// <param name="owner">所属对象。</param>
      public SelectionAdorner(UIElement owner) : base(owner)
      {
         SetResourceReference(FillProperty, "SelectionSurfaceBrush");
         SetResourceReference(OutlineProperty, "AccentTextBrush");
      }

      public Rect Rectangle;
      /// <summary>
      /// 绘制当前控件内容。
      /// </summary>
      /// <param name="dc">绘图上下文。</param>
      protected override void OnRender(DrawingContext dc)
      {
         dc.PushOpacity(.55);
         dc.DrawRectangle((Brush)GetValue(FillProperty), null, Rectangle);
         dc.Pop();
         dc.DrawRectangle(null, new Pen((Brush)GetValue(OutlineProperty), 1), Rectangle);
      }
   }
   /// <summary>
   /// 枚举可参与选择的料盒槽位。
   /// </summary>
   /// <param name="root">遍历或存储使用的根对象。</param>
   /// <returns>参与槽位选择的界面元素集合。</returns>
   private static IEnumerable<FrameworkElement> Slots(DependencyObject root)
   {
      for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
      {
         var child = VisualTreeHelper.GetChild(root, i);
         if (child is FrameworkElement { Tag: "Slot" } item) yield return item;
         else foreach (var slot in Slots(child)) yield return slot;
      }
   }
   /// <summary>
   /// 开始记录料盒槽位选择手势。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private static void Down(object sender, MouseButtonEventArgs e)
   {
      var owner = (FrameworkElement)sender;
      if (!GetIsRangeSelectionEnabled(owner))
      {
         var point = e.GetPosition(owner);
         owner.Focus();
         ApplyGesture(owner, point, point, false, ModifierKeys.None);
         e.Handled = true;
         return;
      }
      var gesture = new Gesture(owner, e.GetPosition(owner));
      owner.SetValue(GestureProperty, gesture); owner.Focus(); owner.CaptureMouse(); e.Handled = true;
   }
   /// <summary>
   /// 更新料盒拖选范围。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private static void Move(object sender, MouseEventArgs e)
   {
      var owner = (FrameworkElement)sender;
      if (owner.GetValue(GestureProperty) is not Gesture gesture) return;
      var point = e.GetPosition(owner);
      if (!gesture.Dragging && (point - gesture.Start).Length < 5) return;
      if (!gesture.Dragging) { gesture.Dragging = true; AdornerLayer.GetAdornerLayer(owner)?.Add(gesture.Adorner); }
      gesture.Adorner.Rectangle = new Rect(gesture.Start, point); gesture.Adorner.InvalidateVisual(); e.Handled = true;
   }
   /// <summary>
   /// 提交料盒槽位选择并结束手势。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private static void Up(object sender, MouseButtonEventArgs e)
   {
      var owner = (FrameworkElement)sender;
      if (owner.GetValue(GestureProperty) is not Gesture gesture) return;
      ApplyGesture(owner, gesture.Start, e.GetPosition(owner), gesture.Dragging, Keyboard.Modifiers);
      Clear(owner); e.Handled = true;
   }
   /// <summary>
   /// 将鼠标拖动范围应用为料盒槽位选择。
   /// </summary>
   /// <param name="owner">所属对象。</param>
   /// <param name="start">起始值。</param>
   /// <param name="point">测量点。</param>
   /// <param name="dragging">是否正在拖动。</param>
   /// <param name="modifiers">当前按下的修饰键。</param>
   internal static void ApplyGesture(FrameworkElement owner, Point start, Point point, bool dragging, ModifierKeys modifiers)
   {
      var allowSelection = GetIsRangeSelectionEnabled(owner);
      dragging &= allowSelection;
      var rectangle = new Rect(start, point);
      var hits = Slots(owner).Where(item =>
      {
         var bounds = new Rect(item.TranslatePoint(new Point(), owner), item.RenderSize);
         return dragging ? bounds.IntersectsWith(rectangle) : bounds.Contains(point);
      }).Select(item => (OperationBarViewModel)item.DataContext).Distinct().ToArray();
      var focusBar = hits.FirstOrDefault();
      // Alt 单击仅查看 Chip；Shift 按槽号连续选择，框选仍支持替换、追加和移除。
      var mode = !allowSelection ? MagazineSelectionMode.Browse
         : modifiers.HasFlag(ModifierKeys.Alt) ? dragging ? MagazineSelectionMode.Remove : MagazineSelectionMode.Browse
         : modifiers.HasFlag(ModifierKeys.Control) ? MagazineSelectionMode.Add
         : dragging ? MagazineSelectionMode.Replace : MagazineSelectionMode.Toggle;
      if (!dragging && hits.Length == 1)
      {
         var slotNumber = hits[0].SlotNumber;
         var anchor = (int)owner.GetValue(AnchorSlotProperty);
         if (mode != MagazineSelectionMode.Browse && modifiers.HasFlag(ModifierKeys.Shift) && anchor > 0)
         {
            hits = Slots(owner).Select(item => (OperationBarViewModel)item.DataContext)
               .Where(bar => bar.SlotNumber >= Math.Min(anchor, slotNumber) && bar.SlotNumber <= Math.Max(anchor, slotNumber))
               .Distinct().ToArray();
            mode = MagazineSelectionMode.Add;
         }
         else owner.SetValue(AnchorSlotProperty, slotNumber);
      }
      var parameter = new MagazineSelection(hits, mode) { FocusBar = focusBar };
      if (GetCommand(owner) is { } command && command.CanExecute(parameter)) command.Execute(parameter);
   }
   /// <summary>
   /// 处理料盒槽位选择的键盘操作。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private static void Key(object sender, KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.Escape) { Clear((FrameworkElement)sender); e.Handled = true; } }
   /// <summary>
   /// 在鼠标捕获丢失后清理选择手势。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private static void Lost(object sender, MouseEventArgs e) => Clear((FrameworkElement)sender);
   /// <summary>
   /// 清除当前内容和选择状态。
   /// </summary>
   /// <param name="owner">所属对象。</param>
   private static void Clear(FrameworkElement owner)
   {
      if (owner.GetValue(GestureProperty) is Gesture g) AdornerLayer.GetAdornerLayer(owner)?.Remove(g.Adorner);
      owner.ClearValue(GestureProperty); if (owner.IsMouseCaptured) owner.ReleaseMouseCapture();
   }
}

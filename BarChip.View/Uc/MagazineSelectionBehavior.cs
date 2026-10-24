using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using BarChip.View.ViewModels;

namespace BarChip.View.Uc;

/// <summary>把鼠标命中、框选和修饰键转换为命令参数，选择规则由 ViewModel 处理。</summary>
public static class MagazineSelectionBehavior
{
   public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached("Command", typeof(ICommand),
      typeof(MagazineSelectionBehavior), new PropertyMetadata(null, Changed));
   private static readonly DependencyProperty GestureProperty = DependencyProperty.RegisterAttached("Gesture", typeof(Gesture), typeof(MagazineSelectionBehavior));
   public static ICommand? GetCommand(DependencyObject d) => (ICommand?)d.GetValue(CommandProperty);
   public static void SetCommand(DependencyObject d, ICommand value) => d.SetValue(CommandProperty, value);
   private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
   {
      if (d is not FrameworkElement element) return;
      if (e.OldValue is not null) { element.PreviewMouseLeftButtonDown -= Down; element.PreviewMouseMove -= Move; element.PreviewMouseLeftButtonUp -= Up; element.LostMouseCapture -= Lost; element.PreviewKeyDown -= Key; }
      if (e.NewValue is not null) { element.PreviewMouseLeftButtonDown += Down; element.PreviewMouseMove += Move; element.PreviewMouseLeftButtonUp += Up; element.LostMouseCapture += Lost; element.PreviewKeyDown += Key; }
   }
   private sealed class Gesture(FrameworkElement owner, Point start)
   {
      public Point Start { get; } = start;
      public bool Dragging;
      public SelectionAdorner Adorner { get; } = new(owner);
   }
   private sealed class SelectionAdorner : Adorner
   {
      private static readonly DependencyProperty FillProperty = DependencyProperty.Register("Fill", typeof(Brush),
         typeof(SelectionAdorner), new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));
      private static readonly DependencyProperty OutlineProperty = DependencyProperty.Register("Outline", typeof(Brush),
         typeof(SelectionAdorner), new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

      public SelectionAdorner(UIElement owner) : base(owner)
      {
         SetResourceReference(FillProperty, "SelectionSurfaceBrush");
         SetResourceReference(OutlineProperty, "AccentTextBrush");
      }

      public Rect Rectangle;
      protected override void OnRender(DrawingContext dc)
      {
         dc.PushOpacity(.55);
         dc.DrawRectangle((Brush)GetValue(FillProperty), null, Rectangle);
         dc.Pop();
         dc.DrawRectangle(null, new Pen((Brush)GetValue(OutlineProperty), 1), Rectangle);
      }
   }
   private static IEnumerable<FrameworkElement> Slots(DependencyObject root)
   {
      for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
      {
         var child = VisualTreeHelper.GetChild(root, i);
         if (child is FrameworkElement { Tag: "Slot" } item) yield return item;
         else foreach (var slot in Slots(child)) yield return slot;
      }
   }
   private static void Down(object sender, MouseButtonEventArgs e)
   {
      var owner = (FrameworkElement)sender; var gesture = new Gesture(owner, e.GetPosition(owner));
      owner.SetValue(GestureProperty, gesture); owner.Focus(); owner.CaptureMouse(); e.Handled = true;
   }
   private static void Move(object sender, MouseEventArgs e)
   {
      var owner = (FrameworkElement)sender;
      if (owner.GetValue(GestureProperty) is not Gesture gesture) return;
      var point = e.GetPosition(owner);
      if (!gesture.Dragging && (point - gesture.Start).Length < 5) return;
      if (!gesture.Dragging) { gesture.Dragging = true; AdornerLayer.GetAdornerLayer(owner)?.Add(gesture.Adorner); }
      gesture.Adorner.Rectangle = new Rect(gesture.Start, point); gesture.Adorner.InvalidateVisual(); e.Handled = true;
   }
   private static void Up(object sender, MouseButtonEventArgs e)
   {
      var owner = (FrameworkElement)sender;
      if (owner.GetValue(GestureProperty) is not Gesture gesture) return;
      ApplyGesture(owner, gesture.Start, e.GetPosition(owner), gesture.Dragging, Keyboard.Modifiers);
      Clear(owner); e.Handled = true;
   }
   internal static void ApplyGesture(FrameworkElement owner, Point start, Point point, bool dragging, ModifierKeys modifiers)
   {
      var rectangle = new Rect(start, point);
      var hits = Slots(owner).Where(item =>
      {
         var bounds = new Rect(item.TranslatePoint(new Point(), owner), item.RenderSize);
         return dragging ? bounds.IntersectsWith(rectangle) : bounds.Contains(point);
      }).Select(item => (OperationBarViewModel)item.DataContext).Distinct().ToArray();
      var mode = modifiers.HasFlag(ModifierKeys.Alt) ? MagazineSelectionMode.Remove
         : modifiers.HasFlag(ModifierKeys.Control) ? MagazineSelectionMode.Add
         : dragging ? MagazineSelectionMode.Replace : MagazineSelectionMode.Toggle;
      var parameter = new MagazineSelection(hits, mode);
      if (GetCommand(owner) is { } command && command.CanExecute(parameter)) command.Execute(parameter);
   }
   private static void Key(object sender, KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.Escape) { Clear((FrameworkElement)sender); e.Handled = true; } }
   private static void Lost(object sender, MouseEventArgs e) => Clear((FrameworkElement)sender);
   private static void Clear(FrameworkElement owner)
   {
      if (owner.GetValue(GestureProperty) is Gesture g) AdornerLayer.GetAdornerLayer(owner)?.Remove(g.Adorner);
      owner.ClearValue(GestureProperty); if (owner.IsMouseCaptured) owner.ReleaseMouseCapture();
   }
}

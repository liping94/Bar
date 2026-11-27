using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;

namespace BarChip.PermissionControl;

/// <summary>
/// 将权限与现有可见性绑定合并，并在页签失去权限时调整选择。
/// </summary>
public static class PermissionGate
{
   public static readonly DependencyProperty CodeProperty = DependencyProperty.RegisterAttached("Code", typeof(string), typeof(PermissionGate), new PropertyMetadata(null, Attach));
   /// <summary>
   /// 获取权限模块编码。
   /// </summary>
   /// <param name="o">目标依赖对象。</param>
   /// <returns>权限模块编码。</returns>
   public static string? GetCode(DependencyObject o) => (string?)o.GetValue(CodeProperty);
   /// <summary>
   /// 设置权限模块编码。
   /// </summary>
   /// <param name="o">目标依赖对象。</param>
   /// <param name="value">待处理的值。</param>
   public static void SetCode(DependencyObject o, string? value) => o.SetValue(CodeProperty, value);
   private static readonly DependencyProperty AllowedProperty = DependencyProperty.RegisterAttached("Allowed", typeof(bool), typeof(PermissionGate), new PropertyMetadata(false));
   /// <summary>
   /// 为控件安装权限可见性和可用性控制。
   /// </summary>
   /// <param name="d">目标依赖对象。</param>
   /// <param name="e">事件参数。</param>
   private static void Attach(DependencyObject d, DependencyPropertyChangedEventArgs e)
   {
      if (d is not FrameworkElement element || e.NewValue is not string) return;
      // 设计器没有登录会话，不能按运行时权限把页面整体隐藏。
      if (DesignerProperties.GetIsInDesignMode(element)) return;
      if (e.OldValue is null)
      {
         element.Loaded += Loaded;
         element.Unloaded += Unloaded;
      }
      if (element.IsLoaded) Install(element);
      Update(element);
   }
   private static readonly DependencyProperty InstalledProperty = DependencyProperty.RegisterAttached("Installed", typeof(bool), typeof(PermissionGate), new PropertyMetadata(false));
   /// <summary>
   /// 安装权限会话的控件监听器。
   /// </summary>
   /// <param name="element">目标界面元素。</param>
   private static void Install(FrameworkElement element)
   {
      if (!(bool)element.GetValue(InstalledProperty))
      {
         // A style trigger preserves the view's own enabled/visibility conditions. An explicit
         // visibility binding has higher precedence, so combine that binding with the gate.
         var style = new Style(element.GetType(), element.Style ?? element.TryFindResource(element.GetType()) as Style);
         var denied = new Trigger { Property = AllowedProperty, Value = false };
         denied.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed));
         denied.Setters.Add(new Setter(UIElement.IsEnabledProperty, false));
         style.Triggers.Add(denied); element.Style = style;
         if (BindingOperations.GetBinding(element, UIElement.VisibilityProperty) is { } original)
         {
            var combined = new MultiBinding { Converter = new GateVisibilityConverter() };
            combined.Bindings.Add(original);
            combined.Bindings.Add(new Binding { Source = element, Path = new PropertyPath(AllowedProperty) });
            BindingOperations.SetBinding(element, UIElement.VisibilityProperty, combined);
         }
         element.SetValue(InstalledProperty, true);
      }
   }
   /// <summary>
   /// 在页面加载后初始化内容和导航。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private static void Loaded(object sender, RoutedEventArgs e)
   {
      var element = (FrameworkElement)sender;
      // 控件加入设计器后才可能继承设计模式标记，加载时再次检查。
      if (DesignerProperties.GetIsInDesignMode(element)) return;
      Install(element);
      // Each element has an independent weak subscription; the instance handler is retained by it.
      if (element.GetValue(SubscriptionProperty) is not Subscription)
      {
         var subscription = new Subscription(element); element.SetValue(SubscriptionProperty, subscription);
      }
      Update(element);
   }
   private static readonly DependencyProperty SubscriptionProperty = DependencyProperty.RegisterAttached("Subscription", typeof(Subscription), typeof(PermissionGate));
   /// <summary>
   /// 在页面卸载时清理订阅和临时状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private static void Unloaded(object sender, RoutedEventArgs e)
   {
      var element = (FrameworkElement)sender;
      if (element.GetValue(SubscriptionProperty) is Subscription subscription) subscription.Dispose();
      element.ClearValue(SubscriptionProperty);
   }
   private sealed class Subscription : IDisposable
   {
      private readonly FrameworkElement _element;
      /// <summary>
      /// 初始化 Subscription 实例。
      /// </summary>
      /// <param name="element">目标界面元素。</param>
      public Subscription(FrameworkElement element) { _element = element; WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), Changed); }
      /// <summary>
      /// 在配置变化后同步关联状态。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void Changed(object? sender, EventArgs e) => Update(_element);
      /// <summary>
      /// 释放当前实例使用的资源。
      /// </summary>
      public void Dispose() => WeakEventManager<PermissionSession, EventArgs>.RemoveHandler(PermissionSession.Current, nameof(PermissionSession.Changed), Changed);
   }
   /// <summary>
   /// 更新当前对象的显示或运行状态。
   /// </summary>
   /// <param name="element">目标界面元素。</param>
   private static void Update(FrameworkElement element)
   {
      element.SetValue(AllowedProperty, PermissionSession.Current.CanAccess(GetCode(element)));
      if (element is TabItem item)
         element.Dispatcher.BeginInvoke(() =>
         {
            if (ItemsControl.ItemsControlFromItemContainer(item) is not TabControl tabs) return;
            if (tabs.SelectedItem is TabItem selected && selected.Visibility == Visibility.Visible && selected.IsEnabled) return;
            tabs.SetCurrentValue(TabControl.SelectedItemProperty, tabs.Items.OfType<TabItem>().FirstOrDefault(t => t.Visibility == Visibility.Visible && t.IsEnabled));
         }, DispatcherPriority.DataBind);
   }
   private sealed class GateVisibilityConverter : IMultiValueConverter
   {
      /// <summary>
      /// 将绑定值转换为目标控件所需的值。
      /// </summary>
      /// <param name="values">值集合。</param>
      /// <param name="type">类型。</param>
      /// <param name="parameter">转换或调用参数。</param>
      /// <param name="culture">区域格式设置。</param>
      /// <returns>根据当前权限计算的控件可见性。</returns>
      public object Convert(object[] values, Type type, object parameter, CultureInfo culture) => values.Length == 2 && values[1] is true && values[0] is Visibility visibility ? visibility : Visibility.Collapsed;
      /// <summary>
      /// 处理目标值到绑定源的反向转换。
      /// </summary>
      /// <param name="value">待处理的值。</param>
      /// <param name="types">类型集合。</param>
      /// <param name="parameter">转换或调用参数。</param>
      /// <param name="culture">区域格式设置。</param>
      /// <returns>反向绑定使用的值或不更新源的标记；不支持的转换由实现拒绝。</returns>
      public object[] ConvertBack(object value, Type[] types, object parameter, CultureInfo culture) => throw new NotSupportedException();
   }
}

public sealed class SelectedViewConverter : IValueConverter
{
   /// <summary>
   /// 将绑定值转换为目标控件所需的值。
   /// </summary>
   /// <param name="value">待处理的值。</param>
   /// <param name="targetType">目标类型。</param>
   /// <param name="parameter">转换或调用参数。</param>
   /// <param name="culture">区域格式设置。</param>
   /// <returns>当前页面与目标页面的匹配状态。</returns>
   public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Equals(value, parameter);
   /// <summary>
   /// 处理目标值到绑定源的反向转换。
   /// </summary>
   /// <param name="value">待处理的值。</param>
   /// <param name="targetType">目标类型。</param>
   /// <param name="parameter">转换或调用参数。</param>
   /// <param name="culture">区域格式设置。</param>
   /// <returns>反向绑定使用的值或不更新源的标记；不支持的转换由实现拒绝。</returns>
   public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

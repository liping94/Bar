using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace BarChip.View.Uc;

/// <summary>提交表单前同步文本绑定并阻止包含校验错误的提交。</summary>
public static class DialogFormCommand
{
   public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
      "Command", typeof(ICommand), typeof(DialogFormCommand), new PropertyMetadata(null, OnCommandChanged));

   public static ICommand? GetCommand(DependencyObject element) => (ICommand?)element.GetValue(CommandProperty);
   public static void SetCommand(DependencyObject element, ICommand? value) => element.SetValue(CommandProperty, value);

   public static readonly DependencyProperty IsValidationRootProperty = DependencyProperty.RegisterAttached(
      "IsValidationRoot", typeof(bool), typeof(DialogFormCommand), new PropertyMetadata(false));

   public static bool GetIsValidationRoot(DependencyObject element) => (bool)element.GetValue(IsValidationRootProperty);
   public static void SetIsValidationRoot(DependencyObject element, bool value) => element.SetValue(IsValidationRootProperty, value);

   private static void OnCommandChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
   {
      if (element is not ButtonBase button)
         return;

      button.Click -= OnButtonClick;
      if (e.NewValue is ICommand)
         button.Click += OnButtonClick;
   }

   private static void OnButtonClick(object sender, RoutedEventArgs e)
   {
      if (sender is not ButtonBase button || GetCommand(button) is not { } command)
         return;

      if (FindValidationRoot(button) is { } root)
      {
         UpdateTextBindings(root);
         if (HasValidationErrors(root))
         {
            e.Handled = true;
            return;
         }
      }

      if (command.CanExecute(null))
         command.Execute(null);
      e.Handled = true;
   }

   private static DependencyObject? FindValidationRoot(DependencyObject element)
   {
      for (DependencyObject? current = element; current is not null; current = GetParent(current))
         if (GetIsValidationRoot(current))
            return current;
      return null;
   }

   private static void UpdateTextBindings(DependencyObject element)
   {
      if (element is TextBox textBox)
         textBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();

      foreach (var child in GetChildren(element))
         UpdateTextBindings(child);
   }

   private static bool HasValidationErrors(DependencyObject element)
   {
      if (System.Windows.Controls.Validation.GetHasError(element))
         return true;
      return GetChildren(element).Any(HasValidationErrors);
   }

   private static IEnumerable<DependencyObject> GetChildren(DependencyObject element)
   {
      if (element is Visual or Visual3D)
      {
         for (var index = 0; index < VisualTreeHelper.GetChildrenCount(element); index++)
            yield return VisualTreeHelper.GetChild(element, index);
         yield break;
      }

      foreach (var child in LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>())
         yield return child;
   }

   private static DependencyObject? GetParent(DependencyObject element) => element switch
   {
      Visual or Visual3D => VisualTreeHelper.GetParent(element),
      FrameworkContentElement content => content.Parent,
      ContentElement content => ContentOperations.GetParent(content),
      _ => LogicalTreeHelper.GetParent(element)
   };
}

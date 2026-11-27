using System.Windows;
using System.Globalization;
using System.Windows.Controls;
using System.Windows.Data;
using BarChip.View.ViewModels.Operation;

namespace BarChip.View.Uc;

/// <summary>将实际结果字段追加为只读表格列；固定身份列仍由页面 XAML 定义。</summary>
public static class OperationResultColumns
{
   private static readonly IValueConverter HeaderConverter = new ResultHeaderConverter();
   public static readonly DependencyProperty ItemsProperty = DependencyProperty.RegisterAttached(
      "Items", typeof(IReadOnlyList<OperationResultColumn>), typeof(OperationResultColumns),
      new PropertyMetadata(null, Changed));

   private static readonly DependencyProperty GeneratedColumnsProperty = DependencyProperty.RegisterAttached(
      "GeneratedColumns", typeof(IReadOnlyList<DataGridColumn>), typeof(OperationResultColumns));

   public static IReadOnlyList<OperationResultColumn>? GetItems(DependencyObject target)
      => (IReadOnlyList<OperationResultColumn>?)target.GetValue(ItemsProperty);

   public static void SetItems(DependencyObject target, IReadOnlyList<OperationResultColumn>? value)
      => target.SetValue(ItemsProperty, value);

   private static void Changed(DependencyObject target, DependencyPropertyChangedEventArgs args)
   {
      if (target is not DataGrid grid) return;
      if (grid.GetValue(GeneratedColumnsProperty) is IReadOnlyList<DataGridColumn> previous)
         foreach (var column in previous) grid.Columns.Remove(column);

      var columns = new List<DataGridColumn>();
      foreach (var definition in GetItems(grid) ?? [])
      {
         var column = new DataGridTextColumn
         {
            Binding = new Binding($"[{definition.Key}]") { Mode = BindingMode.OneWay },
            IsReadOnly = true,
            Width = new DataGridLength(1, DataGridLengthUnitType.SizeToHeader),
            MinWidth = 125,
            CanUserSort = false
         };
         // 只翻译固定指标元数据，点位名称保持用户输入；切换语言时无需重建结果行。
         BindingOperations.SetBinding(column, DataGridColumn.HeaderProperty,
            new Binding(nameof(Language.LangService.CurrentLanguage))
            {
               Source = Language.LangService.Instance,
               Converter = HeaderConverter,
               ConverterParameter = definition
            });
         columns.Add(column);
         grid.Columns.Add(column);
      }
      grid.SetValue(GeneratedColumnsProperty, columns);
   }

   private sealed class ResultHeaderConverter : IValueConverter
   {
      public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
         => ((OperationResultColumn)parameter).Header;
      public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
         => Binding.DoNothing;
   }
}

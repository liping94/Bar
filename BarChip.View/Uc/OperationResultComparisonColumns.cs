using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using BarChip.View.ViewModels.Operation;

namespace BarChip.View.Uc;

/// <summary>将对比 ViewModel 提供的动态列追加到固定身份列之后。</summary>
public static class OperationResultComparisonColumns
{
   public static readonly DependencyProperty ItemsProperty = DependencyProperty.RegisterAttached(
      "Items", typeof(IReadOnlyList<OperationResultComparisonColumn>), typeof(OperationResultComparisonColumns),
      new PropertyMetadata(null, Changed));

   public static IReadOnlyList<OperationResultComparisonColumn>? GetItems(DependencyObject target) =>
      (IReadOnlyList<OperationResultComparisonColumn>?)target.GetValue(ItemsProperty);

   public static void SetItems(DependencyObject target, IReadOnlyList<OperationResultComparisonColumn>? value) =>
      target.SetValue(ItemsProperty, value);

   private static void Changed(DependencyObject target, DependencyPropertyChangedEventArgs args)
   {
      if (target is not DataGrid grid) return;
      foreach (var column in grid.Columns.OfType<ComparisonColumn>().ToArray()) grid.Columns.Remove(column);
      if (GetItems(grid) is not { Count: > 0 } columns) return;
      var template = (DataTemplate)grid.FindResource("OperationComparisonCell");
      foreach (var definition in columns)
      {
         var column = new ComparisonColumn(definition, template)
         {
            MinWidth = 105,
            Width = definition.Width > 0 ? new DataGridLength(definition.Width) : DataGridLength.SizeToHeader,
            IsReadOnly = true
         };
         BindingOperations.SetBinding(column, DataGridColumn.HeaderProperty, new Binding(nameof(definition.Header))
         {
            Source = definition,
            Mode = BindingMode.OneWay
         });
         grid.Columns.Add(column);
      }
   }

   private sealed class ComparisonColumn(OperationResultComparisonColumn definition, DataTemplate template) : DataGridColumn
   {
      private readonly IValueConverter _converter = new ComparisonCellConverter(definition.Key);

      protected override FrameworkElement GenerateElement(DataGridCell cell, object dataItem)
      {
         var presenter = new ContentPresenter { ContentTemplate = template };
         presenter.SetBinding(ContentPresenter.ContentProperty, new Binding { Mode = BindingMode.OneWay, Converter = _converter });
         return presenter;
      }

      protected override FrameworkElement GenerateEditingElement(DataGridCell cell, object dataItem) => GenerateElement(cell, dataItem);
   }

   private sealed class ComparisonCellConverter((Guid?, string) key) : IValueConverter
   {
      public object? Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
         (value as OperationResultComparisonRow)?.Cells.GetValueOrDefault(key);

      public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
   }
}

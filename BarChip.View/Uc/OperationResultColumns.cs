using System.Windows;
using System.Globalization;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using BarChip.View.Models.Operation;
using BarChip.View.Services.Operation;
using BarChip.View.ViewModels.Operation;

namespace BarChip.View.Uc;

/// <summary>将 ViewModel 统一提供的列定义应用到 DataGrid，复用已有的判定及分档模板。</summary>
public static class OperationResultColumns
{
   private static readonly IValueConverter HeaderConverter = new ResultHeaderConverter();
   public static readonly DependencyProperty ItemsProperty = DependencyProperty.RegisterAttached(
      "Items", typeof(IReadOnlyList<OperationResultDisplayColumn>), typeof(OperationResultColumns),
      new PropertyMetadata(null, Changed));

   private static readonly DependencyProperty GeneratedColumnsProperty = DependencyProperty.RegisterAttached(
      "GeneratedColumns", typeof(IReadOnlyList<DataGridColumn>), typeof(OperationResultColumns));

   public static IReadOnlyList<OperationResultDisplayColumn>? GetItems(DependencyObject target)
      => (IReadOnlyList<OperationResultDisplayColumn>?)target.GetValue(ItemsProperty);

   public static void SetItems(DependencyObject target, IReadOnlyList<OperationResultDisplayColumn>? value)
      => target.SetValue(ItemsProperty, value);

   private static void Changed(DependencyObject target, DependencyPropertyChangedEventArgs args)
   {
      if (target is not DataGrid grid) return;
      if (grid.GetValue(GeneratedColumnsProperty) is IReadOnlyList<DataGridColumn> previous)
         foreach (var column in previous) grid.Columns.Remove(column);

      var columns = new List<DataGridColumn>();
      foreach (var definition in GetItems(grid) ?? [])
      {
         var column = CreateColumn(grid, definition);
         // 自定义标题和点位名称原样显示，默认字段标题跟随语言。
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

   private static DataGridColumn CreateColumn(DataGrid grid, OperationResultDisplayColumn definition)
   {
      var field = definition.Field;
      var template = field.Key switch
      {
         OperationResultFieldCatalogue.VerdictKey => "OperationResultVerdictCell",
         OperationResultFieldCatalogue.BinningKey => "OperationResultBinningCell",
         _ => null
      };
      if (template is not null)
         return new DataGridTemplateColumn { CellTemplate = (DataTemplate)grid.FindResource(template), Width = field.Width };

      var binding = definition.StationId is null
         ? new Binding(field.BindingPath ?? $"[{field.Key}]") { Mode = BindingMode.OneWay }
         : new Binding { Mode = BindingMode.OneWay, Converter = new ScopedValueConverter(definition) };
      if (field.BindingPath == nameof(OperationResultRowViewModel.Time)) binding.StringFormat = "HH:mm:ss";
      var column = new DataGridTextColumn { Binding = binding, IsReadOnly = true };
      if (field.Width > 0) column.Width = field.Width;
      else
      {
         column.Width = DataGridLength.SizeToHeader;
         column.MinWidth = 125;
         column.CanUserSort = false;
         if (definition.Setting.UseQualification && field.GradeTarget is not null) column.ElementStyle = MetricStyle(definition);
      }
      return column;
   }

   private static Style MetricStyle(OperationResultDisplayColumn definition)
   {
      var style = new Style(typeof(TextBlock), DataGridTextColumn.DefaultElementStyle);
      var toolTip = new MultiBinding { Converter = new ResultDetailsConverter(definition) };
      toolTip.Bindings.Add(new Binding());
      toolTip.Bindings.Add(new Binding(nameof(Language.LangService.CurrentLanguage)) { Source = Language.LangService.Instance });
      style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, toolTip));
      style.Setters.Add(new Setter(ToolTipService.ShowDurationProperty, 60000));
      foreach (var (status, color, resource) in new[]
      {
         (OperationResultCellStatus.Pass, definition.Palette.PassColor, "SuccessBrush"),
         (OperationResultCellStatus.Fail, definition.Palette.FailColor, "DangerBrush"),
         (OperationResultCellStatus.Invalid, definition.Palette.FailColor, "DangerBrush"),
         (OperationResultCellStatus.Unjudged, definition.Palette.NeutralColor, "TextMutedBrush")
      })
      {
         var trigger = new DataTrigger
         {
            Binding = new Binding { Converter = new ResultStatusConverter(definition) },
            Value = status
         };
         var brush = ColorBrush(color);
         trigger.Setters.Add(new Setter(TextBlock.ForegroundProperty, brush is null ? new DynamicResourceExtension(resource) : brush));
         style.Triggers.Add(trigger);
      }
      return style;
   }

   internal static SolidColorBrush? ColorBrush(string? color)
   {
      if (string.IsNullOrWhiteSpace(color) || !OperationResultPalette.ValidColor(color)) return null;
      var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
      brush.Freeze();
      return brush;
   }

   private sealed class ScopedValueConverter(OperationResultDisplayColumn definition) : IValueConverter
   {
      public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
         value is OperationResultRowViewModel row && definition.AppliesTo(row) ? row[definition.Field.Key] : "—";
      public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
   }

   private sealed class ResultHeaderConverter : IValueConverter
   {
      public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
         => ((OperationResultDisplayColumn)parameter).Header;
      public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
         => Binding.DoNothing;
   }

   private sealed class ResultStatusConverter(OperationResultDisplayColumn definition) : IValueConverter
   {
      public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
         value is OperationResultRowViewModel row ? definition.GetStatus(row) : OperationResultCellStatus.Default;
      public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
   }

   private sealed class ResultDetailsConverter(OperationResultDisplayColumn definition) : IMultiValueConverter
   {
      public object? Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
         values[0] is OperationResultRowViewModel row ? definition.Describe(row) : null;
      public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
   }
}

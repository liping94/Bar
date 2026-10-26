using System.Globalization;
using System.Windows.Data;

namespace BarChip.View.Uc;

/// <summary>卡片随列宽保持适合读图的比例，标题和工具栏悬浮在图表上方。</summary>
public sealed class OperationChartHeightConverter : IValueConverter
{
   public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
      Math.Clamp((value is double width ? width : 400) / 1.6, 220, 325);
   public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

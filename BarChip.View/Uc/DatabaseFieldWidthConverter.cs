using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace BarChip.View.Uc;

/// <summary>参数区足够宽时排成两列；路径字段和窄窗口使用整行。</summary>
public sealed class DatabaseFieldWidthConverter : IMultiValueConverter
{
    /// <summary>根据可用宽度和字段是否需要整行计算宽度。</summary>
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        var width = values[0] is double number && double.IsFinite(number) ? number : 400;
        return Math.Max(0, values[1] is true || width < 560 ? width : width / 2);
    }
    /// <summary>布局宽度不反向写入数据。</summary>
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => targetTypes.Select(_ => DependencyProperty.UnsetValue).ToArray();
}

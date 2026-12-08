using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace BarChip.View.Converters;

/// <summary>根据图表标题和两类错误状态决定叠层徽标是否占位。</summary>
public sealed class ChartOverlayVisibilityConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        var title = values.Length > 0 ? values[0] as string : null;
        var hasLaneSelector = values.Length > 1 && values[1] is true;
        var plotError = values.Length > 2 ? values[2] as string : null;
        var acquisitionError = values.Length > 3 ? values[3] as string : null;

        return !string.IsNullOrWhiteSpace(plotError) ||
               !string.IsNullOrWhiteSpace(acquisitionError) ||
               (!hasLaneSelector && !string.IsNullOrWhiteSpace(title))
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

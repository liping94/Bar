using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using BarChip.View.Models;

namespace BarChip.View.Uc;

/// <summary>颜色字符串只保存在模型中，WPF Brush 只在视图边界转换。</summary>
public sealed class PlotColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is string text && PlotConfigurationRules.ValidColor(text)
            ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(text)) : Brushes.Transparent;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is SolidColorBrush brush ? $"#{brush.Color.R:X2}{brush.Color.G:X2}{brush.Color.B:X2}" : DependencyProperty.UnsetValue;
}

public sealed class PlotSelectionConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        => values.Length == 2 && values[0] is not null && ReferenceEquals(values[0], values[1]);
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

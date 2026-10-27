using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using BarChip.View.Models;

namespace BarChip.View.Uc;

/// <summary>
/// 颜色字符串只保存在模型中，WPF Brush 只在视图边界转换。
/// </summary>
public sealed class PlotColorConverter : IValueConverter
{
    /// <summary>
    /// 将绑定值转换为目标控件所需的值。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <param name="targetType">目标类型。</param>
    /// <param name="parameter">转换或调用参数。</param>
    /// <param name="culture">区域格式设置。</param>
    /// <returns>颜色文本对应的画刷。</returns>
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is string text && PlotConfigurationRules.ValidColor(text)
            ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(text)) : Brushes.Transparent;

    /// <summary>
    /// 处理目标值到绑定源的反向转换。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <param name="targetType">目标类型。</param>
    /// <param name="parameter">转换或调用参数。</param>
    /// <param name="culture">区域格式设置。</param>
    /// <returns>反向绑定使用的值或不更新源的标记；不支持的转换由实现拒绝。</returns>
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is SolidColorBrush brush ? $"#{brush.Color.R:X2}{brush.Color.G:X2}{brush.Color.B:X2}" : DependencyProperty.UnsetValue;
}

public sealed class PlotSelectionConverter : IMultiValueConverter
{
    /// <summary>
    /// 将绑定值转换为目标控件所需的值。
    /// </summary>
    /// <param name="values">值集合。</param>
    /// <param name="targetType">目标类型。</param>
    /// <param name="parameter">转换或调用参数。</param>
    /// <param name="culture">区域格式设置。</param>
    /// <returns>当前值是否匹配目标选择。</returns>
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        => values.Length == 2 && values[0] is not null && ReferenceEquals(values[0], values[1]);
    /// <summary>
    /// 处理目标值到绑定源的反向转换。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <param name="targetTypes">目标属性类型集合。</param>
    /// <param name="parameter">转换或调用参数。</param>
    /// <param name="culture">区域格式设置。</param>
    /// <returns>反向绑定使用的值或不更新源的标记；不支持的转换由实现拒绝。</returns>
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

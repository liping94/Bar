using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using BarChip.View.Conditions;

namespace BarChip.View.Uc;

/// <summary>
/// 沿用工位配置色；在卡片当前底色上不足 4.5:1 时调整明度，不修改保存的配置。
/// </summary>
public sealed class TemperatureReadingBrushConverter : IMultiValueConverter
{
    /// <summary>
    /// 将绑定值转换为目标控件所需的值。
    /// </summary>
    /// <param name="values">值集合。</param>
    /// <param name="targetType">目标类型。</param>
    /// <param name="parameter">转换或调用参数。</param>
    /// <param name="culture">区域格式设置。</param>
    /// <returns>适合温度状态且保证可读性的画刷。</returns>
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        var hex = values.ElementAtOrDefault(0) as string;
        var color = (Color)ColorConverter.ConvertFromString(TemperatureDisplaySettings.IsValidColor(hex) ? hex! : TemperatureDisplaySettings.DefaultDisplayColor);
        if (values.ElementAtOrDefault(1) is SolidColorBrush background)
        {
            var target = Contrast(Colors.Black, background.Color) >= Contrast(Colors.White, background.Color) ? Colors.Black : Colors.White;
            var original = color;
            for (var step = 1; Contrast(color, background.Color) < 4.5 && step <= 100; step++)
            {
                var mix = step / 100d;
                byte Blend(byte from, byte to) => (byte)Math.Round(from + (to - from) * mix);
                color = Color.FromRgb(Blend(original.R, target.R), Blend(original.G, target.G), Blend(original.B, target.B));
            }
        }
        var brush = new SolidColorBrush(color); brush.Freeze(); return brush;
    }

    /// <summary>
    /// 计算颜色的相对对比度。
    /// </summary>
    /// <param name="a">第一个颜色。</param>
    /// <param name="b">第二个颜色。</param>
    /// <returns>两个颜色的对比度。</returns>
    private static double Contrast(Color a, Color b)
    {
        static double Luminance(Color color)
        {
            static double Linear(byte channel) => channel / 255d <= .04045 ? channel / 255d / 12.92 : Math.Pow((channel / 255d + .055) / 1.055, 2.4);
            return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
        }
        var x = Luminance(a); var y = Luminance(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }

    /// <summary>
    /// 处理目标值到绑定源的反向转换。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <param name="targetTypes">目标属性类型集合。</param>
    /// <param name="parameter">转换或调用参数。</param>
    /// <param name="culture">区域格式设置。</param>
    /// <returns>反向绑定使用的值或不更新源的标记；不支持的转换由实现拒绝。</returns>
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => targetTypes.Select(_ => DependencyProperty.UnsetValue).ToArray();
}

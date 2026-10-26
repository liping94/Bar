using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using BarChip.View.Conditions;

namespace BarChip.View.Uc;

/// <summary>沿用工位配置色；在卡片当前底色上不足 4.5:1 时调整明度，不修改保存的配置。</summary>
public sealed class TemperatureReadingBrushConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        var hex = values.ElementAtOrDefault(0) as string;
        var color = (Color)ColorConverter.ConvertFromString(TemperatureCondition.IsValidColor(hex) ? hex! : TemperatureCondition.DefaultDisplayColor);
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

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => targetTypes.Select(_ => DependencyProperty.UnsetValue).ToArray();
}

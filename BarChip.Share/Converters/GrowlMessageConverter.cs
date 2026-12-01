using System.Globalization;
using System.Windows.Data;

namespace BarChip.Share.Converters;

/// <summary>将确认消息的第一行显示为标题，其余各行显示为补充内容。</summary>
public sealed class GrowlMessageConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string message)
            return string.Empty;

        var lineBreak = message.IndexOf('\n');
        if (parameter is "Detail")
            return lineBreak < 0 ? string.Empty : message[(lineBreak + 1)..].Trim();

        return lineBreak < 0 ? message : message[..lineBreak].TrimEnd();
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => Binding.DoNothing;
}

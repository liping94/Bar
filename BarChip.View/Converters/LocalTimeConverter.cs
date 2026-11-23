using System.Globalization;
using System.Windows.Data;

namespace BarChip.View.Converters;

/// <summary>数据库时间按 UTC 保存，历史界面统一按操作员所在时区显示。</summary>
public sealed class LocalTimeConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        DateTimeOffset time => time.LocalDateTime,
        DateTime time => time.ToLocalTime(),
        _ => value
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

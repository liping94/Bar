using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace BarChip.View.Converters;

/// <summary>结构化字段缺失时隐藏整项，包括字段标签。</summary>
public sealed class NonEmptyTextVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object parameter, CultureInfo culture) =>
        value is string text && !string.IsNullOrWhiteSpace(text) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

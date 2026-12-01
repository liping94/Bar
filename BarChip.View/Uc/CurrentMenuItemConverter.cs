using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace BarChip.View.Uc;

/// <summary>菜单项只有在选项值与应用当前值一致时才显示选中。</summary>
public sealed class CurrentMenuItemConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values[0] is not null && values[0] != DependencyProperty.UnsetValue && Equals(values[0], values[1]);

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

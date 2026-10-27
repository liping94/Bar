using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace BarChip.View.Uc;

/// <summary>
/// 根据搜索条件过滤显示，保留当前工位选择及其草稿。
/// </summary>
public sealed class ParameterSearchVisibilityConverter : IMultiValueConverter
{
    /// <summary>
    /// 将绑定值转换为目标控件所需的值。
    /// </summary>
    /// <param name="values">值集合。</param>
    /// <param name="targetType">目标类型。</param>
    /// <param name="parameter">转换或调用参数。</param>
    /// <param name="culture">区域格式设置。</param>
    /// <returns>根据搜索条件计算的可见性。</returns>
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        var name = values.ElementAtOrDefault(0) as string ?? "";
        var query = (values.ElementAtOrDefault(1) as string ?? "").Trim();
        return name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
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
        => throw new NotSupportedException();
}

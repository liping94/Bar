using System.Globalization;
using System.Windows.Data;

namespace BarChip.View.Uc;

/// <summary>
/// 卡片随列宽保持适合读图的比例，标题和工具栏悬浮在图表上方。
/// </summary>
public sealed class OperationChartHeightConverter : IValueConverter
{
   /// <summary>
   /// 将绑定值转换为目标控件所需的值。
   /// </summary>
   /// <param name="value">待处理的值。</param>
   /// <param name="targetType">目标类型。</param>
   /// <param name="parameter">转换或调用参数。</param>
   /// <param name="culture">区域格式设置。</param>
   /// <returns>适合当前图表布局的高度。</returns>
   public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
      Math.Clamp((value is double width ? width : 400) / 1.6, 220, 325);
   /// <summary>
   /// 处理目标值到绑定源的反向转换。
   /// </summary>
   /// <param name="value">待处理的值。</param>
   /// <param name="targetType">目标类型。</param>
   /// <param name="parameter">转换或调用参数。</param>
   /// <param name="culture">区域格式设置。</param>
   /// <returns>反向绑定使用的值或不更新源的标记；不支持的转换由实现拒绝。</returns>
   public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

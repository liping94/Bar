using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace BarChip.Share.Converters;

public class TitleRadiusConverter : IValueConverter
{
   /// <summary>
   /// 将绑定值转换为目标控件所需的值。
   /// </summary>
   /// <param name="value">待处理的值。</param>
   /// <param name="targetType">目标类型。</param>
   /// <param name="parameter">转换或调用参数。</param>
   /// <param name="culture">区域格式设置。</param>
   /// <returns>适用于标题区域的圆角值。</returns>
   public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
   {
      if (value is CornerRadius radius)
         return new CornerRadius(radius.TopLeft, radius.TopRight, 0, 0);
      return value;
   }

   /// <summary>
   /// 处理目标值到绑定源的反向转换。
   /// </summary>
   /// <param name="value">待处理的值。</param>
   /// <param name="targetType">目标类型。</param>
   /// <param name="parameter">转换或调用参数。</param>
   /// <param name="culture">区域格式设置。</param>
   /// <returns>反向绑定使用的值或不更新源的标记；不支持的转换由实现拒绝。</returns>
   public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
   {
      return null;
   }
}


public class BodyRadiusConverter : IValueConverter
{
   /// <summary>
   /// 将绑定值转换为目标控件所需的值。
   /// </summary>
   /// <param name="value">待处理的值。</param>
   /// <param name="targetType">目标类型。</param>
   /// <param name="parameter">转换或调用参数。</param>
   /// <param name="culture">区域格式设置。</param>
   /// <returns>适用于内容区域的圆角值。</returns>
   public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
   {
      throw new NotImplementedException();
   }

   /// <summary>
   /// 处理目标值到绑定源的反向转换。
   /// </summary>
   /// <param name="value">待处理的值。</param>
   /// <param name="targetType">目标类型。</param>
   /// <param name="parameter">转换或调用参数。</param>
   /// <param name="culture">区域格式设置。</param>
   /// <returns>反向绑定使用的值或不更新源的标记；不支持的转换由实现拒绝。</returns>
   public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
   {
      throw new NotImplementedException();
   }
}
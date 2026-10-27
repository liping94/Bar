using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace BarChip.View.Converters;

public class String2SourceConverter : IValueConverter
{
   /// <summary>
   /// 将绑定值转换为目标控件所需的值。
   /// </summary>
   /// <param name="value">待处理的值。</param>
   /// <param name="targetType">目标类型。</param>
   /// <param name="parameter">转换或调用参数。</param>
   /// <param name="culture">区域格式设置。</param>
   /// <returns>资源键对应的图像资源。</returns>
   public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
   {
      if (value is string key)
      {
         var source = Application.Current.TryFindResource(key);
         return source ?? null;
      }
      return null;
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
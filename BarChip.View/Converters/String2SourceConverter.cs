using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace BarChip.View.Converters;

public class String2SourceConverter : IValueConverter
{
   public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
   {
      if (value is string key)
      {
         var source = Application.Current.TryFindResource(key);
         return source ?? null;
      }
      return null;
   }

   public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
   {
      return null;
   }
}
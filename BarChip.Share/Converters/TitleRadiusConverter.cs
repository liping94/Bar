using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace CommonResources.Converters;

public class TitleRadiusConverter : IValueConverter
{
   public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
   {
      if (value is CornerRadius radius)
         return new CornerRadius(radius.TopLeft, radius.TopRight, 0, 0);
      return value;
   }

   public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
   {
      return null;
   }
}


public class BodyRadiusConverter : IValueConverter
{
   public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
   {
      throw new NotImplementedException();
   }

   public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
   {
      throw new NotImplementedException();
   }
}
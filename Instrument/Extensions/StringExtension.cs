using System.Globalization;
using Instrument.Implements;

namespace Instrument.Extensions;

public static class StringExtension
{
    public static double ToDouble(this string value)
    {
        if (double.TryParse(
                value,
                NumberStyles.Float | NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture,
                out var result) &&
            double.IsFinite(result))
        {
            return result;
        }

        throw new InstrumentCommandException($"无法解析仪表数值响应: {value}");
    }
}

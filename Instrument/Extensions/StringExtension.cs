using System.Globalization;
using BarChip.Hardware.Core.Implements;

namespace Instrument.Extensions;

internal static class StringExtension
{
    /// <summary>
    /// 将仪器返回的文本解析为双精度数值。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <returns>解析后的双精度数值。</returns>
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

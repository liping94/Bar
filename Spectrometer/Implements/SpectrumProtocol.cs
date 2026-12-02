using System.Globalization;
using Spectrometer.Models;

namespace Spectrometer.Implements;

/// <summary>解析 ASCII 数组，保持末点、缺测值和不同地区小数格式的语义。</summary>
internal static class SpectrumProtocol
{
    public static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);

    public static double[] Values(string response)
    {
        var text = response.TrimStart();
        // 支持设备返回带 IEEE 488.2 长度头的 ASCII 轨迹。
        if (text.StartsWith('#'))
        {
            if (text.Length < 2 || text[1] is < '1' or > '9')
                throw new InvalidDataException("光谱 ASCII 数据块长度头无效。");
            var digits = text[1] - '0';
            if (text.Length < 2 + digits || !int.TryParse(text.AsSpan(2, digits), NumberStyles.None,
                    CultureInfo.InvariantCulture, out var length) || text.Length - 2 - digits != length)
                throw new InvalidDataException("光谱 ASCII 数据块长度与响应不一致。");
            text = text[(2 + digits)..];
        }
        var fields = text.Split(',');
        var values = new double[fields.Length];
        for (var index = 0; index < fields.Length; index++)
        {
            if (!double.TryParse(fields[index].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                throw new InvalidDataException($"光谱响应第 {index + 1} 项不是有效数值。");
            values[index] = value;
        }
        return values;
    }

    public static int Integer(string response)
    {
        if (!int.TryParse(response.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            throw new InvalidDataException("光谱仪返回了无效的整数响应。");
        return value;
    }

    public static int PointCount(double value)
    {
        if (!double.IsFinite(value) || value < 2 || value > int.MaxValue || value != Math.Truncate(value))
            throw new InvalidDataException("光谱轨迹点数必须为不小于 2 的整数。");
        return (int)value;
    }

    public static SpectrumTrace Trace(double[] wavelengths, double[] powers, params string[] responses)
    {
        if (wavelengths.Length < 2 || wavelengths.Length != powers.Length)
            throw new InvalidDataException("光谱波长和功率点数不一致。");
        for (var index = 0; index < wavelengths.Length; index++)
        {
            if (!double.IsFinite(wavelengths[index]) || wavelengths[index] <= 0
                || index > 0 && wavelengths[index] <= wavelengths[index - 1])
                throw new InvalidDataException("光谱波长必须是递增的有效正数。");
            if (Metric(powers[index]) is null) powers[index] = double.NaN;
        }
        return new(Array.AsReadOnly(wavelengths), Array.AsReadOnly(powers), Array.AsReadOnly(responses));
    }

    public static double? Metric(double value, double scale = 1)
        => double.IsFinite(value) && Math.Abs(value) < 9e36 && value != -999.99 ? value * scale : null;
}

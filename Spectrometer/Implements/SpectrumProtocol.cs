using System.Globalization;
using Spectrometer.Models;

namespace Spectrometer.Implements;

/// <summary>光谱协议共用的数值格式、ASCII 解析、轨迹校验及缺测值处理。</summary>
internal static class SpectrumProtocol
{
    /// <summary>按仪器协议格式输出数值，小数点固定使用英文句点。</summary>
    public static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>解析逗号分隔的 ASCII 数值。可读取带 IEEE 488.2 定长块头的文本，并校验负载长度。</summary>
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

    /// <summary>解析轨迹点数、事件位或扫描状态等整数查询响应。</summary>
    public static int Integer(string response)
    {
        if (!int.TryParse(response.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            throw new InvalidDataException("光谱仪返回了无效的整数响应。");
        return value;
    }

    /// <summary>检查仪器声明的轨迹点数至少为 2，并能用整数表示。</summary>
    public static int PointCount(double value)
    {
        if (!double.IsFinite(value) || value < 2 || value > int.MaxValue || value != Math.Truncate(value))
            throw new InvalidDataException("光谱轨迹点数必须为不小于 2 的整数。");
        return (int)value;
    }

    /// <summary>核对波长与功率逐点对应，保留缺测样本的位置，并封装为只读轨迹。</summary>
    /// <param name="wavelengths">已换算成 nm 的波长数组，必须是递增的有限正数。</param>
    /// <param name="powers">功率数组，单位 dBm。无效样本在原位置替换为 NaN。</param>
    /// <param name="responses">组成轨迹的原始设备响应。</param>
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

    /// <summary>先过滤缺测值，再将有效指标转换为对外接口使用的单位。</summary>
    /// <param name="value">仪器返回的原始值。非有限数值、绝对值大于等于 9e36 或 -999.99 视为缺测。</param>
    /// <param name="scale">单位换算系数。原始单位与对外约定一致时为 1。</param>
    public static double? Metric(double value, double scale = 1)
        => double.IsFinite(value) && Math.Abs(value) < 9e36 && value != -999.99 ? value * scale : null;
}

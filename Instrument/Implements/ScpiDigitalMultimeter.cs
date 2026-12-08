using System.Globalization;
using BarChip.Hardware.Core.Implements;
using BarChip.Hardware.Core.Interfaces;
using Instrument.Interfaces;

namespace Instrument.Implements;

/// <summary>
/// 基于 SCPI 的数字万用表基类。
/// </summary>
public abstract class ScpiDigitalMultimeter : InstrumentBase, IDigitalMultimeter
{
    private readonly string _measurementSource;

    /// <summary>当前型号允许的最大电流量程。具体档位由设备校验。</summary>
    private protected virtual double MaximumCurrentRangeAmps => double.PositiveInfinity;

    /// <summary>
    /// 初始化 ScpiDigitalMultimeter 实例。
    /// </summary>
    /// <param name="options">配置选项。</param>
    /// <param name="measurementSource">测量来源。</param>
    protected ScpiDigitalMultimeter(InstrumentOption options, string measurementSource)
        : base(options)
    {
        _measurementSource = ValidateMeasurementSource(measurementSource);
    }

    /// <summary>
    /// 测量直流电压并返回数值及单位。
    /// </summary>
    /// <param name="range">档位或数值范围。</param>
    /// <param name="nplc">以电源周期数表示的积分时间。</param>
    /// <returns>带有测量功能、数值、单位和时间的测量结果。</returns>
    public Measurement MeasureDcVoltage(double? range = null, double? nplc = null) =>
        Measure("VOLT:DC", MeasurementFunction.Voltage, range, nplc);

    /// <summary>
    /// 测量直流电流并返回数值及单位。
    /// </summary>
    /// <param name="range">档位或数值范围。</param>
    /// <param name="nplc">以电源周期数表示的积分时间。</param>
    /// <returns>带有测量功能、数值、单位和时间的测量结果。</returns>
    public Measurement MeasureDcCurrent(double? range = null, double? nplc = null) =>
        Measure("CURR:DC", MeasurementFunction.Current, range, nplc);

    /// <summary>
    /// 使用两线方式测量电阻。
    /// </summary>
    /// <param name="range">档位或数值范围。</param>
    /// <param name="nplc">以电源周期数表示的积分时间。</param>
    /// <returns>带有测量功能、数值、单位和时间的测量结果。</returns>
    public Measurement MeasureResistance(double? range = null, double? nplc = null) =>
        Measure("RES", MeasurementFunction.Resistance, range, nplc);

    /// <summary>
    /// 使用四线方式测量电阻。
    /// </summary>
    /// <param name="range">档位或数值范围。</param>
    /// <param name="nplc">以电源周期数表示的积分时间。</param>
    /// <returns>带有测量功能、数值、单位和时间的测量结果。</returns>
    public Measurement MeasureFourWireResistance(double? range = null, double? nplc = null) =>
        Measure("FRES", MeasurementFunction.FourWireResistance, range, nplc);

    /// <summary>
    /// 获取准备替换的新内容错误信息。
    /// </summary>
    /// <returns>仪器错误队列中的下一条错误。</returns>
    public InstrumentError GetNextError()
    {
        var response = Query("SYST:ERR?");
        var separatorIndex = response.IndexOf(',');
        if (separatorIndex <= 0 ||
            !int.TryParse(response[..separatorIndex].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var code))
        {
            throw new InstrumentCommandException($"无法解析 SCPI 错误响应: {response}");
        }

        var message = response[(separatorIndex + 1)..].Trim();
        if (message.Length >= 2 && message.StartsWith('"') && message.EndsWith('"'))
            message = message[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal);

        return new InstrumentError(code, message, response);
    }

    /// <summary>
    /// 使用当前测量模式读取仪器测量值。
    /// </summary>
    /// <param name="scpiFunction">SCPI 测量功能代码。</param>
    /// <param name="measurementFunction">测量功能。</param>
    /// <param name="range">档位或数值范围。</param>
    /// <param name="nplc">以电源周期数表示的积分时间。</param>
    /// <returns>带有测量功能、数值、单位和时间的测量结果。</returns>
    private Measurement Measure(
        string scpiFunction,
        MeasurementFunction measurementFunction,
        double? range,
        double? nplc)
    {
        ValidatePositiveFinite(range, nameof(range));
        ValidatePositiveFinite(nplc, nameof(nplc));
        if (measurementFunction == MeasurementFunction.Current && range is { } amps)
            ValidateCurrentRange(amps, nameof(range));

        return Transaction(() =>
        {
            Execute($"SENS:FUNC \"{scpiFunction}\"");
            if (range is null)
            {
                Execute($"SENS:{scpiFunction}:RANG:AUTO ON");
            }
            else
            {
                Execute($"SENS:{scpiFunction}:RANG:AUTO OFF");
                Execute($"SENS:{scpiFunction}:RANG {FormatNumber(range.Value)}");
            }

            if (nplc is not null)
                Execute($"SENS:{scpiFunction}:NPLC {FormatNumber(nplc.Value)}");

            var response = Query("READ?");
            return new Measurement(
                ParseMeasurement(response),
                measurementFunction,
                _measurementSource,
                response);
        });
    }

    /// <summary>在下发命令前检查具体型号的电流量程上限。</summary>
    private protected void ValidateCurrentRange(double range, string parameterName)
    {
        if (range > MaximumCurrentRangeAmps)
            throw new ArgumentOutOfRangeException(parameterName, $"该仪表的最大电流量程为 {MaximumCurrentRangeAmps:G} A。");
    }

    /// <summary>
    /// 检查测量来源是否受仪器支持。
    /// </summary>
    /// <param name="measurementSource">测量来源。</param>
    /// <returns>校验后的测量来源代码。</returns>
    private static string ValidateMeasurementSource(string measurementSource)
    {
        if (string.IsNullOrWhiteSpace(measurementSource))
            throw new ArgumentException("测量来源名称不能为空。", nameof(measurementSource));

        return measurementSource;
    }

    /// <summary>
    /// 检查数值是否为正的有限值。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <param name="parameterName">转换或调用参数名称。</param>
    private static void ValidatePositiveFinite(double? value, string parameterName)
    {
        if (value is { } number && (!double.IsFinite(number) || number <= 0))
            throw new ArgumentOutOfRangeException(parameterName, "值必须是有限正数。");
    }

    /// <summary>
    /// 解析测量结果。
    /// </summary>
    /// <param name="response">设备响应。</param>
    /// <returns>从设备响应中解析的测量数值。</returns>
    private static double ParseMeasurement(string response)
    {
        if (double.TryParse(
                response,
                NumberStyles.Float | NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture,
                out var value) &&
            double.IsFinite(value))
        {
            return value;
        }

        throw new InstrumentCommandException($"无法解析测量响应: {response}");
    }

    /// <summary>
    /// 按固定区域格式输出仪器数值。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <returns>按当前格式生成的显示文本。</returns>
    private static string FormatNumber(double value) =>
        value.ToString("G17", CultureInfo.InvariantCulture);
}

using System.Globalization;
using Instrument.Interfaces;

namespace Instrument.Implements;

/// <summary>
/// 基于 SCPI 的数字万用表基类。
/// </summary>
public abstract class ScpiDigitalMultimeter : InstrumentBase, IDigitalMultimeter
{
    private readonly string _measurementSource;

    protected ScpiDigitalMultimeter(InstrumentOptions options, string measurementSource)
        : base(options)
    {
        _measurementSource = ValidateMeasurementSource(measurementSource);
    }

    protected ScpiDigitalMultimeter(ICommunication communication, string measurementSource)
        : base(communication)
    {
        _measurementSource = ValidateMeasurementSource(measurementSource);
    }

    /// <inheritdoc />
    public Measurement MeasureDcVoltage(double? range = null, double? nplc = null) =>
        Measure("VOLT:DC", MeasurementFunction.Voltage, range, nplc);

    /// <inheritdoc />
    public Measurement MeasureDcCurrent(double? range = null, double? nplc = null) =>
        Measure("CURR:DC", MeasurementFunction.Current, range, nplc);

    /// <inheritdoc />
    public Measurement MeasureResistance(double? range = null, double? nplc = null) =>
        Measure("RES", MeasurementFunction.Resistance, range, nplc);

    /// <inheritdoc />
    public Measurement MeasureFourWireResistance(double? range = null, double? nplc = null) =>
        Measure("FRES", MeasurementFunction.FourWireResistance, range, nplc);

    /// <inheritdoc />
    public InstrumentError GetNextError()
    {
        var response = Commands.Query("SYST:ERR?");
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

    private Measurement Measure(
        string scpiFunction,
        MeasurementFunction measurementFunction,
        double? range,
        double? nplc)
    {
        ValidatePositiveFinite(range, nameof(range));
        ValidatePositiveFinite(nplc, nameof(nplc));

        Commands.Execute($"SENS:FUNC \"{scpiFunction}\"");
        if (range is null)
        {
            Commands.Execute($"SENS:{scpiFunction}:RANG:AUTO ON");
        }
        else
        {
            Commands.Execute($"SENS:{scpiFunction}:RANG:AUTO OFF");
            Commands.Execute($"SENS:{scpiFunction}:RANG {FormatNumber(range.Value)}");
        }

        if (nplc is not null)
            Commands.Execute($"SENS:{scpiFunction}:NPLC {FormatNumber(nplc.Value)}");

        var response = Commands.Query("READ?");
        return new Measurement(
            ParseMeasurement(response),
            measurementFunction,
            _measurementSource,
            response);
    }

    private static string ValidateMeasurementSource(string measurementSource)
    {
        if (string.IsNullOrWhiteSpace(measurementSource))
            throw new ArgumentException("测量来源名称不能为空。", nameof(measurementSource));

        return measurementSource;
    }

    private static void ValidatePositiveFinite(double? value, string parameterName)
    {
        if (value is { } number && (!double.IsFinite(number) || number <= 0))
            throw new ArgumentOutOfRangeException(parameterName, "值必须是有限正数。");
    }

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

    private static string FormatNumber(double value) =>
        value.ToString("G17", CultureInfo.InvariantCulture);
}

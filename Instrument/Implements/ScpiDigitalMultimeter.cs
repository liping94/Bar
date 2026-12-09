using System.Globalization;
using BarChip.Hardware.Core.Implements;
using BarChip.Hardware.Core.Interfaces;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Implements;

/// <summary>基于 SCPI 的数字万用表基类，统一生命周期、身份核对与直流点测事务。</summary>
public abstract class ScpiDigitalMultimeter : InstrumentBase, IDigitalMultimeter
{
    private readonly string _measurementSource;
    private string? _identity;

    /// <summary>当前型号允许的最大电流量程（A）。具体档位由设备校验。</summary>
    private protected virtual double MaximumCurrentRangeAmps => double.PositiveInfinity;

    /// <summary>初始化 SCPI 数字万用表基类。</summary>
    /// <param name="options">仪器连接配置。</param>
    /// <param name="measurementSource">结果来源标识（例如 dmm6500、module1）。</param>
    protected ScpiDigitalMultimeter(InstrumentOption options, string measurementSource)
        : base(options)
    {
        _measurementSource = ValidateMeasurementSource(measurementSource);
        ConnectionMode = options.ConnectionMode;
    }

    /// <inheritdoc />
    public abstract DigitalMultimeterCapabilities Capabilities { get; }

    /// <inheritdoc />
    public InstrumentConnectionMode ConnectionMode { get; }

    /// <inheritdoc />
    public string? Identity => IsConnected ? Volatile.Read(ref _identity) : null;

    /// <inheritdoc />
    public Task OpenAsync(CancellationToken cancellationToken = default)
        => Task.Run(Open, cancellationToken);

    /// <inheritdoc />
    public Task CloseAsync(CancellationToken cancellationToken = default)
        => Task.Run(Close, cancellationToken);

    /// <inheritdoc />
    public Task ReconnectAsync(CancellationToken cancellationToken = default)
        => Task.Run(Reconnect, cancellationToken);

    /// <inheritdoc />
    public Task InitializeAsync(CommandOptions? options = null)
        => Task.Run(() => Transaction(() =>
        {
            if (_identity is not null) return 0;
            var identity = Query("*IDN?").Trim();
            ValidateIdentity(identity);
            Volatile.Write(ref _identity, identity);
            return 0;
        }, options), options?.CancellationToken ?? default);

    /// <inheritdoc />
    public Task ResetAsync(CommandOptions? options = null)
        => Task.Run(() => { Execute("*RST", options); return 0; }, options?.CancellationToken ?? default);

    /// <inheritdoc />
    public Task ClearStatusAsync(CommandOptions? options = null)
        => Task.Run(() => { Execute("*CLS", options); return 0; }, options?.CancellationToken ?? default);

    /// <inheritdoc />
    public Task ClearDeviceAsync(CommandOptions? options = null)
        => Task.Run(() => { ClearDevice(options); return 0; }, options?.CancellationToken ?? default);

    /// <inheritdoc />
    public Measurement MeasureDcVoltage(double? range = null, double? nplc = null, CommandOptions? options = null) =>
        Measure("VOLT:DC", MeasurementFunction.Voltage, range, nplc, options);

    /// <inheritdoc />
    public Measurement MeasureDcCurrent(double? range = null, double? nplc = null, CommandOptions? options = null) =>
        Measure("CURR:DC", MeasurementFunction.Current, range, nplc, options);

    /// <inheritdoc />
    public Measurement MeasureResistance(double? range = null, double? nplc = null, CommandOptions? options = null) =>
        Measure("RES", MeasurementFunction.Resistance, range, nplc, options);

    /// <inheritdoc />
    public Measurement MeasureFourWireResistance(double? range = null, double? nplc = null, CommandOptions? options = null) =>
        Measure("FRES", MeasurementFunction.FourWireResistance, range, nplc, options);

    /// <inheritdoc />
    public InstrumentError GetNextError(CommandOptions? options = null)
    {
        var response = Query("SYST:ERR?", options);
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

    /// <summary>在初始化核对 <c>*IDN?</c> 身份时由子类校验返回文本是否匹配目标型号。</summary>
    protected virtual void ValidateIdentity(string identity) { }

    /// <summary>关闭连接并清除缓存的身份。</summary>
    public override void Close()
    {
        lock (SessionSync)
        {
            try { base.Close(); }
            finally
            {
                if (!IsConnected) _identity = null;
            }
        }
    }

    /// <summary>重建底层连接并清除缓存的身份。</summary>
    public override void Reconnect()
    {
        lock (SessionSync)
        {
            try { base.Reconnect(); }
            finally { _identity = null; }
        }
    }

    /// <summary>释放连接资源并清除缓存的身份。</summary>
    public override void Dispose()
    {
        lock (SessionSync)
        {
            try { base.Dispose(); }
            finally { _identity = null; }
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Dispose();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    private Measurement Measure(
        string scpiFunction,
        MeasurementFunction measurementFunction,
        double? range,
        double? nplc,
        CommandOptions? options)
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
        }, options);
    }

    /// <summary>在下发命令前检查具体型号的电流量程上限。</summary>
    private protected void ValidateCurrentRange(double range, string parameterName)
    {
        if (range > MaximumCurrentRangeAmps)
            throw new ArgumentOutOfRangeException(parameterName, $"该仪表的最大电流量程为 {MaximumCurrentRangeAmps:G} A。");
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

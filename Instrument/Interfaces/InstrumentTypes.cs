namespace Instrument.Interfaces;

/// <summary>
/// SMU 源输出模式。
/// </summary>
public enum SourceMode
{
    /// <summary>
    /// 源电压模式。
    /// </summary>
    Voltage,

    /// <summary>
    /// 源电流模式。
    /// </summary>
    Current
}

/// <summary>
/// 测量类型。
/// </summary>
public enum MeasurementFunction
{
    /// <summary>
    /// 电压测量。
    /// </summary>
    Voltage,

    /// <summary>
    /// 电流测量。
    /// </summary>
    Current,

    /// <summary>
    /// 电阻测量。
    /// </summary>
    Resistance
,
    /// <summary>
    /// 四线电阻测量。
    /// </summary>
    FourWireResistance
}

/// <summary>
/// 通道输出状态。
/// </summary>
public enum OutputState
{
    /// <summary>
    /// 输出关闭。
    /// </summary>
    Disabled = 0,

    /// <summary>
    /// 输出打开。
    /// </summary>
    Enabled = 1
}

/// <summary>
/// 一次测量的结果。
/// </summary>
/// <param name="Value">当前值。</param>
/// <param name="Function">测量功能。</param>
/// <param name="Channel">仪器通道。</param>
/// <param name="RawResponse">仪器原始响应文本。</param>
public sealed record Measurement(
    double Value,
    MeasurementFunction Function,
    string Channel,
    string RawResponse);

/// <summary>
/// 仪表错误队列中的一条错误。
/// </summary>
/// <param name="Code">仪器返回的错误码。</param>
/// <param name="Message">仪器返回的错误说明。</param>
/// <param name="RawResponse">仪器原始响应文本。</param>
public sealed record InstrumentError(
    int Code,
    string Message,
    string RawResponse);

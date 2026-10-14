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
/// <param name="Value">测量值。</param>
/// <param name="Function">测量类型。</param>
/// <param name="Channel">通道或测量模块的逻辑名称。</param>
/// <param name="RawResponse">仪表返回的原始文本。</param>
public sealed record Measurement(
    double Value,
    MeasurementFunction Function,
    string Channel,
    string RawResponse);

/// <summary>
/// 仪表错误队列中的一条错误。
/// </summary>
/// <param name="Code">错误码。0 表示没有错误。</param>
/// <param name="Message">错误说明。</param>
/// <param name="RawResponse">仪表返回的原始文本。</param>
public sealed record InstrumentError(
    int Code,
    string Message,
    string RawResponse);

namespace Instrument.Interfaces;

/// <summary>SDK 内置支持的源表（SMU）型号。</summary>
public enum SourceMeterModel
{
    /// <summary>Keithley 2601B 单通道常规 TSP 源表。</summary>
    Keithley2601B,
    /// <summary>Keithley 2602B 双通道常规 TSP 源表。</summary>
    Keithley2602B,
    /// <summary>Keithley 2601B-PULSE 单通道快沿电流脉冲源表（兼容常规 TSP 与专用 Pulser）。</summary>
    Keithley2601BPulse,
    /// <summary>普赛斯 PSS SM13041 四通道源表（最大脉冲电流 500 mA，通道指令待厂方手册确认）。</summary>
    Pss13041,
    /// <summary>普赛斯 PSS SM13042 四通道源表（最大脉冲电流 1 A，通道指令待厂方手册确认）。</summary>
    Pss13042,
    /// <summary>普赛斯 PSS SM13043 四通道源表（最大脉冲电流 5 A，通道指令待厂方手册确认）。</summary>
    Pss13043
}

/// <summary>SDK 内置支持的数字万用表（DMM）型号。</summary>
public enum DigitalMultimeterModel
{
    /// <summary>Keithley DMM6500 6½ 位数字万用表，支持最高 1 MS/s 外部触发数字化采集。</summary>
    KeithleyDmm6500,
    /// <summary>Keithley DMM7512 双模块高速数字万用表（单模块独立连接时使用 KeithleyDmm7512Module，最高 3 A 电流量程）。</summary>
    KeithleyDmm7512
}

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

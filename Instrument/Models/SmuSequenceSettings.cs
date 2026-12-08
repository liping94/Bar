namespace Instrument.Models;

/// <summary>源表的物理数字触发输入及逐点触发输出。</summary>
public sealed record SmuTriggerSettings
{
    /// <summary>选填的外部启动输入线，Keithley 2600B 用上升沿开启序列。</summary>
    public int? InputLine { get; init; }
    /// <summary>发送逐点触发的物理输出线集合，Keithley 2600B 输出低有效脉冲。</summary>
    public IReadOnlyList<int> OutputLines { get; init; } = [];
    /// <summary>数字触发信号的脉宽，与源表模拟输出的脉宽分别设置。</summary>
    public TimeSpan OutputPulseWidth { get; init; } = TimeSpan.FromTicks(100);
}

/// <summary>同一设定值的重复脉冲，直到关闭输出。</summary>
/// <param name="Source">源模式、保护与量程。</param>
/// <param name="Level">脉冲设定值，单位由源模式决定。</param>
/// <param name="PulseWidth">模拟输出的脉冲宽度。</param>
/// <param name="Period">相邻脉冲起点的间隔。</param>
public sealed record SmuPulseSettings(
    SmuSourceSettings Source, double Level, TimeSpan PulseWidth, TimeSpan Period)
{
    /// <summary>脉冲期间源表内部 I/V 采样的量程、积分及延时。</summary>
    public SmuMeasurementSettings Measurement { get; init; } = new();
    /// <summary>可选的外部启动输入与相邻设备同步输出。</summary>
    public SmuTriggerSettings Trigger { get; init; } = new();
}

/// <summary>有限线性扫描，点数包含起点和终点。设置脉宽时，点间隔即脉冲周期。</summary>
/// <param name="Source">源模式、保护与量程。</param>
/// <param name="Start">首点设置值，单位由源模式决定。</param>
/// <param name="End">末点设置值，单位由源模式决定。</param>
/// <param name="PointCount">扫描的总点数。</param>
/// <param name="PointInterval">源表硬件定时器的逐点间隔。</param>
public sealed record SmuSweepSettings(
    SmuSourceSettings Source, double Start, double End, int PointCount, TimeSpan PointInterval)
{
    /// <summary>常规模拟脉宽，空值表示直流阶梯扫描。</summary>
    public TimeSpan? PulseWidth { get; init; }
    /// <summary>每点的源表内部 I/V 采样配置。</summary>
    public SmuMeasurementSettings Measurement { get; init; } = new();
    /// <summary>可选的外部启动输入与逐点同步输出。</summary>
    public SmuTriggerSettings Trigger { get; init; } = new();
}

/// <summary>线性扫描按触发次序返回的一个点。</summary>
/// <param name="Setpoint">原始源设定值，单位由扫描源模式决定。</param>
/// <param name="Reading">仪器实际采集的 I/V。</param>
public readonly record struct SmuSweepPoint(double Setpoint, SmuReading Reading);

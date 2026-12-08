using BarChip.Hardware.Core.Interfaces;
using Instrument.Models;

namespace Instrument.Interfaces;

/// <summary>可主动关断输出，并提供最近一次关断的确认状态。</summary>
public interface ISmuOutputChannel : ISmuChannel
{
    /// <summary>驱动通过仪器响应确认了输出已关闭。</summary>
    bool IsOutputOffConfirmed { get; }

    /// <summary>关闭此通道由当前会话启用的输出，并查询确认。</summary>
    void DisableOutput();
}

/// <summary>可按固定电流或电压保持直流输出。</summary>
public interface IDcSourceChannel : ISmuOutputChannel
{
    /// <summary>施加直流设定值并保持输出。开启失败后驱动负责尝试关断。</summary>
    void EnableOutput(double level, SmuSourceSettings settings, CancellationToken cancellationToken = default);
}

/// <summary>可以独立读取单次 I/V 的通道。</summary>
public interface ISmuPointMeasurementChannel : ISmuChannel
{
    /// <summary>采一次新的 I/V 读数，保持当前输出状态。</summary>
    SmuReading Measure(SmuMeasurementSettings? settings = null, CommandOptions? options = null);
}

/// <summary>使用常规源测触发模型输出重复脉冲。</summary>
public interface IPulsedSourceChannel : ISmuOutputChannel
{
    /// <summary>开始重复输出同一设定值的脉冲，直到调用关断。</summary>
    void EnablePulseOutput(SmuPulseSettings settings, CancellationToken cancellationToken = default);

    /// <summary>读取仪器缓冲区中的最新脉冲样本。</summary>
    SmuReading ReadPulseSample(CommandOptions? options = null);
}

/// <summary>可执行常规阶梯扫描或逐点脉冲扫描的通道。</summary>
public interface ISmuSweepChannel : ISmuChannel
{
    /// <summary>由仪器执行有限扫描，返回前确认关断。</summary>
    IReadOnlyList<SmuSweepPoint> RunSweep(SmuSweepSettings settings, CommandOptions? options = null);
}

/// <summary>由专用电流脉冲硬件执行的有限扫描。</summary>
public interface ISmuFastPulseChannel : ISmuChannel
{
    /// <summary>运行硬件电流脉冲并读回每点 I/V，返回前确认关断。</summary>
    IReadOnlyList<SmuSweepPoint> RunFastPulseSweep(SmuFastPulseSettings settings, CommandOptions? options = null);
}

using BarChip.Hardware.Core.Interfaces;
using Instrument.Models;

namespace Instrument.Interfaces;

/// <summary>表示具备输出开关能力的源表通道，并记录最近一次关断的仪器确认状态。</summary>
public interface ISmuOutputChannel : ISmuChannel
{
    /// <summary>驱动是否已通过读取仪器实际输出状态寄存器确认输出已关闭。</summary>
    bool IsOutputOffConfirmed { get; }

    /// <summary>关闭此通道当前会话启用的输出，并使用独立的默认通信预算向设备查询确认关断。</summary>
    void DisableOutput();
}

/// <summary>支持按固定电流或电压保持直流偏置输出的源表通道。</summary>
public interface IDcSourceChannel : ISmuOutputChannel
{
    /// <summary>按指定模式、保护限值与设定电平施加直流输出并保持。开启失败时驱动负责尝试关断。</summary>
    /// <param name="level">输出电平设定值：电流源单位 A，电压源单位 V。</param>
    /// <param name="settings">源模式、保护限值（Compliance）、可选源量程及 2/4 线感测配置。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    void EnableOutput(double level, SmuSourceSettings settings, CancellationToken cancellationToken = default);
}

/// <summary>支持单点采集电流与电压（I/V）的源表通道。</summary>
public interface ISmuPointMeasurementChannel : ISmuChannel
{
    /// <summary>在保持当前输出状态的前提下读取一次新的 I/V 样本。</summary>
    /// <param name="settings">电流/电压量程、NPLC 积分时间与采样前延时；省略时使用默认值（自动量程、0.001 NPLC）。</param>
    /// <param name="options">本次测量交换的超时、取消与响应上限配置。</param>
    /// <returns>包含有符号电流（A）和电压（V）的采样读数。</returns>
    SmuReading Measure(SmuMeasurementSettings? settings = null, CommandOptions? options = null);
}

/// <summary>使用常规源测触发模型输出重复固定脉冲的通道。</summary>
public interface IPulsedSourceChannel : ISmuOutputChannel
{
    /// <summary>开始按指定周期与脉宽重复输出固定脉冲（独占整机触发资源），直到调用 <see cref="ISmuOutputChannel.DisableOutput"/>。</summary>
    /// <param name="settings">脉冲源设置、电平、脉宽、周期、采样及硬件触发配置。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    void EnablePulseOutput(SmuPulseSettings settings, CancellationToken cancellationToken = default);

    /// <summary>读取仪器缓冲区中的最新一次脉冲采样点。</summary>
    /// <param name="options">等待与读取样本的超时及取消配置。</param>
    /// <returns>最新脉冲的 I/V 读数。</returns>
    SmuReading ReadPulseSample(CommandOptions? options = null);
}

/// <summary>支持硬件定时常规阶梯扫描或逐点脉冲扫描的源表通道。</summary>
public interface ISmuSweepChannel : ISmuChannel
{
    /// <summary>由仪器硬件定时器执行有限线性扫描（独占整机触发资源），读回全部测点并在返回前确认关断输出。</summary>
    /// <param name="settings">扫描起止值、点数（2~1,000,000）、点间隔、可选脉宽、采样及触发同步配置。</param>
    /// <param name="options">整次扫描与读回的超时及取消配置。</param>
    /// <returns>按触发顺序排列的扫描测点列表，点数与 <see cref="SmuSweepSettings.PointCount"/> 一致。</returns>
    IReadOnlyList<SmuSweepPoint> RunSweep(SmuSweepSettings settings, CommandOptions? options = null);
}

/// <summary>具备专用快沿电流脉冲硬件（例如 2601B-PULSE Pulser）的通道。</summary>
public interface ISmuFastPulseChannel : ISmuChannel
{
    /// <summary>使用专用硬件电流脉冲发生器执行有限扫描并读回脉内 I/V 采样，返回前确认关断输出。</summary>
    /// <param name="settings">快沿电流起止值、脉冲数、硬件脉宽、周期、专用量程、Sense/Force 保护、脉内积分窗口与触发配置。</param>
    /// <param name="options">整次硬件扫描与读回的超时及取消配置。</param>
    /// <returns>按脉冲顺序排列的设定值与 I/V 读数列表。</returns>
    IReadOnlyList<SmuSweepPoint> RunFastPulseSweep(SmuFastPulseSettings settings, CommandOptions? options = null);
}

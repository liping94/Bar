using System.Reflection;
using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;
using Instrument.Implements;
using Instrument.Interfaces;

namespace Instrument.Models;

/// <summary>描述源表（SMU）型号的硬件通道数、通信方式与通道能力支持情况，供外部程序查询和界面校验。</summary>
public sealed record SourceMeterCapabilities
{
    /// <summary>枚举型号标识。</summary>
    public SourceMeterModel Model { get; init; }
    /// <summary>稳定型号 ID，例如 <c>keithley.2602b</c>。</summary>
    public string ModelId { get; init; } = "";
    /// <summary>型号显示名称。</summary>
    public string DisplayName { get; init; } = "";
    /// <summary>设备已确认的物理通道数。</summary>
    public int PhysicalChannelCount { get; init; }
    /// <summary>该型号支持的物理通信接口。</summary>
    public IReadOnlyList<InstrumentConnectionMode> SupportedConnectionModes { get; init; } = Array.Empty<InstrumentConnectionMode>();
    /// <summary>是否支持直流保持输出（<see cref="IDcSourceChannel"/>）。</summary>
    public bool SupportsDcSource { get; init; }
    /// <summary>是否支持单点 I/V 采样（<see cref="ISmuPointMeasurementChannel"/>）。</summary>
    public bool SupportsPointMeasurement { get; init; }
    /// <summary>是否支持常规 TSP 重复脉冲输出（<see cref="IPulsedSourceChannel"/>）。</summary>
    public bool SupportsPulseOutput { get; init; }
    /// <summary>是否支持硬件定时有限阶梯/脉冲扫描（<see cref="ISmuSweepChannel"/>）。</summary>
    public bool SupportsSweep { get; init; }
    /// <summary>是否支持 2601B-PULSE 专用快沿电流脉冲硬件扫描（<see cref="ISmuFastPulseChannel"/>）。</summary>
    public bool SupportsFastPulseSweep { get; init; }
    /// <summary>该系列通道源测协议是否已全部接入。为 false 时仅支持通道身份与原始命令。</summary>
    public bool ChannelProtocolImplemented { get; init; }

    /// <summary>从驱动类型上的 <see cref="HardwareModelAttribute"/> 读取型号 ID、显示名、通道数与连接方式，避免重复声明。</summary>
    internal static SourceMeterCapabilities ForDriver<TDriver>(SourceMeterModel model)
        where TDriver : SourceMeter
    {
        var driverType = typeof(TDriver);
        var metadata = driverType.GetCustomAttribute<HardwareModelAttribute>(false)
            ?? throw new InvalidOperationException($"驱动 {driverType.Name} 缺少 HardwareModelAttribute 声明。");
        return new SourceMeterCapabilities
        {
            Model = model,
            ModelId = metadata.Id,
            DisplayName = metadata.DisplayName,
            PhysicalChannelCount = metadata.PhysicalChannelCount,
            SupportedConnectionModes = InstrumentConnectionCapabilities.GetSupportedModes(driverType)
        };
    }
}

/// <summary>描述数字万用表（DMM）型号的通信接口、量程限制与触发数字化采集能力。</summary>
public sealed record DigitalMultimeterCapabilities
{
    /// <summary>枚举型号标识。</summary>
    public DigitalMultimeterModel Model { get; init; }
    /// <summary>稳定型号 ID，例如 <c>keithley.dmm6500</c>。</summary>
    public string ModelId { get; init; } = "";
    /// <summary>型号显示名称。</summary>
    public string DisplayName { get; init; } = "";
    /// <summary>该型号支持的物理通信接口。</summary>
    public IReadOnlyList<InstrumentConnectionMode> SupportedConnectionModes { get; init; } = Array.Empty<InstrumentConnectionMode>();
    /// <summary>驱动限制的最大直流与数字化电流量程（A）；为 null 表示不额外拦截，由设备校验档位。</summary>
    public double? MaximumCurrentRangeAmps { get; init; }
    /// <summary>是否实现 <see cref="ITriggeredDigitizer"/> 外部触发数字化采集能力。</summary>
    public bool SupportsTriggeredDigitizer { get; init; }
    /// <summary>是否为双独立模块机箱（DMM7512）。</summary>
    public bool IsDualModuleChassis { get; init; }

    /// <summary>从驱动类型上的 <see cref="HardwareModelAttribute"/> 读取型号 ID、显示名与支持接口，避免重复声明。</summary>
    internal static DigitalMultimeterCapabilities ForDriver<TDriver>(DigitalMultimeterModel model)
        where TDriver : ScpiDigitalMultimeter
    {
        var driverType = typeof(TDriver);
        var metadata = driverType.GetCustomAttribute<HardwareModelAttribute>(false)
            ?? throw new InvalidOperationException($"驱动 {driverType.Name} 缺少 HardwareModelAttribute 声明。");
        return new DigitalMultimeterCapabilities
        {
            Model = model,
            ModelId = metadata.Id,
            DisplayName = metadata.DisplayName,
            SupportedConnectionModes = InstrumentConnectionCapabilities.GetSupportedModes(driverType)
        };
    }
}

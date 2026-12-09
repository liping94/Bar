using BarChip.Hardware.Core.Interfaces;

namespace Instrument.Implements;

/// <summary>Keithley Series 2600B 源表公共基类，统一 TSP 远控会话初始化与默认端口约定。</summary>
public abstract class Keithley2600BSourceMeterBase : SourceMeter
{
    /// <summary>Keithley 2600B 系列默认的 TCP Raw Socket 远控端口。</summary>
    public const int DefaultLanPort = 5025;

    /// <summary>Keithley 2600B 系列默认的 Dead Socket Termination（DST）端口，用于释放异常断连残留的僵死连接。</summary>
    public const int DefaultDeadSocketTerminationPort = 5030;

    /// <summary>使用已配置的连接初始化 Keithley 2600B 系列源表驱动。</summary>
    /// <param name="options">设备连接配置。</param>
    protected Keithley2600BSourceMeterBase(InstrumentOption options) : base(options) { }

    /// <inheritdoc />
    protected override void PrepareSessionCore()
    {
        // 关闭 TSP 交互提示符与自动错误输出，避免残留终端模式污染 *IDN? 或测量响应帧。
        Execute("localnode.prompts = 0");
        Execute("localnode.showerrors = 0");
    }
}

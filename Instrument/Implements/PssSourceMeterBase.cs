using BarChip.Hardware.Core.Interfaces;

namespace Instrument.Implements;

/// <summary>PSS13 系列共享入口；具体型号的通道布局和指令须按手册接入。</summary>
public abstract class PssSourceMeterBase : SourceMeter
{
    // 按手册确认后，由具体型号构造实际通道，系列层不固定通道数量。
    public PssSourceMeterBase(InstrumentOption options): base(options)
    {
       
    }
}
      
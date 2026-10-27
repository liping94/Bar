namespace Instrument.Models;

public class DirectCurOutPulseOption
{
    /// <summary>
    /// 直流输出电流。
    /// </summary>
    public double DcCurVal { get; set; }

    /// <summary>
    /// 电压保护上限。
    /// </summary>
    public double VoltageLimit { get; set; }

    /// <summary>
    /// 脉冲宽度。
    /// </summary>
    public double PulseWidth { get; set; }

    /// <summary>
    /// 脉冲周期。
    /// </summary>
    public double PulsePeriod { get; set; }

    /// <summary>
    /// 以电源周期数表示的积分时间。
    /// </summary>
    public double Nplc { get; set; } = 0.002d;

    /// <summary>
    /// 脉冲输出模式。
    /// </summary>
    public bool PulseMode { get; set; } = false;

    /// <summary>
    /// 触发关闭设置。
    /// </summary>
    public List<int> TriggerOff { get; set; } = [];

    /// <summary>
    /// 触发输出设置。
    /// </summary>
    public List<int> TriggerOut { get; set; } = [];

    /// <summary>
    /// 源输出定时器编号。
    /// </summary>
    public int SourceTimerIndex { get; set; }

    /// <summary>
    /// 测量定时器编号。
    /// </summary>
    public int MeasureTimerIndex { get; set; }
    
    /// <summary>
    /// 结束脉冲使用的定时器编号。
    /// </summary>
    public int EndPulseTimerIndex { get; set; }
}
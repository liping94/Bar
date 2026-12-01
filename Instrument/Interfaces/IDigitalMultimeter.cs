using BarChip.Hardware.Core.Interfaces;

namespace Instrument.Interfaces;

/// <summary>
/// 数字万用表的基础直流测量能力。
/// </summary>
public interface IDigitalMultimeter : IInstrument
{
    /// <summary>
    /// 测量直流电压。
    /// </summary>
    /// <param name="range">档位或数值范围。</param>
    /// <param name="nplc">以电源周期数表示的积分时间。</param>
    /// <returns>带有测量功能、数值、单位和时间的测量结果。</returns>
    Measurement MeasureDcVoltage(double? range = null, double? nplc = null);

    /// <summary>
    /// 测量直流电流。
    /// </summary>
    /// <param name="range">档位或数值范围。</param>
    /// <param name="nplc">以电源周期数表示的积分时间。</param>
    /// <returns>带有测量功能、数值、单位和时间的测量结果。</returns>
    Measurement MeasureDcCurrent(double? range = null, double? nplc = null);

    /// <summary>
    /// 测量二线电阻。
    /// </summary>
    /// <param name="range">档位或数值范围。</param>
    /// <param name="nplc">以电源周期数表示的积分时间。</param>
    /// <returns>带有测量功能、数值、单位和时间的测量结果。</returns>
    Measurement MeasureResistance(double? range = null, double? nplc = null);

    /// <summary>
    /// 测量四线电阻。
    /// </summary>
    /// <param name="range">档位或数值范围。</param>
    /// <param name="nplc">以电源周期数表示的积分时间。</param>
    /// <returns>带有测量功能、数值、单位和时间的测量结果。</returns>
    Measurement MeasureFourWireResistance(double? range = null, double? nplc = null);

    /// <summary>
    /// 获取 SCPI 错误队列中的下一条错误。
    /// </summary>
    /// <returns>仪器错误队列中的下一条错误。</returns>
    InstrumentError GetNextError();
}

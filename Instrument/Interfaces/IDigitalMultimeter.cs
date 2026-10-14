namespace Instrument.Interfaces;

/// <summary>
/// 数字万用表的基础直流测量能力。
/// </summary>
public interface IDigitalMultimeter : IInstrument
{
    /// <summary>
    /// 测量直流电压。
    /// </summary>
    Measurement MeasureDcVoltage(double? range = null, double? nplc = null);

    /// <summary>
    /// 测量直流电流。
    /// </summary>
    Measurement MeasureDcCurrent(double? range = null, double? nplc = null);

    /// <summary>
    /// 测量二线电阻。
    /// </summary>
    Measurement MeasureResistance(double? range = null, double? nplc = null);

    /// <summary>
    /// 测量四线电阻。
    /// </summary>
    Measurement MeasureFourWireResistance(double? range = null, double? nplc = null);

    /// <summary>
    /// 获取 SCPI 错误队列中的下一条错误。
    /// </summary>
    InstrumentError GetNextError();
}

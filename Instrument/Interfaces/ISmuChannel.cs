using System.Transactions;
using Instrument.Models;

namespace Instrument.Interfaces;

/// <summary>
/// SMU 通道的基础接口。
/// </summary>
public interface ISmuChannel
{
    /// <summary>
    /// 获取通道的逻辑名称，例如 a 或 b。
    /// </summary>
    string Name { get; }

    /// <summary>
    /// 读取信息
    /// </summary>
    /// <returns></returns>
    string Read();

    string Query(string command);
}

/// <summary>
/// SMU 通道的基础源测量能力。
/// </summary>
public interface IScpiSmuChannel : ISmuChannel
{
    /// <summary>
    /// 测量延时
    /// </summary>
    double MeasurementDelay { get; set; }
}

/// <summary>
/// 支持 TSP 的 SMU 通道扩展接口。
/// </summary>
public interface ITspSmuChannel : IScpiSmuChannel
{
    string TspName { get; }

    /// <summary>
    /// 测量暗电流
    /// </summary>
    /// <param name="autoRange">源自动档</param>
    /// <param name="srRange">源量程</param>
    /// <param name="srLevel">源输出</param>
    /// <param name="srDelay">源延时</param>
    /// <param name="msAutoRange">测量自动挡</param>
    /// <param name="msRange">测量量程</param>
    /// <param name="msSenseMode">测量 二线、四线</param>
    /// <param name="msCount">测量数</param>
    /// <param name="msDelay">测量延时</param>
    /// <param name="msNplc">测量积分</param>
    /// <param name="delay">测量主动等待延时</param>
    /// <returns></returns>
    double DarkTest(bool autoRange, double srRange, double srLevel, double srDelay, bool msAutoRange, double msRange,
        int msSenseMode, int msCount, int msDelay, double msNplc, int delay);

    /// <summary>
    /// 关闭扫描
    /// </summary>
    /// <returns></returns>
    void CloseScan();

    /// <summary>
    /// 读取通道直流电压和电流
    /// </summary>
    /// <param name="voltage">直流电压</param>
    /// <param name="cur">电流限值</param>
    /// <returns></returns>
    string DirectTestDataPulse(ref double voltage, ref double cur);

    /// <summary>
    /// 读取通道直流电压和电流
    /// </summary>
    /// <param name="voltage">直流电压</param>
    /// <param name="cur">电流限值</param>
    /// <returns></returns>
    string DirectTestDataContinue(ref double voltage, ref double cur);

    /// <summary>
    /// 快速脉冲模式连续配置
    /// </summary>
    void PulseScanConfig();

    void DisableOutput();

    /// <summary>
    /// 发散角测试，快速连续脉冲模式配置
    /// </summary>
    /// <param name="port"></param>
    void PulseConfigDiv(int port);

    /// <summary>
    /// 发散角 连续脉冲/直流模式配置
    /// </summary>
    /// <param name="stop">终点电流</param>
    /// <param name="pulseWidth"></param>
    /// <param name="pulsePeriod"></param>
    /// <param name="pointCount"></param>
    /// <param name="msRangeV"></param>
    /// <param name="ioPort"></param>
    /// <param name="senseMode"></param>
    /// <param name="nplc"></param>
    void PulseConfigDivScan(double stop, double pulseWidth, double pulsePeriod, int pointCount, double msRangeV,
        int ioPort, int senseMode = 0, double nplc = 0.001);

    /// <summary>
    /// 脉冲扫描 脉宽小于150us专用，启用快速模式
    /// </summary>
    /// <param name="start"></param>
    /// <param name="stop"></param>
    /// <param name="pulseWidth"></param>
    /// <param name="pulsePeriod"></param>
    /// <param name="pointCount"></param>
    /// <param name="rangeV"></param>
    /// <param name="triggerIo"></param>
    /// <param name="triggerIm"></param>
    /// <param name="triggerEa"></param>
    /// <param name="triggerPulseWidth"></param>
    void PulseScanTest(double start, double stop, double pulseWidth, double pulsePeriod, int pointCount, double rangeV, 
        int triggerIo = 1, int triggerIm = 2, int triggerEa = 3, double triggerPulseWidth = 0.000001);

    /// <summary>
    /// 快速连续脉冲模式测试
    /// </summary>
    /// <param name="start"></param>
    /// <param name="stop"></param>
    /// <param name="pulseWidth"></param>
    /// <param name="pulsePeriod"></param>
    /// <param name="pointCount"></param>
    /// <param name="msRangeW"></param>
    /// <param name="msRangeV"></param>
    /// <param name="poOffsetVol"></param>
    /// <param name="voltLimit"></param>
    /// <param name="triggerIo"></param>
    /// <param name="triggerIm"></param>
    /// <param name="triggerPulseWidth"></param>
    void PulseScanFastTest(double start, double stop, double pulseWidth, double pulsePeriod, int pointCount,double msRangeW,double msRangeV,double poOffsetVol,double voltLimit,int triggerIo = 1,int triggerIm = 2,double triggerPulseWidth = 0.00001d);

    
    /// <summary>
    /// 定脉冲输出
    /// </summary>
    /// <param name="options"></param>
    void DirectCurOutPulseOrDc(DirectCurOutPulseOption options);
}
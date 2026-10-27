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
    /// <returns>读取到的设备响应文本。</returns>
    string Read();

    /// <summary>
    /// 发送查询并返回匹配的结果。
    /// </summary>
    /// <param name="command">执行命令。</param>
    /// <returns>与查询命令对应的响应文本。</returns>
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
    /// <summary>
    /// TSP 脚本中的通道名称。
    /// </summary>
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
    /// <returns>通道读取到的暗电流测量值。</returns>
    double DarkTest(bool autoRange, double srRange, double srLevel, double srDelay, bool msAutoRange, double msRange,
        int msSenseMode, int msCount, int msDelay, double msNplc, int delay);

    /// <summary>
    /// 关闭扫描
    /// </summary>
    void CloseScan();

    /// <summary>
    /// 读取通道直流电压和电流
    /// </summary>
    /// <param name="voltage">直流电压</param>
    /// <param name="cur">电流限值</param>
    /// <returns>仪器返回的脉冲测量原始数据文本。</returns>
    string DirectTestDataPulse(ref double voltage, ref double cur);

    /// <summary>
    /// 读取通道直流电压和电流
    /// </summary>
    /// <param name="voltage">直流电压</param>
    /// <param name="cur">电流限值</param>
    /// <returns>仪器返回的连续测量原始数据文本。</returns>
    string DirectTestDataContinue(ref double voltage, ref double cur);

    /// <summary>
    /// 快速脉冲模式连续配置
    /// </summary>
    void PulseScanConfig();

    /// <summary>
    /// 关闭源表通道的电压或电流输出。
    /// </summary>
    void DisableOutput();

    /// <summary>
    /// 发散角测试，快速连续脉冲模式配置
    /// </summary>
    /// <param name="port">通信端口。</param>
    void PulseConfigDiv(int port);

    /// <summary>
    /// 发散角 连续脉冲/直流模式配置
    /// </summary>
    /// <param name="stop">终点电流</param>
    /// <param name="pulseWidth">脉冲宽度。</param>
    /// <param name="pulsePeriod">脉冲周期。</param>
    /// <param name="pointCount">测量点数量。</param>
    /// <param name="msRangeV">电压测量量程。</param>
    /// <param name="ioPort">输入输出端口号。</param>
    /// <param name="senseMode">测量接线方式。</param>
    /// <param name="nplc">以电源周期数表示的积分时间。</param>
    void PulseConfigDivScan(double stop, double pulseWidth, double pulsePeriod, int pointCount, double msRangeV,
        int ioPort, int senseMode = 0, double nplc = 0.001);

    /// <summary>
    /// 脉冲扫描 脉宽小于150us专用，启用快速模式
    /// </summary>
    /// <param name="start">起始值。</param>
    /// <param name="stop">停止运行。</param>
    /// <param name="pulseWidth">脉冲宽度。</param>
    /// <param name="pulsePeriod">脉冲周期。</param>
    /// <param name="pointCount">测量点数量。</param>
    /// <param name="rangeV">电压量程。</param>
    /// <param name="triggerIo">输入输出触发编号。</param>
    /// <param name="triggerIm">电流测量触发编号。</param>
    /// <param name="triggerEa">EA 测量触发编号。</param>
    /// <param name="triggerPulseWidth">触发脉冲宽度。</param>
    void PulseScanTest(double start, double stop, double pulseWidth, double pulsePeriod, int pointCount, double rangeV, 
        int triggerIo = 1, int triggerIm = 2, int triggerEa = 3, double triggerPulseWidth = 0.000001);

    /// <summary>
    /// 快速连续脉冲模式测试
    /// </summary>
    /// <param name="start">起始值。</param>
    /// <param name="stop">停止运行。</param>
    /// <param name="pulseWidth">脉冲宽度。</param>
    /// <param name="pulsePeriod">脉冲周期。</param>
    /// <param name="pointCount">测量点数量。</param>
    /// <param name="msRangeW">光功率测量量程。</param>
    /// <param name="msRangeV">电压测量量程。</param>
    /// <param name="poOffsetVol">光功率测量使用的偏置电压。</param>
    /// <param name="voltLimit">电压保护上限。</param>
    /// <param name="triggerIo">输入输出触发编号。</param>
    /// <param name="triggerIm">电流测量触发编号。</param>
    /// <param name="triggerPulseWidth">触发脉冲宽度。</param>
    void PulseScanFastTest(double start, double stop, double pulseWidth, double pulsePeriod, int pointCount,double msRangeW,double msRangeV,double poOffsetVol,double voltLimit,int triggerIo = 1,int triggerIm = 2,double triggerPulseWidth = 0.00001d);

    
    /// <summary>
    /// 定脉冲输出
    /// </summary>
    /// <param name="options">配置选项。</param>
    void DirectCurOutPulseOrDc(DirectCurOutPulseOption options);
}
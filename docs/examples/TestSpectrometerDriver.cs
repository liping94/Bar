using BarChip.Common.Models;
using BarChip.Hardware;
using Instrument.Interfaces;
using Spectrometer.Interfaces;
using Spectrometer.Models;

namespace BarChip.DeviceExamples;

/// <summary>仅用于测试接入链路，TEST:READ? 不是任何真实光谱仪的协议。</summary>
public sealed class ExampleSpectrumDriver(ICommunication connection) : ISpectrometer
{
    public static void RegisterForTests(HardwareDriverRegistry registry)
        => registry.RegisterSpectrometer("TestSpectrum", (context, token) =>
        {
            token.ThrowIfCancellationRequested();
            return new ValueTask<ISpectrometer>(new ExampleSpectrumDriver(context.Connection));
        });

    // 创建时已注入已打开的连接，禁止通过旧初始化入口重新建立连接。
    public Task<bool> InitAsync(SpectrometerOptions options)
        => throw new NotSupportedException("通过运行服务创建驱动，不应再次初始化连接。");

    public Task<bool> GetOsaSourceData(uint dataLength, double[] osaWave, double[] osaPoData, ref string error)
    {
        if (dataLength > osaWave.Length || dataLength > osaPoData.Length)
        { error = "目标数组长度不足。"; return Task.FromResult(false); }
        connection.Query("TEST:READ?");
        for (var i = 0; i < dataLength; i++) { osaWave[i] = 900 + i; osaPoData[i] = i; }
        return Task.FromResult(true);
    }

    public IAsyncEnumerable<OsaPoint> CalcOsaData(IEnumerable<SimpleConditionItem> conditions)
        => throw new NotSupportedException("此示例只演示原始数据读取的接入，未实现光谱计算算法。");

    public void Disconnect() => connection.Dispose();
}

using BarChip.Hardware.Abstractions;
using FlowEngine;

namespace BarChip.DeviceExamples;

// 这些示例由测试项目编译，不自动加入生产 Action 目录。
[FlowAction("example.source.identity", "读取源表标识", Display = "读取当前工位源表标识，不设置输出。", SupportsScript = true)]
public sealed class SourceIdentityAction(IStationHardware hardware) : IFlowAction
{
    public string Name => "读取源表标识";
    public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        using var devices = await hardware.AcquireAsync(context,
            new[] { new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu1") }, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        context.Log(devices.GetSourceMeter("smu1").Commands.Query("*IDN?"));
    }
}

[FlowAction("example.spectrum.read", "读取光谱数据", Display = "读取当前工位光谱仪原始数据，需要已注册的真实驱动。", SupportsScript = true)]
public sealed class SpectrumReadAction(IStationHardware hardware) : IFlowAction
{
    public string Name => "读取光谱数据";
    [FlowParameter("数据点数", DefaultValue = 1001, Minimum = 1, Maximum = 100000, Required = true)]
    public int PointCount { get; set; } = 1001;

    public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        using var devices = await hardware.AcquireAsync(context,
            new[] { new StationDeviceRequest(StationDeviceKinds.Spectrometer, "osa1") }, cancellationToken);
        await ReadAsync(devices, context, PointCount, cancellationToken);
    }

    internal static async Task ReadAsync(IStationDevicesLease devices, IProcessContext context, int count, CancellationToken token)
    {
        await context.WaitIfPausedAsync(token);
        token.ThrowIfCancellationRequested();
        var wavelength = new double[count];
        var power = new double[count];
        var error = "";
        // 现有驱动接口没有取消参数：等待驱动完成后再释放使用权，不能提前让下一个流程使用设备。
        var success = await devices.GetSpectrometer("osa1").GetOsaSourceData((uint)count, wavelength, power, ref error);
        token.ThrowIfCancellationRequested();
        if (!success) throw new InvalidOperationException($"光谱数据读取失败：{error}");
        context.GetData<SpectrumData>().Wavelength = wavelength;
        context.GetData<SpectrumData>().Power = power;
        context.Log($"已读取 {count} 个光谱数据点。");
    }
}

public sealed class SpectrumData
{
    public double[] Wavelength { get; set; } = Array.Empty<double>();
    public double[] Power { get; set; } = Array.Empty<double>();
}

[FlowAction("example.devices.read", "联合读取设备", Display = "一次申请源表和光谱仪，在同一独占范围内读取数据。", SupportsScript = true)]
public sealed class CombinedReadAction(IStationHardware hardware) : IFlowAction
{
    public string Name => "联合读取设备";
    public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        using var devices = await hardware.AcquireAsync(context,
            new[] { new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu1"),
                new StationDeviceRequest(StationDeviceKinds.Spectrometer, "osa1") }, cancellationToken);
        context.Log(devices.GetSourceMeter("smu1").Commands.Query("*IDN?"));
        await SpectrumReadAction.ReadAsync(devices, context, 4, cancellationToken);
    }
}

// 请求/响应仅为本地回显测试协议。接入真实服务器时替换为其业务 DTO。
public sealed class MotionEchoMessage
{
    public int Sequence { get; set; }
}

[FlowAction("example.motion.echo", "运控通信示例", Display = "仅用于本地模拟服务器，展示当前工位运控客户端的获取方式。", SupportsScript = true)]
public sealed class MotionEchoAction(IStationHardware hardware) : IFlowAction
{
    public string Name => "运控通信示例";
    public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        using var devices = await hardware.AcquireAsync(context,
            new[] { new StationDeviceRequest(StationDeviceKinds.MotionController, "motion1") }, cancellationToken);
        var response = await devices.GetMotionController("motion1").SendAndWaitAsync<MotionEchoMessage, MotionEchoMessage>(
            new MotionEchoMessage { Sequence = 1 }, cancellationToken: cancellationToken);
        context.Log($"运控响应：{response.Sequence}");
    }
}

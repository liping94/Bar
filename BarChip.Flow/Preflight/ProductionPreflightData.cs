using BarChip.Flow.Runtime;
using FlowEngine;

namespace BarChip.Flow.Preflight;

/// <summary>总流程专用的数据。每次启动和试运行各自持有一份。</summary>
public sealed class ProductionPreflightData(IReadOnlyList<IStationRuntimeSettings> stations)
{
    /// <summary>本次参与的工位快照，由宿主在执行前捕获，动作按只读约定使用。</summary>
    public IReadOnlyList<IStationRuntimeSettings> Stations { get; } = stations;
    internal string? ConditionFailure { get; private set; }

    /// <summary>向当前节点选择条件不满足出口，并为启动界面保留原因。</summary>
    public void Reject(IProcessContext context, string reason)
    {
        ConditionFailure ??= reason;
        context.Log(reason, FlowLogLevel.Warning);
        context.SelectOutput(FlowOutput.ConditionNotMet);
    }
}

/// <summary>预检使用的只读设备能力。</summary>
public interface IPreflightDevices
{
    bool IsConnected(Guid deviceId);
    /// <summary>读取实际温度。没有已连接的温控器时返回空值，读取故障由驱动抛出。</summary>
    Task<double?> ReadTemperatureAsync(Guid stationId, CancellationToken cancellationToken);
}

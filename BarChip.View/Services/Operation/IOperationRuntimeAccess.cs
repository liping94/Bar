using BarChip.Flow.Operation;

namespace BarChip.View.Services.Operation;

/// <summary>创建应用内的工位运行会话。</summary>
public interface IOperationRuntimeAccess
{
    /// <summary>从当前应用配置捕获指定工位的独立运行快照。</summary>
    Task<OperationRuntimeSession> OpenCurrentStationAsync(Guid stationId,
        CancellationToken cancellationToken = default);

    /// <summary>从本次生产运行数据打开会话。</summary>
    OperationRuntimeSession OpenRun(OperationRunData run);
}

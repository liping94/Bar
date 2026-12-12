using BarChip.Flow.Operation;
using BarChip.Hardware.Abstractions;
using BarChip.View.Conditions;
using BarChip.View.Store;
using System.Windows;
using System.Windows.Threading;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Services.Operation;

/// <summary>基于应用配置或生产运行快照创建工位运行会话。</summary>
public sealed class OperationRuntimeAccess(AppContext context, IStationHardware hardware) : IOperationRuntimeAccess
{
    public async Task<OperationRuntimeSession> OpenCurrentStationAsync(Guid stationId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(hardware);
        await context.InitParam.WaitAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        ProcessCondition CapturePlan()
        {
            if (context.Condition is null)
                throw new InvalidOperationException("当前尚未加载测试计划。");
            return context.CaptureRuntimeCondition(useSavedChipCount: true);
        }

        var dispatcher = Application.Current?.Dispatcher;
        var plan = dispatcher is null || dispatcher.CheckAccess()
            ? CapturePlan()
            : await dispatcher.InvokeAsync(CapturePlan, DispatcherPriority.DataBind, cancellationToken);
        plan.MachineTestSettings = await context.MachineTestSettingsStore.ReadAsync(cancellationToken);
        var station = plan.StationConditions.SingleOrDefault(item => item.Id == stationId)
            ?? throw new InvalidOperationException($"测试计划中不存在工位 {stationId}。");
        station.PrepareForRun();

        var snapshot = new OperationRuntimeSnapshot(plan, plan.MachineTestSettings, station);
        return new OperationRuntimeSession(snapshot, null, hardware);
    }

    public OperationRuntimeSession OpenRun(OperationRunData run)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(hardware);
        var snapshot = run.Runtime
            ?? throw new InvalidOperationException("运行数据未包含宿主捕获的运行参数快照。");
        if (snapshot.Station.StationId != run.StationId)
            throw new InvalidOperationException("运行参数快照与运行数据的工位不一致。");
        return new OperationRuntimeSession(snapshot, run, hardware);
    }
}

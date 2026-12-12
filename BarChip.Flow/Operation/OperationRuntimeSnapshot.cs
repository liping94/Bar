using BarChip.Common.Models;

namespace BarChip.Flow.Operation;

/// <summary>一次运行使用的公共计划、机台设置和工位设置快照。</summary>
public sealed class OperationRuntimeSnapshot
{
    public OperationRuntimeSnapshot(ITestPlanSettings plan, MachineTestSettings machine,
        IOperationStationSettings station)
    {
        Plan = plan ?? throw new ArgumentNullException(nameof(plan));
        Machine = machine ?? throw new ArgumentNullException(nameof(machine));
        Station = station ?? throw new ArgumentNullException(nameof(station));
    }

    public ITestPlanSettings Plan { get; }
    public MachineTestSettings Machine { get; }
    public IOperationStationSettings Station { get; }
    public StationTestSettings Settings => Station.TestSettings;
}

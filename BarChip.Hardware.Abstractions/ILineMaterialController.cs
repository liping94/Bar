namespace BarChip.Hardware.Abstractions;

/// <summary>同一根 Bar 的物料身份和本次生产轮次；槽位号和行列号对应源料盒。</summary>
public readonly record struct LineMaterial(Guid BarId, Guid TestRunId, string Magazine, int SlotNumber)
{
    /// <summary>Bar 在源料盒中的行列号，从左上角按 1 起算。</summary>
    public (int Row, int Column)? MagazinePosition { get; init; }
}

/// <summary>由现场驱动实现依次测试的上下料和工位交接，取消时需等待已发出的设备指令退出。</summary>
public interface ILineMaterialController
{
    /// <summary>开始新一批前确认参与工位均已清空，且上一批的搬运已结束。</summary>
    Task PrepareAsync(IReadOnlyList<Guid> stations, CancellationToken cancellationToken);

    /// <summary>等待指定工位实际腾空并允许接料。</summary>
    Task WaitCanReceiveAsync(Guid stationId, CancellationToken cancellationToken);

    /// <summary>申请从料盒上料，在对应 Bar 于首工位到位后完成。</summary>
    Task LoadAsync(LineMaterial material, Guid stationId, CancellationToken cancellationToken);

    /// <summary>
    /// 搬出后确认源工位腾空时调用 sourceCleared，在对应 Bar 于目标工位到位后完成。
    /// 回调必须在本次调用完成前发出；驱动负责共享搬运机构的联锁和指令仲裁。
    /// </summary>
    Task TransferAsync(LineMaterial material, Guid sourceId, Guid targetId, Action sourceCleared,
        CancellationToken cancellationToken);

    /// <summary>申请末工位下料，在设备确认物料移出后完成。</summary>
    Task UnloadAsync(LineMaterial material, Guid stationId, CancellationToken cancellationToken);
}

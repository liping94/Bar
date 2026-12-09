using BarChip.Flow.Operation;
using BarChip.View.Models;

namespace BarChip.View.Services.Operation;

/// <summary>
/// 单颗芯片在指定工位当轮测试完成时的曲线与配置快照。
/// </summary>
public sealed record OperationChipCurveSnapshot(
    Guid BarId,
    Guid StationId,
    Guid TestRunId,
    int ChipNumber,
    IReadOnlyDictionary<string, IReadOnlyList<OperationCurveSeries>> Curves,
    IReadOnlyDictionary<string, OperationChartProgress> ChartProgress,
    IReadOnlyDictionary<string, PlotTypeDefinition>? PlotConfigurations);

/// <summary>
/// 仅在内存中保存当前测试轮次的芯片曲线快照，新一轮开始时按作用域清理。
/// </summary>
internal sealed class OperationRoundCurveStore
{
    private readonly Dictionary<(Guid BarId, int ChipNumber, Guid StationId), OperationChipCurveSnapshot> _snapshots = new();
    private readonly Dictionary<Guid, IReadOnlyDictionary<string, PlotTypeDefinition>> _stationConfigs = new();

    /// <summary>
    /// 开始指定工位的新一轮测试：清除该工位上一轮曲线并记录本轮冻结的曲线配置快照。
    /// </summary>
    public void BeginStationRound(Guid stationId, IReadOnlyDictionary<string, PlotTypeDefinition> plotConfigurations)
    {
        ClearStation(stationId);
        _stationConfigs[stationId] = plotConfigurations;
    }

    /// <summary>清空整轮所有工位和 Bar 的曲线缓存。</summary>
    public void ClearAll()
    {
        _snapshots.Clear();
        _stationConfigs.Clear();
    }

    /// <summary>仅清除指定工位的曲线缓存（用于独立模式单工位重启）。</summary>
    public void ClearStation(Guid stationId)
    {
        foreach (var key in _snapshots.Keys.Where(k => k.StationId == stationId).ToArray())
            _snapshots.Remove(key);
        _stationConfigs.Remove(stationId);
    }

    /// <summary>保存一颗芯片在某工位完成的曲线快照。</summary>
    public void Save(OperationChipCurveSnapshot snapshot)
        => _snapshots[(snapshot.BarId, snapshot.ChipNumber, snapshot.StationId)] = snapshot;

    /// <summary>读取指定 Bar、Chip 和工位在当轮测试中的曲线快照。</summary>
    public bool TryGet(Guid barId, int chipNumber, Guid stationId, out OperationChipCurveSnapshot? snapshot)
        => _snapshots.TryGetValue((barId, chipNumber, stationId), out snapshot);

    /// <summary>获取指定工位本轮冻结的曲线配置字典。</summary>
    public IReadOnlyDictionary<string, PlotTypeDefinition>? GetStationConfigurations(Guid stationId)
        => _stationConfigs.GetValueOrDefault(stationId);
}

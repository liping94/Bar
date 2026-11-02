using BarChip.View.Enums;
using BarChip.View.ViewModels.Operation;

namespace BarChip.View.Services.Operation;

/// <summary>
/// 本次会话的 Bar、芯片和合格数量汇总。
/// </summary>
/// <param name="CompletedBars">已完成测试的 Bar 数量。</param>
/// <param name="TotalChips">已计入统计的芯片总数。</param>
/// <param name="OkChips">合格芯片数量。</param>
/// <param name="NgChips">不合格芯片数量。</param>
/// <param name="UnjudgedChips">尚无合格结论的芯片数量。</param>
public sealed record ProductionSummary(int CompletedBars, int TotalChips, int OkChips, int NgChips, int UnjudgedChips)
{
    /// <summary>
    /// 良率。
    /// </summary>
    public string Yield => OkChips + NgChips == 0 ? "—" : $"{100d * OkChips / (OkChips + NgChips):F1}%";
}

/// <summary>
/// 统计当前页面会话中的测试结果，不自动写入数据库。
/// </summary>
internal sealed class SessionProductionStatistics
{
    private readonly List<(OperationResultRowViewModel Row, Guid[] Expected)> _events = new();
    private readonly Dictionary<Guid, DateTimeOffset> _completed = new();

    /// <summary>
    /// 追加当前会话的测试结果。
    /// </summary>
    /// <param name="row">当前行。</param>
    /// <param name="expectedStations">预期存在的工位标识集合。</param>
    public void Append(OperationResultRowViewModel row, IEnumerable<Guid> expectedStations)
        => _events.Add((row, expectedStations.ToArray()));

    /// <summary>
    /// 将指定 Bar 标记为本次运行已完成。
    /// </summary>
    /// <param name="barId">Bar 的稳定标识。</param>
    /// <param name="time">当前记录的时间。</param>
    public void MarkBarCompleted(Guid barId, DateTimeOffset time) => _completed.TryAdd(barId, time);

    /// <summary>
    /// 发送查询并返回匹配的结果。
    /// </summary>
    /// <param name="start">起始值。</param>
    /// <param name="end">结束值。</param>
    /// <returns>异步返回本次会话在查询范围内的产量和良率统计。</returns>
    public Task<ProductionSummary> QueryAsync(DateTimeOffset start, DateTimeOffset end)
    {
        if (end <= start) throw new ArgumentException(Language.LangService.Instance.GetValue("UiStatisticsEndTimeMustBeLaterThanStartTime"));
        var grouped = _events.Where(e => e.Row.Time >= start && e.Row.Time < end)
            .OrderBy(e => e.Row.Time).GroupBy(e => (e.Row.Bar.Id, e.Row.ChipNumber)).ToArray();
        var ok = 0; var ng = 0; var unjudged = 0;
        foreach (var group in grouped)
        {
            var last = group.Last();
            var stations = group.GroupBy(e => e.Row.StationId).ToDictionary(g => g.Key, g => g.Last().Row.Measurement.Passed);
            bool? passed = last.Row.Mode == OperationMode.Independent ? last.Row.Measurement.Passed :
                last.Expected.Length == 0 || last.Expected.Any(id => !stations.ContainsKey(id)) ? null :
                last.Expected.Any(id => stations[id] == false) ? false :
                last.Expected.All(id => stations[id] == true) ? true : null;
            if (passed == true) ok++; else if (passed == false) ng++; else unjudged++;
        }
        return Task.FromResult(new ProductionSummary(_completed.Values.Count(t => t >= start && t < end), grouped.Length, ok, ng, unjudged));
    }
}

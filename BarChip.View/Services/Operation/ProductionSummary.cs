namespace BarChip.View.Services.Operation;

/// <summary>
/// SQLite 查询得到的 Bar、芯片和合格数量展示汇总。
/// </summary>
/// <param name="CompletedBars">已完成测试的 Bar 数量。</param>
/// <param name="TotalChips">已计入统计的芯片总数。</param>
/// <param name="OkChips">合格芯片数量。</param>
/// <param name="NgChips">不合格芯片数量。</param>
/// <param name="UnjudgedChips">尚无合格结论的芯片数量。</param>
public sealed record ProductionSummary(int CompletedBars, int TotalChips, int OkChips, int NgChips, int UnjudgedChips)
{
    /// <summary>
    /// 已判定芯片的数值良率，供圆形进度条绑定。
    /// </summary>
    public double YieldPercent => OkChips + NgChips == 0 ? 0 : 100d * OkChips / (OkChips + NgChips);

    /// <summary>
    /// 良率。
    /// </summary>
    public string Yield => OkChips + NgChips == 0 ? "—" : $"{YieldPercent:F1}%";
}


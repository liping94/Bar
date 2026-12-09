using BarChip.Flow.Operation;

namespace BarChip.View.Services.Operation;

/// <summary>
/// OK 芯片按分档聚合后的界面展示项。
/// </summary>
public sealed record GradeYieldItem(
    string Key,
    int? GradeNumber,
    string Name,
    string Color,
    int Count,
    double PercentOfOk,
    double PercentOfTotal,
    bool IsUnbinned)
{
    /// <summary>带可选档位编号前缀的显示名称。</summary>
    public string DisplayName => GradeNumber is { } number ? $"{number:00} {Name}" : Name;

    /// <summary>占 OK 芯片数的百分比文本。</summary>
    public string PercentOfOkText => $"{PercentOfOk:F1}%";

    /// <summary>数量与占比的组合显示文本。</summary>
    public string CountSummary => $"{Count} ({PercentOfOk:F1}%)";
}

/// <summary>
/// SQLite 查询得到的 Bar、芯片、良率比例和 OK 分档展示汇总。
/// </summary>
public sealed record ProductionSummary(
    int CompletedBars,
    int TotalChips,
    int OkChips,
    int NgChips,
    int UnjudgedChips,
    IReadOnlyList<GradeYieldItem> OkGrades)
{
    private const string FallbackGradeColor = "#7A8699";

    public static readonly ProductionSummary Empty = new(0, 0, 0, 0, 0, []);

    /// <summary>已判定芯片总数（OK + NG）。</summary>
    public int JudgedChips => OkChips + NgChips;

    /// <summary>已判定芯片的 OK 百分比，供圆形进度条绑定。</summary>
    public double YieldPercent => JudgedChips == 0 ? 0 : 100d * OkChips / JudgedChips;

    /// <summary>已判定芯片的 NG 百分比。</summary>
    public double NgPercent => JudgedChips == 0 ? 0 : 100d * NgChips / JudgedChips;

    /// <summary>良率。</summary>
    public string Yield => JudgedChips == 0 ? "—" : $"{YieldPercent:F1}%";

    /// <summary>OK 占比文本。</summary>
    public string OkPercentText => JudgedChips == 0 ? "—" : $"{YieldPercent:F1}%";

    /// <summary>NG 占比文本。</summary>
    public string NgPercentText => JudgedChips == 0 ? "—" : $"{NgPercent:F1}%";

    /// <summary>OK 图例文本，同时展示数量和比例。</summary>
    public string OkLegendText => JudgedChips == 0 ? $"OK  {OkChips}" : $"OK  {OkChips} ({YieldPercent:F1}%)";

    /// <summary>NG 图例文本，同时展示数量和比例。</summary>
    public string NgLegendText => JudgedChips == 0 ? $"NG  {NgChips}" : $"NG  {NgChips} ({NgPercent:F1}%)";

    /// <summary>是否存在可展示的 OK 分档明细。</summary>
    public bool HasOkGrades => OkGrades.Count > 0;

    /// <summary>从后端统计结果构建界面展示汇总。</summary>
    public static ProductionSummary FromTotals(ProductionTotals totals)
    {
        var judged = totals.OkChips + totals.NgChips;
        var items = totals.OkGrades.Select(item => new GradeYieldItem(
            item.Key,
            item.GradeNumber,
            item.Name,
            string.IsNullOrWhiteSpace(item.Color) ? FallbackGradeColor : item.Color,
            item.Count,
            totals.OkChips == 0 ? 0 : 100d * item.Count / totals.OkChips,
            judged == 0 ? 0 : 100d * item.Count / judged,
            item.IsUnbinned)).ToArray();
        return new ProductionSummary(
            totals.CompletedBars,
            totals.TotalChips,
            totals.OkChips,
            totals.NgChips,
            totals.UnjudgedChips,
            items);
    }
}


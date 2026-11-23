using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using BarChip.Data.Abstractions;

namespace BarChip.Flow.Operation;

[Table("ProductionRoundSummaries")]
public sealed class ProductionRoundSummary
{
    [Key] public Guid Id { get; set; }
    public Guid BarId { get; set; }
    public Guid ScopeId { get; set; }
    [DatabaseIndex] public long StartedUtcTicks { get; set; }
    public bool Completed { get; set; }
    public bool Simulation { get; set; }
    public int Ok { get; set; }
    public int Ng { get; set; }
    public int Unjudged { get; set; }
}

public sealed record ProductionTotals(int CompletedBars, int TotalChips, int OkChips, int NgChips, int UnjudgedChips);

public sealed partial class ProductionResultStore
{
    /// <summary>只扫描小型汇总表，每个实物/独立工位采用最新完整轮次，避免读取曲线和历史配置。</summary>
    public async Task<ProductionTotals> QueryStatisticsAsync(DateTimeOffset start, DateTimeOffset end)
    {
        if (end <= start) throw new ArgumentException("结束时间必须晚于开始时间。");
        await InitializeAsync().ConfigureAwait(false);
        var from = start.UtcTicks; var to = end.UtcTicks;
        return await _database.ExecuteAsync(session =>
        {
            var latest = new Dictionary<(Guid, Guid), ProductionRoundSummary>();
            session.GetRepository<ProductionRoundSummary>().Visit(new QuerySpec<ProductionRoundSummary>
            {
                Predicate = r => !r.Simulation && r.StartedUtcTicks >= from && r.StartedUtcTicks < to,
                OrderBy = r => r.StartedUtcTicks
            }, row =>
            {
                var key = (row.BarId, row.ScopeId);
                if (!latest.TryGetValue(key, out var previous) || row.Completed || !previous.Completed) latest[key] = row;
            });
            var rows = latest.Values;
            return new ProductionTotals(rows.Count(r => r.Completed), rows.Sum(r => r.Ok + r.Ng + r.Unjudged), rows.Sum(r => r.Ok), rows.Sum(r => r.Ng), rows.Sum(r => r.Unjudged));
        }).ConfigureAwait(false);
    }
}

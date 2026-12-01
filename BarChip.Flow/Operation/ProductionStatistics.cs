using BarChip.Common.Models;
using BarChip.Data.Abstractions;

namespace BarChip.Flow.Operation;

public sealed record ProductionTotals(int CompletedBars, int TotalChips, int OkChips, int NgChips, int UnjudgedChips);

public sealed partial class ProductionResultStore
{
    /// <summary>从轮次计划及已提交结果计算产量和良率，每个实物与工位范围优先采用最新完整轮次。</summary>
    public async Task<ProductionTotals> QueryStatisticsAsync(DateTimeOffset start, DateTimeOffset end)
    {
        if (end <= start) throw new ArgumentException("结束时间必须晚于开始时间。");
        await InitializeAsync().ConfigureAwait(false);
        return await _database.ExecuteAsync(session =>
        {
            var latest = new Dictionary<(Guid BarId, Guid ScopeId), (Guid RunId, bool Completed, int ChipCount)>();
            session.GetRepository<BarTestRun>().Visit(new QuerySpec<BarTestRun>
            {
                Predicate = run => !run.Simulation && run.StartedAt >= start && run.StartedAt < end,
                OrderBy = run => run.StartedAt!
            }, run =>
            {
                var scopeId = run.ExpectedStations.Count == 1 && run.Independent != false
                    ? run.ExpectedStations[0].StationId : Guid.Empty;
                var key = (run.BarId, scopeId);
                var completed = run.State == BarTestRunState.Completed;
                if (!latest.TryGetValue(key, out var previous) || completed || !previous.Completed)
                    latest[key] = (run.Id, completed, run.ExpectedChips.Count);
            });

            // 只读取选中完整轮次的结果，部分复测保留原完整轮次的统计。
            var completedRuns = latest.Values.Where(run => run.Completed).Select(run => run.RunId).ToArray();
            var results = session.GetRepository<ResultItem>();
            var ok = 0;
            var ng = 0;
            foreach (var batch in completedRuns.Chunk(100))
            {
                var rows = results.Query(new QuerySpec<ResultItem> { Predicate = result => batch.Contains(result.TestRunId) });
                foreach (var chip in rows.GroupBy(result => (result.TestRunId, result.ChipNumber)))
                {
                    if (chip.Any(result => result.Passed == false)) ng++;
                    else if (chip.All(result => result.Passed == true)) ok++;
                }
            }
            var totalChips = latest.Values.Sum(run => run.ChipCount);
            return new ProductionTotals(completedRuns.Length, totalChips, ok, ng, totalChips - ok - ng);
        }).ConfigureAwait(false);
    }
}

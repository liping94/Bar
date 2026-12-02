using BarChip.Common.Models;
using BarChip.Data.Abstractions;

namespace BarChip.Flow.Operation;

public sealed record ProductionTotals(int CompletedBars, int TotalChips, int OkChips, int NgChips, int UnjudgedChips);

public sealed partial class ProductionResultStore
{
    /// <summary>按正式或模拟轮次统计产量和良率，每个实物与工位范围优先采用该类别的最新完整轮次。</summary>
    public async Task<ProductionTotals> QueryStatisticsAsync(DateTimeOffset start, DateTimeOffset end, bool simulation = false)
    {
        if (end <= start) throw new ArgumentException("结束时间必须晚于开始时间。");
        await InitializeAsync().ConfigureAwait(false);
        return await _database.ExecuteAsync(session =>
        {
            var latest = new Dictionary<(Guid BarId, Guid ScopeId), (Guid RunId, bool Completed, int ChipCount)>();
            session.GetRepository<BarTestRun>().Visit(new QuerySpec<BarTestRun>
            {
                Predicate = run => run.Simulation == simulation && run.StartedAt >= start && run.StartedAt < end,
                OrderBy = run => run.StartedAt!,
                SelectFields = run => new BarTestRun
                {
                    Id = run.Id,
                    BarId = run.BarId,
                    State = run.State,
                    Independent = run.Independent,
                    ExpectedChips = run.ExpectedChips,
                    ExpectedStations = run.ExpectedStations
                }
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
                // 只投影判定所需的字段，避免读入每颗芯片的测量 JSON。
                var rows = results.Query(new QuerySpec<ResultItem>
                {
                    Predicate = result => batch.Contains(result.TestRunId),
                    SelectFields = result => new ResultItem
                    {
                        TestRunId = result.TestRunId,
                        ChipNumber = result.ChipNumber,
                        Passed = result.Passed
                    }
                });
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

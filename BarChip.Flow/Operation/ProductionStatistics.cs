using BarChip.Common.Models;
using BarChip.Data.Abstractions;

namespace BarChip.Flow.Operation;

/// <summary>生产良率与产量查询条件。</summary>
public sealed record ProductionStatisticsFilter(
    DateTimeOffset Start,
    DateTimeOffset End,
    bool Simulation = false,
    string? BarNo = null);

/// <summary>OK 芯片按分档聚合的统计明细项。</summary>
public sealed record GradeYieldBreakdown(
    string Key,
    int? GradeNumber,
    string Name,
    string? Color,
    int Count,
    bool IsUnbinned = false);

public sealed record ProductionTotals(
    int CompletedBars,
    int TotalChips,
    int OkChips,
    int NgChips,
    int UnjudgedChips,
    IReadOnlyList<GradeYieldBreakdown> OkGrades);

public sealed partial class ProductionResultStore
{
    /// <summary>按日期、BarNo 和正式/模拟类别统计产量、良率及 OK 芯片的分档明细。</summary>
    public Task<ProductionTotals> QueryStatisticsAsync(
        DateTimeOffset start,
        DateTimeOffset end,
        bool simulation = false,
        string? barNo = null,
        CancellationToken cancellationToken = default)
        => QueryStatisticsAsync(new ProductionStatisticsFilter(start, end, simulation, barNo), cancellationToken);

    /// <summary>按正式或模拟轮次统计产量和良率，每个实物与工位范围优先采用该类别的最新完整轮次。</summary>
    public async Task<ProductionTotals> QueryStatisticsAsync(
        ProductionStatisticsFilter filter,
        CancellationToken cancellationToken = default)
    {
        if (filter.End <= filter.Start) throw new ArgumentException("结束时间必须晚于开始时间。");
        var start = filter.Start;
        var end = filter.End;
        var simulation = filter.Simulation;
        var barNoFilter = filter.BarNo?.Trim();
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
                    BarNo = run.BarNo,
                    State = run.State,
                    Independent = run.Independent,
                    ExpectedChips = run.ExpectedChips,
                    ExpectedStations = run.ExpectedStations
                }
            }, run =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                // QueryGuard 不支持表达式树内 string.Contains，因此投影 BarNo 后在流式遍历中做不区分大小写的包含匹配。
                if (!string.IsNullOrEmpty(barNoFilter)
                    && (string.IsNullOrEmpty(run.BarNo) || !run.BarNo.Contains(barNoFilter, StringComparison.OrdinalIgnoreCase)))
                    return;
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
            var gradeBuckets = new Dictionary<string, (int? GradeNumber, string Name, string? Color, int Count, bool IsUnbinned)>(StringComparer.Ordinal);
            foreach (var batch in completedRuns.Chunk(100))
            {
                cancellationToken.ThrowIfCancellationRequested();
                // 只投影判定和分档聚合所需的轻量字段，避免读入每颗芯片的测量曲线与点位载荷。
                var rows = results.Query(new QuerySpec<ResultItem>
                {
                    Predicate = result => batch.Contains(result.TestRunId),
                    SelectFields = result => new ResultItem
                    {
                        TestRunId = result.TestRunId,
                        ChipNumber = result.ChipNumber,
                        StationId = result.StationId,
                        StationName = result.StationName,
                        Passed = result.Passed,
                        Rank = result.Rank,
                        GradeDetails = result.GradeDetails
                    }
                });
                foreach (var chip in rows.GroupBy(result => (result.TestRunId, result.ChipNumber)))
                {
                    if (chip.Any(result => result.Passed == false))
                    {
                        ng++;
                        continue;
                    }
                    if (!chip.All(result => result.Passed == true))
                        continue;

                    ok++;
                    var bucket = ClassifyOkChipGrade(chip);
                    if (gradeBuckets.TryGetValue(bucket.Key, out var existing))
                        gradeBuckets[bucket.Key] = (existing.GradeNumber, existing.Name, existing.Color ?? bucket.Color, existing.Count + 1, existing.IsUnbinned);
                    else
                        gradeBuckets[bucket.Key] = (bucket.GradeNumber, bucket.Name, bucket.Color, 1, bucket.IsUnbinned);
                }
            }
            var okGrades = gradeBuckets
                .Select(pair => new GradeYieldBreakdown(pair.Key, pair.Value.GradeNumber, pair.Value.Name, pair.Value.Color, pair.Value.Count, pair.Value.IsUnbinned))
                .OrderBy(item => item.IsUnbinned)
                .ThenBy(item => item.GradeNumber ?? int.MaxValue)
                .ThenByDescending(item => item.Count)
                .ThenBy(item => item.Name, StringComparer.Ordinal)
                .ToArray();
            var totalChips = latest.Values.Sum(run => run.ChipCount);
            return new ProductionTotals(completedRuns.Length, totalChips, ok, ng, totalChips - ok - ng, okGrades);
        }, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 将单颗已判定为 OK 的芯片归入唯一分档桶，确保所有分档明细数量之和严格等于 OK 总数。
    /// </summary>
    private static (string Key, int? GradeNumber, string Name, string? Color, bool IsUnbinned) ClassifyOkChipGrade(
        IEnumerable<ResultItem> stationResults)
    {
        var ordered = stationResults.OrderBy(r => r.StationName, StringComparer.Ordinal).ThenBy(r => r.StationId).ToArray();
        var entries = ordered
            .SelectMany(r => (r.GradeDetails ?? []).OrderBy(e => e.RuleNumber))
            .ToArray();
        if (entries.Length > 0)
        {
            if (entries.All(e => e.Status == GradeMatchStatus.Matched))
            {
                var distinctGrades = entries
                    .Select(e => (e.GradeNumber, Name: e.GradeName ?? ""))
                    .Distinct()
                    .ToArray();
                if (distinctGrades.Length == 1)
                {
                    var match = distinctGrades[0];
                    var color = entries.FirstOrDefault(e => !string.IsNullOrWhiteSpace(e.GradeColor))?.GradeColor;
                    return ($"bin:{match.GradeNumber}:{match.Name}", match.GradeNumber, match.Name, color, false);
                }

                var combined = string.Join(" / ", entries.Select(e => $"{e.DisplayName}: {e.GradeName}"));
                var firstColor = entries.FirstOrDefault(e => !string.IsNullOrWhiteSpace(e.GradeColor))?.GradeColor;
                return ($"combo:{combined}", null, combined, firstColor, false);
            }

            if (entries.Any(e => e.Status == GradeMatchStatus.Conflict))
                return ("status:conflict", null, "分档冲突", null, true);
            if (entries.Any(e => e.Status == GradeMatchStatus.InvalidResult))
                return ("status:invalid", null, "分档无效", null, true);
            return ("status:ng", null, "未命中档位", null, true);
        }

        // 脚本自定义写入了 Result.Rank 但未经过内置分档规则时，沿用文本汇总归类。
        var ranks = ordered
            .Select(r => r.Rank?.Trim())
            .Where(r => !string.IsNullOrEmpty(r))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (ranks.Length > 0)
        {
            var rankText = string.Join(" / ", ranks);
            return ($"rank:{rankText}", null, rankText, null, false);
        }

        return ("status:unbinned", null, "未分档", null, true);
    }
}

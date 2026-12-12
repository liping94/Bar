using BarChip.Common.Models;
using BarChip.Data.Abstractions;

namespace BarChip.Flow.Operation;

/// <summary>过期生产数据清理结果。</summary>
public sealed record ProductionPurgeResult(int DeletedRuns, int DeletedResults);

/// <summary>保存轮次计划和各工位已完成的 Chip 结果，供生产追溯及统计查询。</summary>
public sealed partial class ProductionResultStore(IDatabaseServiceFactory factory)
{
    private readonly IDataService _database = factory.Create(DatabaseProvider.SQLite);
    private readonly SemaphoreSlim _initialization = new(1, 1);
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private sealed record ActiveRun(Guid BarId, HashSet<Guid> Stations, Dictionary<int, string> Chips);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, ActiveRun> _activeRuns = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Task<Guid>>> _manualBarIds
        = new(StringComparer.OrdinalIgnoreCase);
    private bool _ready;

    /// <summary>按去除首尾空白且不区分大小写的 BarNo 复用手动测试身份。</summary>
    public async Task<Guid> GetOrCreateManualBarIdAsync(string barNo)
    {
        var normalized = barNo?.Trim();
        if (string.IsNullOrWhiteSpace(normalized)) throw new ArgumentException("BarNo 不能为空。", nameof(barNo));
        if (normalized.Length > 128) throw new ArgumentException("BarNo 最多 128 个字符。", nameof(barNo));
        var cached = _manualBarIds.GetOrAdd(normalized, value => new Lazy<Task<Guid>>(
            () => FindManualBarIdAsync(value), LazyThreadSafetyMode.ExecutionAndPublication));
        try { return await cached.Value.ConfigureAwait(false); }
        catch
        {
            ((ICollection<KeyValuePair<string, Lazy<Task<Guid>>>>)_manualBarIds)
                .Remove(new(normalized, cached));
            throw;
        }
    }

    private async Task<Guid> FindManualBarIdAsync(string barNo)
    {
        await InitializeAsync().ConfigureAwait(false);
        return await _database.ExecuteAsync(session =>
        {
            Guid? existingId = null;
            session.GetRepository<BarTestRun>().Visit(new QuerySpec<BarTestRun>
            {
                Predicate = run => run.BarNo != null,
                OrderBy = run => run.StartedAt!,
                Descending = true,
                SelectFields = run => new BarTestRun { BarId = run.BarId, BarNo = run.BarNo }
            }, run =>
            {
                if (existingId is null && string.Equals(run.BarNo?.Trim(), barNo, StringComparison.OrdinalIgnoreCase))
                    existingId = run.BarId;
            });
            return existingId ?? Guid.NewGuid();
        }).ConfigureAwait(false);
    }

    public async Task InitializeAsync()
    {
        await _initialization.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_ready) return;
            await _database.EnsureEntityAsync<BarTestRun>().ConfigureAwait(false);
            await _database.ExecuteAsync(session =>
            {
                session.EnsureSqliteNullableStringColumn<ResultItem>(nameof(ResultItem.ChipNo));
                return true;
            }).ConfigureAwait(false);
            await _database.EnsureEntityAsync<ResultItem>().ConfigureAwait(false);
            // 上次进程中断的轮次保留完整计划和已提交结果，不能当成完整生产轮次。
            await _database.ExecuteAsync(session => session.GetRepository<BarTestRun>().UpdateWhere(
                r => r.State == BarTestRunState.Running,
                r => new BarTestRun { State = BarTestRunState.Interrupted }), true).ConfigureAwait(false);
            _ready = true;
        }
        finally { _initialization.Release(); }
    }

    public async Task BeginAsync(BarTestRun run)
    {
        run = run.Snapshot();
        if (run.Id == Guid.Empty || run.BarId == Guid.Empty || run.StartedAt is null || run.State != BarTestRunState.Running || run.ExpectedChips.Count == 0 || run.ExpectedStations.Count == 0
            || run.ExpectedChips.Any(c => c.ChipNumber < 1 || string.IsNullOrWhiteSpace(c.ChipId)) || run.ExpectedStations.Any(s => s.StationId == Guid.Empty)
            || run.ExpectedChips.Select(c => c.ChipNumber).Distinct().Count() != run.ExpectedChips.Count
            || run.ExpectedStations.Select(s => s.StationId).Distinct().Count() != run.ExpectedStations.Count)
            throw new InvalidOperationException("测试计划的身份、芯片或工位无效。");
        await InitializeAsync().ConfigureAwait(false);
        await _writeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await _database.InsertAsync(run).ConfigureAwait(false);
            _activeRuns[run.Id] = new(run.BarId, [.. run.ExpectedStations.Select(s => s.StationId)], run.ExpectedChips.ToDictionary(c => c.ChipNumber, c => c.ChipId));
        }
        finally { _writeGate.Release(); }
    }

    /// <summary>同一结果身份重试不会重复入库；完成测量后的提交不受停止请求打断。</summary>
    public async Task CommitAsync(ResultItem completedResult)
    {
        await InitializeAsync().ConfigureAwait(false);
        var result = completedResult.Snapshot();
        if (result.Id == Guid.Empty || result.TestRunId == Guid.Empty || result.StationId == Guid.Empty || result.BarId == Guid.Empty || result.ChipNumber < 1
            || result.TestTime is null || string.IsNullOrWhiteSpace(result.BarNo) || string.IsNullOrWhiteSpace(result.ChipId))
            throw new InvalidOperationException("结果缺少测试轮次、工位或芯片身份。");
        await _writeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await RetryCommitAsync(() => _database.ExecuteAsync(session =>
            {
                var results = session.GetRepository<ResultItem>();
                if (results.GetById(result.Id) is { } existing)
                {
                    if (existing.TestRunId != result.TestRunId || existing.StationId != result.StationId || existing.ChipNumber != result.ChipNumber || existing.BarId != result.BarId)
                        throw new InvalidOperationException("结果身份已用于另一条测量记录。");
                    return false;
                }
                if (!_activeRuns.TryGetValue(result.TestRunId, out var run) || run.BarId != result.BarId
                    || !run.Stations.Contains(result.StationId) || !run.Chips.TryGetValue(result.ChipNumber, out var chipId) || chipId != result.ChipId)
                    throw new InvalidOperationException("结果不属于正在执行的测试计划。");
                if (results.Count(r => r.TestRunId == result.TestRunId && r.StationId == result.StationId && r.ChipNumber == result.ChipNumber) != 0)
                    throw new InvalidOperationException("本轮芯片工位已有结果；写入重试必须沿用原结果身份。");
                results.Insert(result);
                return true;
            }, true)).ConfigureAwait(false);
        }
        finally { _writeGate.Release(); }
    }

    private static async Task RetryCommitAsync(Func<Task<bool>> commit)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { await commit().ConfigureAwait(false); return; }
            catch (Exception ex) when (attempt < 2 && ex is DatabaseOperationException or IOException)
            { await Task.Delay(TimeSpan.FromMilliseconds(100 * (attempt + 1))).ConfigureAwait(false); }
        }
    }

    public async Task FinishAsync(BarTestRun run, BarTestRunState state)
    {
        if (state is not (BarTestRunState.Completed or BarTestRunState.Interrupted or BarTestRunState.Failed))
            throw new ArgumentException("轮次只能结束为已完成、已中断或失败。", nameof(state));
        await InitializeAsync().ConfigureAwait(false);
        await _writeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            // 计划只以启动时的数据库记录为准，调用方后续修改列表不能绕过完整性检查。
            var stored = await _database.ExecuteAsync(session =>
            {
                var runs = session.GetRepository<BarTestRun>();
                var plan = runs.GetById(run.Id) ?? throw new InvalidOperationException("测试轮次不存在。");
                if (plan.State != BarTestRunState.Running)
                {
                    if (plan.State == state) return plan;
                    throw new InvalidOperationException("测试轮次已经结束，不能改变结论。");
                }
                if (state == BarTestRunState.Completed)
                {
                    var results = session.GetRepository<ResultItem>().Query(new() { Predicate = r => r.TestRunId == run.Id });
                    var completed = results.Select(r => (r.ChipNumber, r.StationId)).ToHashSet();
                    if (plan.ExpectedChips.Any(c => plan.ExpectedStations.Any(s => !completed.Contains((c.ChipNumber, s.StationId)))))
                        throw new InvalidOperationException("测试轮次尚未完成所有预期工位和芯片。");
                }
                plan.State = state; plan.EndedAt = DateTimeOffset.Now;
                runs.Update(plan);
                return plan;
            }, true).ConfigureAwait(false);
            // 事务成功后才改变内存状态，失败时仍允许按相同轮次收尾或重试。
            run.State = stored.State; run.EndedAt = stored.EndedAt;
            _activeRuns.TryRemove(run.Id, out _);
        }
        finally { _writeGate.Release(); }
    }

    public async Task<IReadOnlyList<BarTestRun>> QueryRunsAsync(int offset = 0, int limit = 100)
    {
        await InitializeAsync().ConfigureAwait(false);
        return await _database.QueryAsync(new QuerySpec<BarTestRun> { OrderBy = r => r.StartedAt!, Descending = true, Offset = offset, Limit = Math.Clamp(limit, 1, 500) }).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ResultItem>> ResultsAsync(Guid runId, CancellationToken token = default)
    {
        await InitializeAsync().ConfigureAwait(false);
        return await _database.QueryAsync(new QuerySpec<ResultItem> { Predicate = r => r.TestRunId == runId, OrderBy = r => r.ChipNumber },
            token).ConfigureAwait(false);
    }

    /// <summary>加载同一轮、同一个实物 Bar 上指定 Chip 的所有已提交工位结果。</summary>
    public async Task<IReadOnlyList<ResultItem>> ChipResultsAsync(Guid runId, Guid barId, int chipNumber,
        CancellationToken token = default)
    {
        await InitializeAsync().ConfigureAwait(false);
        return await _database.QueryAsync(new QuerySpec<ResultItem>
        {
            Predicate = r => r.TestRunId == runId && r.BarId == barId && r.ChipNumber == chipNumber
        }, token).ConfigureAwait(false);
    }

    /// <summary>按稳定轮次 ID 获取实际生产计划，供日志中的轮次和工位显示补充元数据。</summary>
    public async Task<IReadOnlyList<BarTestRun>> FindRunsAsync(IReadOnlyCollection<Guid> runIds, CancellationToken token = default)
    {
        if (runIds.Count == 0) return [];
        token.ThrowIfCancellationRequested();
        // 诊断查询只读历史记录，不触发生产初始化中的轮次恢复和更新。
        var result = new List<BarTestRun>();
        foreach (var batch in runIds.Distinct().Chunk(100))
        {
            var items = await _database.ExecuteAsync(session =>
            {
                var repository = session.GetRepository<BarTestRun>();
                var runs = new List<BarTestRun>();
                foreach (var id in batch)
                {
                    token.ThrowIfCancellationRequested();
                    if (repository.GetById(id) is { } run) runs.Add(run);
                }
                return runs;
            }, cancellationToken: token).ConfigureAwait(false);
            result.AddRange(items);
        }
        return result;
    }

    /// <summary>
    /// 按保留天数分批事务删除过期已结束的轮次及对应 Chip 结果；保留天数为 0 时不清理。
    /// </summary>
    public async Task<ProductionPurgeResult> PurgeExpiredAsync(int retentionDays, CancellationToken cancellationToken = default)
    {
        if (retentionDays <= 0) return new(0, 0);
        await InitializeAsync().ConfigureAwait(false);
        var cutoff = new DateTimeOffset(DateTime.Today.AddDays(-retentionDays)).ToUniversalTime();
        var deletedRuns = 0;
        var deletedResults = 0;

        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var batchIds = await _database.QueryAsync(new QuerySpec<BarTestRun>
                {
                    Predicate = r => r.StartedAt < cutoff && r.State != BarTestRunState.Running,
                    Limit = 200,
                    SelectFields = r => new BarTestRun { Id = r.Id }
                }, cancellationToken).ConfigureAwait(false);

                var ids = batchIds.Select(r => r.Id).ToArray();
                if (ids.Length == 0) break;

                // 每批最多清理 200 轮，在单个事务内先删明细再删轮次，避免长事务阻塞测试提交。
                var (batchResults, batchRuns) = await _database.ExecuteAsync(session =>
                {
                    var resultsCount = session.GetRepository<ResultItem>().DeleteWhere(r => ids.Contains(r.TestRunId));
                    var runsCount = session.GetRepository<BarTestRun>().DeleteWhere(r => ids.Contains(r.Id));
                    return (resultsCount, runsCount);
                }, transaction: true, cancellationToken: cancellationToken).ConfigureAwait(false);

                deletedResults += batchResults;
                deletedRuns += batchRuns;
                if (batchRuns == 0) break;
            }
        }
        finally { _writeGate.Release(); }

        return new(deletedRuns, deletedResults);
    }
}

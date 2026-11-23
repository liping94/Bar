using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using BarChip.Common.Models;
using BarChip.Common.Models.Csv;
using BarChip.Data.Abstractions;
using BarChip.Flow.Export;
using FileOperation.Csv;
using Newtonsoft.Json;

namespace BarChip.Flow.Operation;

[Table("ProductionMeasurements")]
public sealed class StoredMeasurement
{
    [Key] public Guid Id { get; set; }
    [DatabaseIndex] public Guid TestRunId { get; set; }
    public Guid StationId { get; set; }
    public int ChipNumber { get; set; }
    [DatabaseIndex] public long CompletedUtcTicks { get; set; }
    [TextColumn] public string Payload { get; set; } = "";
}

[Table("ProductionCurves")]
public sealed class StoredCurves
{
    [Key] public Guid Id { get; set; }
    [TextColumn] public string Payload { get; set; } = "";
}

[Table("ProductionExports")]
public sealed class ProductionExport
{
    [Key] public Guid Id { get; set; }
    public int SlotNumber { get; set; }
    [TextColumn] public string TemplateJson { get; set; } = "";
    [TextColumn] public string FileJson { get; set; } = "";
    public string State { get; set; } = "Pending";
    public string? Path { get; set; }
    [TextColumn] public string? Error { get; set; }
}

/// <summary>独立于 WPF 的生产提交与查询入口。每颗提交有背压，原始曲线按结果身份单独存储。</summary>
public sealed partial class ProductionResultStore(IDatabaseServiceFactory factory, ICsvReportExporter exporter)
{
    private readonly IDataService _database = factory.Create(DatabaseProvider.SQLite);
    private readonly SemaphoreSlim _initialization = new(1, 1);
    private readonly SemaphoreSlim _exportGate = new(1, 1);
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private sealed record ActiveRun(Guid BarId, HashSet<Guid> Stations, Dictionary<int, string> Chips);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, ActiveRun> _activeRuns = new();
    private bool _ready;

    public async Task InitializeAsync()
    {
        await _initialization.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_ready) return;
            await _database.EnsureEntityAsync<BarTestRun>().ConfigureAwait(false);
            await _database.EnsureEntityAsync<ResultItem>().ConfigureAwait(false);
            await _database.EnsureEntityAsync<StoredMeasurement>().ConfigureAwait(false);
            await _database.EnsureEntityAsync<StoredCurves>().ConfigureAwait(false);
            await _database.EnsureEntityAsync<ProductionExport>().ConfigureAwait(false);
            await _database.EnsureEntityAsync<ProductionRoundSummary>().ConfigureAwait(false);
            // 上次进程中断的轮次保留完整计划和已提交结果，不能当成完整生产轮次。
            await _database.ExecuteAsync(session => session.GetRepository<BarTestRun>().UpdateWhere(
                r => r.State == "Running", r => new BarTestRun { State = "Interrupted" }), true).ConfigureAwait(false);
            _ready = true;
        }
        finally { _initialization.Release(); }
    }

    public async Task BeginAsync(BarTestRun run)
    {
        run = run.Snapshot();
        if (run.Id == Guid.Empty || run.BarId == Guid.Empty || run.StartedAt is null || run.State != "Running" || run.ExpectedChips.Count == 0 || run.ExpectedStations.Count == 0
            || run.ExpectedChips.Any(c => c.ChipNumber < 1 || string.IsNullOrWhiteSpace(c.ChipId)) || run.ExpectedStations.Any(s => s.StationId == Guid.Empty)
            || run.ExpectedChips.Select(c => c.ChipNumber).Distinct().Count() != run.ExpectedChips.Count
            || run.ExpectedStations.Select(s => s.StationId).Distinct().Count() != run.ExpectedStations.Count)
            throw new InvalidOperationException("测试计划的身份、芯片或工位无效。");
        await InitializeAsync().ConfigureAwait(false);
        await _writeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await _database.ExecuteAsync(session =>
            {
                session.GetRepository<BarTestRun>().Insert(run.Snapshot());
                session.GetRepository<ProductionRoundSummary>().Insert(new()
                {
                    Id = run.Id, BarId = run.BarId, ScopeId = run.ExpectedStations.Count == 1 ? run.ExpectedStations[0].StationId : Guid.Empty,
                    StartedUtcTicks = run.StartedAt!.Value.UtcTicks, Simulation = run.Simulation, Unjudged = run.ExpectedChips.Count
                });
                return true;
            }, true).ConfigureAwait(false);
            _activeRuns[run.Id] = new(run.BarId, run.ExpectedStations.Select(s => s.StationId).ToHashSet(), run.ExpectedChips.ToDictionary(c => c.ChipNumber, c => c.ChipId));
        }
        finally { _writeGate.Release(); }
    }

    /// <summary>同一结果身份重试不会重复入库；完成测量后的提交不受停止请求打断。</summary>
    public async Task CommitAsync(OperationChipMeasurement measurement)
    {
        await InitializeAsync().ConfigureAwait(false);
        var result = measurement.Result.Snapshot();
        if (result.Id == Guid.Empty || result.TestRunId == Guid.Empty || result.StationId == Guid.Empty || result.BarId == Guid.Empty || result.ChipNumber < 1
            || result.TestTime is null || string.IsNullOrWhiteSpace(result.BarNo) || string.IsNullOrWhiteSpace(result.ChipId))
            throw new InvalidOperationException("结果缺少测试轮次、工位或芯片身份。");
        result.Passed = measurement.Passed;
        var metadata = new StoredMeasurement
        {
            Id = result.Id, TestRunId = result.TestRunId, StationId = result.StationId, ChipNumber = result.ChipNumber,
            CompletedUtcTicks = (result.TestTime ?? DateTimeOffset.Now).UtcTicks,
            Payload = JsonConvert.SerializeObject(measurement with { Result = result, Curves = new Dictionary<string, IReadOnlyList<OperationCurveSeries>>() })
        };
        var curves = new StoredCurves { Id = result.Id, Payload = JsonConvert.SerializeObject(measurement.Curves) };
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
                session.GetRepository<StoredMeasurement>().Insert(metadata);
                session.GetRepository<StoredCurves>().Insert(curves);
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

    public async Task FinishAsync(BarTestRun run, string state)
    {
        if (state is not ("Completed" or "Interrupted" or "Failed"))
            throw new ArgumentException("轮次只能结束为 Completed、Interrupted 或 Failed。", nameof(state));
        await InitializeAsync().ConfigureAwait(false);
        await _writeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            // 计划只以启动时的数据库记录为准，调用方后续修改列表不能绕过完整性检查。
            var stored = await _database.ExecuteAsync(session =>
            {
                var runs = session.GetRepository<BarTestRun>();
                var plan = runs.GetById(run.Id) ?? throw new InvalidOperationException("测试轮次不存在。");
                if (plan.State != "Running")
                {
                    if (plan.State == state) return plan;
                    throw new InvalidOperationException("测试轮次已经结束，不能改变结论。");
                }
                var results = session.GetRepository<ResultItem>().Query(new() { Predicate = r => r.TestRunId == run.Id });
                if (state == "Completed")
                {
                    var completed = results.Select(r => (r.ChipNumber, r.StationId)).ToHashSet();
                    if (plan.ExpectedChips.Any(c => plan.ExpectedStations.Any(s => !completed.Contains((c.ChipNumber, s.StationId)))))
                        throw new InvalidOperationException("测试轮次尚未完成所有预期工位和芯片。");
                }
                plan.State = state; plan.EndedAt = DateTimeOffset.Now;
                plan.ExportRequested = run.ExportRequested;
                runs.Update(plan);
                var summaries = session.GetRepository<ProductionRoundSummary>();
                var summary = summaries.GetById(run.Id) ?? throw new InvalidDataException("轮次统计记录不存在。");
                summary.Completed = state == "Completed";
                if (summary.Completed)
                {
                    var chips = results.GroupBy(r => r.ChipNumber).Select(g => g.Select(r => r.Passed).ToArray()).ToArray();
                    summary.Ok = chips.Count(c => c.All(v => v == true));
                    summary.Ng = chips.Count(c => c.Any(v => v == false));
                    summary.Unjudged = plan.ExpectedChips.Count - summary.Ok - summary.Ng;
                }
                summaries.Update(summary);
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

    public async Task<IReadOnlyList<ResultItem>> ResultsAsync(Guid runId)
    {
        await InitializeAsync().ConfigureAwait(false);
        return await _database.QueryAsync(new QuerySpec<ResultItem> { Predicate = r => r.TestRunId == runId, OrderBy = r => r.ChipNumber }).ConfigureAwait(false);
    }

    public async Task<OperationChipMeasurement> ReadMeasurementAsync(Guid id, bool includeCurves = false)
    {
        await InitializeAsync().ConfigureAwait(false);
        var metadata = await _database.GetByIdAsync<StoredMeasurement>(id).ConfigureAwait(false) ?? throw new InvalidOperationException("测量记录不存在。");
        var measurement = JsonConvert.DeserializeObject<OperationChipMeasurement>(metadata.Payload) ?? throw new InvalidDataException("测量记录损坏。");
        if (!includeCurves) return measurement;
        var curves = await _database.GetByIdAsync<StoredCurves>(id).ConfigureAwait(false) ?? throw new InvalidDataException("原始曲线不存在。");
        return measurement with { Curves = JsonConvert.DeserializeObject<Dictionary<string, IReadOnlyList<OperationCurveSeries>>>(curves.Payload) ?? throw new InvalidDataException("原始曲线损坏。") };
    }

    public async Task PrepareExportAsync(Guid runId, int slotNumber, CsvDocumentTemplate template, CsvFileInfo file)
    {
        await InitializeAsync().ConfigureAwait(false);
        var request = new ProductionExport { Id = runId, SlotNumber = slotNumber, TemplateJson = JsonConvert.SerializeObject(template), FileJson = JsonConvert.SerializeObject(file) };
        await _database.ExecuteAsync(session =>
        {
            var requests = session.GetRepository<ProductionExport>();
            if (requests.GetById(runId) is null) requests.Insert(request);
            return true;
        }, true).ConfigureAwait(false);
    }

    /// <summary>只重试导出，读取原轮次的结果和模板，不重跑仪器动作。</summary>
    public async Task<string> RetryExportAsync(Guid runId, CancellationToken token = default)
    {
        await InitializeAsync().ConfigureAwait(false);
        await _exportGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var request = await _database.GetByIdAsync<ProductionExport>(runId).ConfigureAwait(false);
            if (request is null)
            {
                // 完成状态和导出意图同事务保存。即使在导出前退出，仍可从原轮次恢复任务。
                var completed = await _database.GetByIdAsync<BarTestRun>(runId).ConfigureAwait(false);
                if (completed is not { State: "Completed", ExportRequested: true, CsvTemplateJson: { } templateJson, CsvFileJson: { } fileJson })
                    throw new InvalidOperationException("本轮没有可重试的导出任务。");
                var file = JsonConvert.DeserializeObject<CsvFileInfo>(fileJson)! with
                { TestStartTime = completed.StartedAt, TestEndTime = completed.EndedAt, ExportTime = DateTimeOffset.Now };
                await PrepareExportAsync(runId, completed.SlotNumber, CsvDocumentJson.Deserialize(templateJson), file).ConfigureAwait(false);
                request = (await _database.GetByIdAsync<ProductionExport>(runId).ConfigureAwait(false))!;
            }
            if (request.State == "Completed" && request.Path is { } path && File.Exists(path)) return path;
            try
            {
                var run = await _database.GetByIdAsync<BarTestRun>(runId).ConfigureAwait(false) ?? throw new InvalidOperationException("测试轮次不存在。");
                if (run.State != "Completed") throw new InvalidOperationException("只能导出完整轮次。");
                var results = await ResultsAsync(runId).ConfigureAwait(false);
                var report = new CsvReportData(JsonConvert.DeserializeObject<CsvFileInfo>(request.FileJson)!, run.ExpectedChips.Select(chip => new CsvChipRecord(
                    new CsvChipInfo { ChipNumber = chip.ChipNumber, SlotNumber = request.SlotNumber },
                    run.ExpectedStations.Select(station => new CsvStationResult(station.StationId, results.Single(r => r.ChipNumber == chip.ChipNumber && r.StationId == station.StationId))).ToArray())));
                request.Path = await exporter.ExportAsync(JsonConvert.DeserializeObject<CsvDocumentTemplate>(request.TemplateJson)!, report, token).ConfigureAwait(false);
                request.State = "Completed"; request.Error = null;
                await _database.UpdateAsync(request).ConfigureAwait(false);
                return request.Path;
            }
            catch (Exception ex)
            {
                request.State = "Failed"; request.Error = ex.ToString();
                await _database.UpdateAsync(request).ConfigureAwait(false);
                throw;
            }
        }
        finally { _exportGate.Release(); }
    }
}

using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BarChip.Flow.Operation;
using BarChip.View.Models.Diagnostics;
using Serilog.Events;
using Serilog.Parsing;
using LogEvent = BarChip.View.Models.Diagnostics.LogEvent;

namespace BarChip.View.Services.Diagnostics;

/// <summary>查询文件日志，按轮次身份补足数据库中可用的生产快照。</summary>
public sealed class LogQueryService(LogFileReader reader, Func<ProductionResultStore> production)
{
    private static readonly Regex ExceptionLine = new(@"^(?:--->\s*)?([\w.+<>]+(?:Exception|Error))(?::\s*(.*))?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private const string StepTemplate = "轮次 {TestRunId} 工位 {StationId} 节点 {NodeName} 状态 {State} 耗时 {ElapsedMs} 错误 {Error}";
    private const string HistoricalStepTemplate = "轮次 {TestRunId} 工位 {StationId} 节点 {NodeId} 状态 {State} 耗时 {ElapsedMs} 错误 {Error}";

    public string DirectoryPath => reader.DirectoryPath;

    public Task<LogQueryResult> QueryAsync(LogFilter filter, IReadOnlyList<string>? imported, CancellationToken token) =>
        QueryCoreAsync(filter, imported, null, token);

    public Task<LogQueryResult> RelatedAsync(LogEvent record, IReadOnlyList<string>? imported, CancellationToken token)
    {
        if (record.RunId is null && record.TrialId is null && record.Host is null) return Task.FromResult(LogQueryResult.Empty);
        var from = record.Timestamp.AddMinutes(-2);
        var to = record.Timestamp.AddMinutes(2);
        bool IsRelated(LogEvent other) => other.Timestamp >= from && other.Timestamp <= to && other.Location != record.Location
            && (record.RunId is { } run ? other.RunId == run
                : record.TrialId is { } trial ? other.TrialId == trial : other.Host == record.Host);
        return QueryCoreAsync(new(from.LocalDateTime.Date, to.LocalDateTime.Date, LogScope.All, null, null, "", record.RunId),
            imported, IsRelated, token);
    }

    private async Task<LogQueryResult> QueryCoreAsync(LogFilter filter, IReadOnlyList<string>? imported,
        Func<LogEvent, bool>? related, CancellationToken token)
    {
        // 在工作线程运行文件枚举、解析、匹配和排序，避免占用 WPF 调度线程。
        var scanned = await Task.Run(() => Scan(filter, imported, related, token), token).ConfigureAwait(false);
        var runs = new Dictionary<Guid, LogRun>();
        var nodeNames = new Dictionary<Guid, Dictionary<(Guid Station, Guid Node), string>>();
        var metadataUnavailable = false;
        var ids = scanned.Candidates.Where(candidate => candidate.Event.RunId.HasValue)
            .Select(candidate => candidate.Event.RunId!.Value).Distinct().ToArray();
        var runsMissingNodeNames = scanned.Candidates.Where(candidate => candidate.Event is { NodeId: not null, NodeName: null })
            .Select(candidate => candidate.Event.RunId).OfType<Guid>().ToHashSet();
        try
        {
            // 仅有生产轮次时才打开生产数据服务，数据库不可用时仍可查询日志。
            if (ids.Length > 0)
                foreach (var run in await production().FindRunsAsync(ids, token).ConfigureAwait(false))
                {
                    token.ThrowIfCancellationRequested();
                    runs.Add(run.Id, new(run.Id, run.BarNo, run.State, run.ExpectedStations
                        .GroupBy(station => station.StationId).ToDictionary(group => group.Key.ToString(), group => group.First().StationName)));
                    if (runsMissingNodeNames.Contains(run.Id)) nodeNames.Add(run.Id, ReadNodeNames(run.ConfigurationJson));
                }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception) { metadataUnavailable = true; }

        token.ThrowIfCancellationRequested();
        foreach (var run in runs.Values)
            foreach (var station in run.Stations)
                if (!string.IsNullOrWhiteSpace(station.Value) && scanned.Stations.ContainsKey(station.Key))
                    scanned.Stations[station.Key] = station.Value;

        var events = new List<LogEvent>();
        foreach (var candidate in scanned.Candidates)
        {
            token.ThrowIfCancellationRequested();
            var entry = candidate.Event;
            if (entry.RunId is { } runId && runs.TryGetValue(runId, out var run))
            {
                if (entry.NodeName is null && nodeNames.TryGetValue(runId, out var names)
                    && Guid.TryParse(entry.StationId, out var stationId) && Guid.TryParse(entry.NodeId, out var nodeId)
                    && names.TryGetValue((stationId, nodeId), out var name))
                    entry = entry with { NodeName = name };

                if (!candidate.Matched && !Contains(entry.NodeName, filter.Keyword) && !Contains(run.BarNo, filter.Keyword)
                    && !(entry.StationId is { } station && Contains(run.Stations.GetValueOrDefault(station), filter.Keyword)))
                    continue;
            }
            else if (!candidate.Matched) continue;
            events.Add(entry);
        }
        return new(related is null ? events.OrderByDescending(entry => entry.Timestamp).ToArray() : events,
            runs, scanned.Stations, scanned.Invalid, scanned.Unreadable, metadataUnavailable);
    }

    private static Dictionary<(Guid Station, Guid Node), string> ReadNodeNames(string? configuration)
    {
        var names = new Dictionary<(Guid Station, Guid Node), string>();
        if (string.IsNullOrWhiteSpace(configuration)) return names;

        // 读取当轮冻结图中的工位和节点，避免使用当前流程的改名结果。只取字段，不反序列化配置对象。
        try
        {
            using var snapshot = JsonDocument.Parse(configuration);
            var stations = Property(Property(snapshot.RootElement, "Conditions"), "StationConditions");
            if (stations.ValueKind != JsonValueKind.Array) return names;
            foreach (var station in stations.EnumerateArray())
            {
                if (!Guid.TryParse(Value(station, "Id"), out var stationId) || stationId == Guid.Empty) continue;
                var nodes = Property(Property(station, "FlowConfiguration"), "Nodes");
                if (nodes.ValueKind != JsonValueKind.Array) continue;
                foreach (var node in nodes.EnumerateArray())
                    if (Guid.TryParse(Value(node, "Id"), out var nodeId) && nodeId != Guid.Empty && Value(node, "Name") is { } name)
                        names.TryAdd((stationId, nodeId), name);
            }
        }
        catch (JsonException) { } // 单条快照损坏时，原始日志与其他轮次仍可用。
        return names;
    }

    private sealed record Candidate(LogEvent Event, bool Matched);
    private sealed record ScanResult(List<Candidate> Candidates, Dictionary<string, string> Stations, int Invalid, int Unreadable);

    private ScanResult Scan(LogFilter filter, IReadOnlyList<string>? imported, Func<LogEvent, bool>? related, CancellationToken token)
    {
        var files = imported ?? reader.FindFiles(filter.From, filter.To);
        var candidates = new List<Candidate>();
        var stations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var parser = new MessageTemplateParser();
        var invalid = 0;
        var unreadable = 0;
        foreach (var file in files)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                foreach (var line in LogFileReader.ReadLines(file, token, imported is not null))
                {
                    if (line.Json.IsEmpty) continue;
                    try
                    {
                        using var json = JsonDocument.Parse(line.Json);
                        var root = json.RootElement;
                        if (!ReadHeader(root, out var timestamp, out var level, out var template))
                        {
                            invalid++;
                            continue;
                        }

                        var date = timestamp.LocalDateTime.Date;
                        if ((filter.From is { } from && date < from.Date) || (filter.To is { } to && date > to.Date)) continue;
                        var properties = Property(root, "Properties");
                        var id = Id(properties, "TestRunId");
                        Guid? run = Guid.TryParse(id, out var parsed) && parsed != Guid.Empty ? parsed : null;
                        if (filter.RunId is { } target && target != run) continue;
                        var trial = Id(properties, "TrialRunId") ?? Id(properties, "TrialId");
                        var scope = run is not null ? LogScope.Production : trial is not null ? LogScope.Trial : LogScope.Application;
                        var station = Id(properties, "StationId");
                        var stationName = Value(properties, "StationName");
                        if (station is not null)
                        {
                            if (!string.IsNullOrWhiteSpace(stationName)) stations[station] = stationName;
                            else stations.TryAdd(station, station);
                        }
                        else stations.TryAdd(LogFilter.UnspecifiedStation, "");

                        if ((filter.Level is not null && !string.Equals(level, filter.Level, StringComparison.OrdinalIgnoreCase))
                            || (filter.Scope != LogScope.All && scope != filter.Scope)
                            || (filter.Station is not null && !string.Equals(station ?? LogFilter.UnspecifiedStation, filter.Station, StringComparison.OrdinalIgnoreCase)))
                            continue;

                        var entry = ParseEvent(root, properties, line.Location, timestamp, level, template, run, trial, station, stationName, parser);
                        if (related is not null && !related(entry)) continue;
                        var matches = related is not null || string.IsNullOrEmpty(filter.Keyword) ||
                            Contains(entry.Message, filter.Keyword) || Contains(entry.Level, filter.Keyword) ||
                            Contains(entry.Exception, filter.Keyword) || Contains(run?.ToString(), filter.Keyword) ||
                            MatchesProperties(properties, filter.Keyword);
                        if (matches || run is not null) candidates.Add(new(entry, matches));
                    }
                    catch (JsonException) { invalid++; }
                }
            }
            catch (IOException) { unreadable++; }
            catch (UnauthorizedAccessException) { unreadable++; }
        }
        return new(candidates, stations, invalid, unreadable);
    }

    private static LogEvent ParseEvent(JsonElement root, JsonElement p, LogLocation location, DateTimeOffset time, string level,
        string template, Guid? run, string? trial, string? station, string? stationName, MessageTemplateParser parser)
    {
        var rendered = Value(root, "RenderedMessage");
        var message = template is "轮次 {TestRunId} 工位 {StationId}: {Message}" or "试运行 {TrialId} 工位 {StationId}: {Message}"
            ? Value(p, "Message") ?? rendered : rendered;
        message ??= Render(template, p, parser);
        var exception = Value(root, "Exception");
        var error = Value(p, "Error");
        var state = Value(p, "State");
        var node = Id(p, "NodeId");
        var nodeName = Value(p, "NodeName");
        var isIncident = exception is not null || level.Equals("Error", StringComparison.OrdinalIgnoreCase)
            || level.Equals("Fatal", StringComparison.OrdinalIgnoreCase) || string.Equals(state, "Failed", StringComparison.OrdinalIgnoreCase);
        var incident = isIncident ? Exceptions(exception).LastOrDefault().Message ?? error ?? message : null;
        return new(location, time, level, message, run, trial, station, stationName, node, nodeName, state,
            Value(p, "MachineName"), incident, template is StepTemplate or HistoricalStepTemplate, Id(p, "DeviceId"), Value(p, "DeviceKey"),
            Value(p, "ElapsedMs"), exception);
    }

    /// <summary>使用 Serilog 的模板解析与格式化，同时保留直接写入的原文本。</summary>
    private static string Render(string template, JsonElement properties, MessageTemplateParser parser)
    {
        var parsed = parser.Parse(template);
        var values = new Dictionary<string, LogEventPropertyValue>(StringComparer.Ordinal);
        foreach (var token in parsed.Tokens.OfType<PropertyToken>())
        {
            var value = Property(properties, token.PropertyName);
            if (value.ValueKind != JsonValueKind.Undefined) values[token.PropertyName] = AsLogValue(value);
        }
        return parsed.Render(values, CultureInfo.InvariantCulture);
    }

    private static LogEventPropertyValue AsLogValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => new ScalarValue(value.GetString()),
        JsonValueKind.True or JsonValueKind.False => new ScalarValue(value.GetBoolean()),
        JsonValueKind.Number when value.TryGetInt64(out var number) => new ScalarValue(number),
        JsonValueKind.Number when value.TryGetDecimal(out var fraction) => new ScalarValue(fraction),
        JsonValueKind.Array => new SequenceValue(value.EnumerateArray().Select(AsLogValue)),
        JsonValueKind.Object => new StructureValue(value.EnumerateObject().Where(item => item.Name != "_typeTag")
            .Select(item => new LogEventProperty(item.Name, AsLogValue(item.Value))), Value(value, "_typeTag")),
        JsonValueKind.Null => new ScalarValue(null),
        _ => new ScalarValue(value.GetRawText())
    };

    private static bool ReadHeader(JsonElement root, out DateTimeOffset time, out string level, out string template)
    {
        var timestamp = Property(root, "Timestamp");
        var levelValue = Property(root, "Level");
        level = levelValue.ValueKind == JsonValueKind.String ? levelValue.GetString() ?? "" : "";
        template = Value(root, "MessageTemplate") ?? "";
        time = default;
        return timestamp.ValueKind == JsonValueKind.String && timestamp.TryGetDateTimeOffset(out time) && !string.IsNullOrWhiteSpace(level)
            && Property(root, "MessageTemplate").ValueKind == JsonValueKind.String;
    }

    private static JsonElement Property(JsonElement parent, string key) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(key, out var value) ? value : default;

    private static string? Value(JsonElement parent, string key)
    {
        var property = Property(parent, key);
        var value = property.ValueKind switch
        {
            JsonValueKind.String => property.GetString(),
            JsonValueKind.Undefined or JsonValueKind.Null => null,
            _ => property.GetRawText()
        };
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static string? Id(JsonElement properties, string key) => Value(properties, key) switch
    {
        { } value when Guid.TryParse(value, out var id) => id == Guid.Empty ? null : id.ToString(),
        var value => value
    };

    private static bool Contains(string? value, string keyword) => value?.Contains(keyword, StringComparison.OrdinalIgnoreCase) == true;

    private static bool MatchesProperties(JsonElement properties, string keyword) => properties.ValueKind == JsonValueKind.Object
        && properties.EnumerateObject().Any(property => Contains(property.Name, keyword) || MatchesValue(property.Value, keyword));

    private static bool MatchesValue(JsonElement value, string keyword) => value.ValueKind switch
    {
        JsonValueKind.Object => MatchesProperties(value, keyword),
        JsonValueKind.Array => value.EnumerateArray().Any(item => MatchesValue(item, keyword)),
        JsonValueKind.String => Contains(value.GetString(), keyword),
        _ => Contains(value.GetRawText(), keyword)
    };

    private static IEnumerable<(string Type, string? Message)> Exceptions(string? exception)
    {
        if (exception is null) yield break;
        foreach (var line in exception.Split('\n'))
        {
            var match = ExceptionLine.Match(line.Trim());
            if (match.Success) yield return (match.Groups[1].Value, match.Groups[2].Success ? match.Groups[2].Value.Trim() : null);
        }
    }

    /// <summary>以 UTF-8 CSV 导出当前列表的命中范围，按当前显示顺序逐行写入。</summary>
    public async Task ExportAsync(string path, IEnumerable<LogEvent> events, LogQueryResult source,
        IReadOnlyList<string>? imported, CancellationToken token)
    {
        path = Path.GetFullPath(path);
        // 只允许 CSV 目标，避免覆盖任何分卷。导入允许自定义扩展名，因此也逐一比较导入文件。
        if (!string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase) ||
            imported?.Any(file => string.Equals(path, Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase)) == true)
            throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("LogExportCsvTarget"));
        // 先写同目录临时文件，用户取消或 IO 失败时保留原来的目标文件。
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var file = new StreamWriter(temporary, false, new UTF8Encoding(true)))
            {
                await file.WriteLineAsync("Timestamp,Level,Scope,Station,StationId,TestRunId,BarNo,TrialRunId,NodeName,State,DeviceKey,ElapsedMs,Message");
                foreach (var item in events)
                {
                    token.ThrowIfCancellationRequested();
                    var bar = item.RunId is { } id ? source.Runs.GetValueOrDefault(id)?.BarNo : null;
                    await file.WriteLineAsync(string.Join(",", new[]
                    {
                        item.Timestamp.ToString("O", CultureInfo.InvariantCulture), item.Level, item.Scope.ToString(),
                        source.StationName(item), item.StationId, item.RunId?.ToString(), bar, item.TrialId,
                        item.NodeName, item.State, item.DeviceKey, item.Elapsed,
                        item.IsNodeProgress ? null : item.Message
                    }.Select(CsvField))).ConfigureAwait(false);
                }
            }
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static string CsvField(string? value)
    {
        var field = value ?? "";
        var trimmed = field.TrimStart();
        if ((trimmed.Length != 0 && "=+-@".Contains(trimmed[0])) || field.StartsWith('\t') || field.StartsWith('\r') || field.StartsWith('\n'))
            field = "'" + field;
        return "\"" + field.Replace("\"", "\"\"") + "\"";
    }
}

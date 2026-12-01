using BarChip.Common.Models;
using BarChip.View.Services.Diagnostics;

namespace BarChip.View.Models.Diagnostics;

public enum LogScope { All, Production, Trial, Application }

public sealed record LogFilter(DateTime? From, DateTime? To, LogScope Scope, string? Level, string? Station,
    string Keyword, Guid? RunId = null)
{
    public const string UnspecifiedStation = "(missing)";
}

public sealed record LogEvent(LogLocation Location, DateTimeOffset Timestamp, string Level, string Message,
    Guid? RunId, string? TrialId, string? StationId, string? StationName, string? NodeId, string? NodeName,
    string? State, string? Host, string? Incident, bool IsNodeProgress, string? DeviceId, string? DeviceKey,
    string? Elapsed, string? Exception)
{
    public LogScope Scope => RunId.HasValue ? LogScope.Production : TrialId is not null ? LogScope.Trial : LogScope.Application;
    public bool IsFailure => Incident is not null;
}

public sealed record LogRun(Guid Id, string? BarNo, BarTestRunState State, IReadOnlyDictionary<string, string> Stations);

public sealed record LogQueryResult(IReadOnlyList<LogEvent> Events, IReadOnlyDictionary<Guid, LogRun> Runs,
    IReadOnlyDictionary<string, string> Stations, int SkippedLines, int UnreadableFiles, bool MetadataUnavailable)
{
    public static LogQueryResult Empty { get; } = new([], new Dictionary<Guid, LogRun>(), new Dictionary<string, string>(), 0, 0, false);

    public string? StationName(LogEvent record)
    {
        if (record.StationName is { } name) return name;
        return record.StationId is { } id && record.RunId is { } run && Runs.TryGetValue(run, out var metadata)
            ? metadata.Stations.GetValueOrDefault(id) ?? id : record.StationId;
    }
}

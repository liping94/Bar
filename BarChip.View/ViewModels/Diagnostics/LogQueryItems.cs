using BarChip.Common.Models;
using BarChip.Language;
using BarChip.Share.Localization;
using BarChip.View.Models.Diagnostics;

namespace BarChip.View.ViewModels.Diagnostics;

public sealed class LogChoice(string? key, string label, bool resource = true) : LocalizedBindableBase
{
    public string? Key { get; } = key;
    [LocalizedProperty]
    public string Text => resource ? LangService.Instance.GetValue(label) : label;
}

public sealed class LogRow(LogEvent record, LogQueryResult source) : LocalizedBindableBase
{
    public LogEvent Record { get; } = record;
    public DateTime When => Record.Timestamp.LocalDateTime;
    public string? Station => source.StationName(Record);
    public string? RunId => Record.RunId?.ToString();
    public string? TrialId => Record.TrialId;
    public string? NodeId => Record.NodeId;
    public string RunLabel => Record.RunId is { } id
        ? source.Runs.GetValueOrDefault(id)?.BarNo ?? ShortId(id.ToString())
        : ShortId(TrialId);
    public string? Identity => RunId ?? TrialId;
    public string Host => Record.Host ?? "";
    public bool IsFailure => Record.IsFailure;
    public bool IsWarning => Record.Level == "Warning";
    public string? DeviceKey => Record.DeviceKey;
    public string? Elapsed => Record.Elapsed;

    [LocalizedProperty]
    public string Scope => LangService.Instance.GetValue(ScopeKey(Record.Scope));
    [LocalizedProperty]
    public string Level => Record.Level switch
    {
        "Error" => LangService.Instance.GetValue("UiError"),
        "Fatal" or "Warning" or "Information" or "Debug" or "Verbose" => LangService.Instance.GetValue(LevelKey(Record.Level)),
        _ => Record.Level
    };

    [LocalizedProperty]
    public string? State => StateText(Record.State);

    [LocalizedProperty]
    public string? Node => Record.NodeName ?? (NodeId is not null || Record.IsNodeProgress
        ? LangService.Instance.GetValue("LogUnknownNode") : null);

    [LocalizedProperty]
    public string? OpenRunHint => RunId is { } id
        ? LangService.Instance.GetValue("LogOpenRun") + Environment.NewLine + id : null;

    [LocalizedProperty]
    public string Message => Record.IsNodeProgress
        ? LangService.Instance.Format("LogNodeStateFormat", Node, State)
        : Record.Message;

    internal static string LevelKey(string level) => level switch
    {
        "Warning" => "UiWarning",
        "Error" => "UiError",
        _ => "LogLevel" + level
    };

    internal static string ScopeKey(LogScope scope) => "LogScope" + scope;

    internal static string? StateText(string? state) => state switch
    {
        "Completed" or "Failed" or "Interrupted" or "Cancelled" or "Skipped" or "Running" or "Waiting" =>
            LangService.Instance.GetValue("LogState" + state),
        _ => state
    };

    internal static string ShortId(string? id) => id is null ? "" : id[..Math.Min(id.Length, 8)];
}

public sealed record LogGroup(string Key, string Title, LogScope Scope, BarTestRunState? Status, IReadOnlyList<LogEvent> Events)
{
    public int Count => Events.Count;
    public DateTime Last => Events[0].Timestamp.LocalDateTime;
    public bool HasFailure => Events.Any(entry => entry.IsFailure);
    public string? RunId => Scope == LogScope.Production && Guid.TryParse(Key, out _) ? Key : null;
    public string? Subline => RunId is null ? LogRow.ScopeKey(Scope) : null;
}

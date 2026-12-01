using System.IO;
using BarChip.Language;
using BarChip.PermissionControl;
using BarChip.Share.Localization;
using BarChip.View.Models.Diagnostics;
using BarChip.View.Services.Diagnostics;
using BarChip.View.ViewModels.Diagnostics;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;
using Microsoft.Win32;

namespace BarChip.View.ViewModels;

/// <summary>管理三种日志视图的共享查询、分页、详情及当前用户生命周期。</summary>
public sealed partial class LogQueryViewModel(LogQueryService service) : LocalizedBindableBase
{
    private const int PageSize = 50;
    private const string IncidentMode = "Incidents";
    private const string RunMode = "Runs";
    private const string ListMode = "List";
    private const string Access = ApplicationPermissions.LogQuery;

    private bool _loaded;
    private bool _hadAccess;
    private string? _user;
    private IReadOnlyList<string>? _imported;
    private CancellationTokenSource? _query;
    private CancellationTokenSource? _relatedRequest;
    private CancellationTokenSource? _export;
    private LogQueryResult _result = LogQueryResult.Empty;
    private IReadOnlyList<LogGroup> _incidents = [], _runs = [];
    private IReadOnlyList<LogEvent> _ordered = [];
    private bool _newest = true, _timelineNewest;
    private int _page;
    private bool _rebind;
    private LogGroup? _selectedGroup;
    private LogRow? _selectedRow, _detailRow;
    private Guid? _focusedRun;
    private bool _relatedStarted, _relatedRead;
    private bool _hasQuery;

    public bool IsBusy { get; private set => SetProperty(ref field, value); }
    public bool RelatedBusy { get; private set => SetProperty(ref field, value); }
    public string Mode { get; private set => SetProperty(ref field, value); } = ListMode;
    public DateTime? From { get; set => SetProperty(ref field, value); } = DateTime.Today;
    public DateTime? To { get; set => SetProperty(ref field, value); } = DateTime.Today;
    public string Keyword
    {
        get;
        set
        {
            if (SetProperty(ref field, value)) _focusedRun = null;
        }
    } = "";
    public string? Scope { get; set => SetProperty(ref field, value); } = nameof(LogScope.All);
    public string? Level { get; set => SetProperty(ref field, value); } = "";
    public string? Station { get; set => SetProperty(ref field, value); } = "";
    public bool InvalidDates { get; private set => SetProperty(ref field, value); }
    public bool IsImported => _imported is not null;
    public bool IsGrouped => Mode != ListMode;
    public bool IsRunMode => Mode == RunMode;
    public bool ShowDetails => _detailRow is not null;
    public bool ShowRelatedEmpty => _relatedRead && Related.Count == 0;
    public bool HasRows => _ordered.Count != 0;
    public bool ShowEmpty => _hasQuery && !IsBusy && !HasRows;
    public bool CanExport => CanWork && HasRows && _export is null;
    public bool CanOpenRun => CanWork && _detailRow?.Record.RunId is not null;
    public bool CanGoBack => _page > 0;
    public bool CanGoForward => _page + 1 < PageCount;
    public int Total => _ordered.Count;
    public int PageCount => Math.Max(1, (int)Math.Ceiling(_ordered.Count / (double)PageSize));
    public int CurrentPage => _page + 1;
    public bool CanSort => Total > 1;
    public LogRow? DetailRow
    {
        get => _detailRow;
        private set => SetProperty(ref _detailRow, value);
    }
    public IReadOnlyList<LogRow> Related { get; private set => SetProperty(ref field, value); } = [];
    public IReadOnlyList<LogRow> Rows { get; private set => SetProperty(ref field, value); } = [];
    public IReadOnlyList<LogGroup> Groups { get; private set => SetProperty(ref field, value); } = [];
    public IReadOnlyList<LogChoice> Stations { get; private set => SetProperty(ref field, value); } = [new("", "LogAllStations")];

    public IReadOnlyList<LogChoice> Scopes { get; } = Enum.GetValues<LogScope>()
        .Select(scope => new LogChoice(scope.ToString(), LogRow.ScopeKey(scope))).ToArray();
    public IReadOnlyList<LogChoice> Levels { get; } = new[] { "Fatal", "Error", "Warning", "Information", "Debug", "Verbose" }
        .Select(level => new LogChoice(level, LogRow.LevelKey(level))).Prepend(new("", "LogAllLevels")).ToArray();

    private bool CanWork => _loaded && PermissionSession.Current.CanAccess(Access);
    private bool Newest => IsRunMode ? _timelineNewest : _newest;

    [LocalizedProperty]
    public string IndexTitle => T(IsRunMode ? "LogRunIndex" : "LogIncidentIndex");
    [LocalizedProperty]
    public string ResultsTitle => T(IsRunMode ? "LogTimeline" : IsGrouped ? "LogIncidentEvents" : "LogEvents");
    [LocalizedProperty]
    public string? GroupStatus => SelectedGroup?.Status is { } status ? T("LogState" + status) : null;
    [LocalizedProperty]
    public string OrderText => T(Newest ? "LogNewestFirst" : "LogOldestFirst");
    [LocalizedProperty]
    public string ResultCount => LangService.Instance.Format("LogCountFormat", Total);
    [LocalizedProperty]
    public string PageText => LangService.Instance.Format("LogPageFormat", CurrentPage, PageCount);
    [LocalizedProperty]
    public string InputSource => _imported is { } files ? LangService.Instance.Format("LogImportedFormat", files.Count) : "";
    [LocalizedProperty]
    public string RelatedTitle => T(DetailRow?.Record is { } entry ? entry.RunId.HasValue ? "LogSameRun"
        : entry.TrialId is not null ? "LogSameTrial" : entry.Host is not null ? "LogSameHost" : "LogRelated" : "LogRelated");

    public int DetailTab
    {
        get;
        set
        {
            if (SetProperty(ref field, value) && value == 1) RequestRelated();
        }
    }

    public LogGroup? SelectedGroup
    {
        get => _selectedGroup;
        set
        {
            if (_rebind || value is null || !CanWork || !SetProperty(ref _selectedGroup, value)) return;
            RaisePropertyChanged(nameof(GroupStatus));
            Populate(null, true);
        }
    }

    public LogRow? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (_rebind || value is null || !CanWork || !SetProperty(ref _selectedRow, value)) return;
            SelectDetail(value);
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task LoadedAsync()
    {
        if (_loaded) return;
        _loaded = true;
        _user = AccountInfo.Instance.User?.Id;
        _hadAccess = CanWork;
        PermissionSession.Current.Changed += AccessChanged;
        if (_hadAccess) await RefreshAsync();
    }

    [RelayCommand]
    private void Unloaded()
    {
        if (!_loaded) return;
        _loaded = false;
        PermissionSession.Current.Changed -= AccessChanged;
        StopSession();
    }

    private async void AccessChanged(object? sender, EventArgs e)
    {
        if (!_loaded) return;
        var user = AccountInfo.Instance.User?.Id;
        var canWork = CanWork;
        if (_user == user && _hadAccess == canWork) return;
        _user = user;
        _hadAccess = canWork;
        StopSession();
        if (canWork) await RefreshAsync();
    }

    private void StopSession()
    {
        _query?.Cancel();
        _query = null;
        _export?.Cancel();
        _export = null;
        _imported = null;
        IsBusy = false;
        Mode = ListMode;
        ResetInputs(1);
        InvalidDates = false;
        _hasQuery = false;
        _result = LogQueryResult.Empty;
        _incidents = _runs = [];
        ResetStations();
        ApplyMode(null);
        RaisePropertyChanged(nameof(InputSource));
        RaisePropertyChanged(nameof(IsImported));
    }

    private void ResetInputs(int days)
    {
        Scope = nameof(LogScope.All);
        Level = Station = "";
        Keyword = "";
        SetDates(days);
    }

    private void SetDates(int days)
    {
        From = days == 0 ? null : DateTime.Today.AddDays(1 - days);
        To = days == 0 ? null : DateTime.Today;
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task QueryAsync() => RefreshAsync();

    [RelayCommand]
    private void CancelQuery() => _query?.Cancel();

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ResetAsync()
    {
        ResetInputs(IsImported ? 0 : 1);
        return RefreshAsync();
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RangeAsync(string value)
    {
        SetDates(value switch { "1" => 1, "7" => 7, _ => 0 });
        return RefreshAsync();
    }

    [RelayCommand]
    private void SwitchMode(string mode)
    {
        if (!CanWork || Mode == mode || mode is not (ListMode or IncidentMode or RunMode)) return;
        var current = DetailRow?.Record;
        Mode = mode;
        ApplyMode(current);
    }

    [RelayCommand]
    private Task ImportAsync()
    {
        if (!CanWork) return Task.CompletedTask;
        var dialog = new OpenFileDialog
        {
            Multiselect = true, CheckFileExists = true, Filter = T("LogImportFilter"), Title = T("LogImport"),
            InitialDirectory = Directory.Exists(service.DirectoryPath) ? service.DirectoryPath : ""
        };
        return dialog.ShowDialog() == true && CanWork ? ChangeFilesAsync(dialog.FileNames) : Task.CompletedTask;
    }

    [RelayCommand]
    private Task UseLocalAsync() => CanWork ? ChangeFilesAsync(null) : Task.CompletedTask;

    private Task ChangeFilesAsync(IReadOnlyList<string>? files) => RefreshAsync(changeFiles: true, files: files);

    [RelayCommand]
    private Task OpenRunAsync()
    {
        if (!CanOpenRun || DetailRow is not { } row || row.Record.RunId is not { } run) return Task.CompletedTask;
        Scope = nameof(LogScope.Production);
        // 搜索框显示 Bar 编号，重新查询仍锁定这一次生产执行，直到编辑关键词。
        Keyword = row.RunLabel;
        _focusedRun = run;
        Station = Level = "";
        SetDates(0);
        return RefreshAsync(run, row.Record);
    }

    private async Task RefreshAsync(Guid? run = null, LogEvent? preferred = null, bool changeFiles = false, IReadOnlyList<string>? files = null)
    {
        if (!CanWork) return;
        if (!changeFiles)
        {
            InvalidDates = From is { } from && To is { } to && from.Date > to.Date;
            if (InvalidDates) return;
        }

        _query?.Cancel();
        using var request = new CancellationTokenSource();
        _query = request;
        IsBusy = true;
        RaisePropertyChanged(nameof(ShowEmpty));
        var token = request.Token;
        var selectedFiles = changeFiles ? files : _imported;
        var scope = Enum.TryParse<LogScope>(Scope, out var parsed) ? parsed : LogScope.All;
        var date = selectedFiles is null ? DateTime.Today : (DateTime?)null;
        var targetRun = run ?? _focusedRun;
        var filter = changeFiles ? new LogFilter(date, date, LogScope.All, null, null, "")
            : new LogFilter(From, To, scope, string.IsNullOrEmpty(Level) ? null : Level,
                string.IsNullOrEmpty(Station) ? null : Station, targetRun.HasValue ? "" : Keyword.Trim(), targetRun);
        try
        {
            var result = await service.QueryAsync(filter, selectedFiles, token);
            if (!CanApply(request)) return;
            if (changeFiles && files is not null && result.Events.Count == 0)
            {
                Notice(LangService.Instance.Format("LogImportEmpty", result.SkippedLines, result.UnreadableFiles), true);
                return;
            }
            var (incidents, runs) = await Task.Run(() => BuildGroups(result, token), token);
            if (!CanApply(request)) return;

            if (changeFiles)
            {
                _imported = files;
                ResetInputs(files is null ? 1 : 0);
                InvalidDates = false;
                RaisePropertyChanged(nameof(IsImported));
                RaisePropertyChanged(nameof(InputSource));
            }
            _result = result;
            _incidents = incidents;
            _runs = runs;
            _hasQuery = true;
            ResetStations();
            if (run.HasValue) Mode = RunMode;
            ApplyMode(preferred ?? (changeFiles ? null : DetailRow?.Record));
            if (result.SkippedLines != 0 || result.UnreadableFiles != 0)
                Notice(LangService.Instance.Format("LogPartialRead", result.SkippedLines, result.UnreadableFiles), true);
            if (result.MetadataUnavailable) Notice(T("LogMetadataUnavailable"), true);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception) when (!CanApply(request)) { }
        catch (Exception ex)
        {
            Serilog.Log.Warning(ex, "读取日志失败");
            Notice(T("LogReadFailed"), true);
        }
        finally
        {
            if (ReferenceEquals(_query, request))
            {
                _query = null;
                IsBusy = false;
                RaisePropertyChanged(nameof(ShowEmpty));
            }
        }
    }

    private bool CanApply(CancellationTokenSource request) => CanWork && ReferenceEquals(_query, request) && !request.IsCancellationRequested;

    private void ResetStations()
    {
        var previous = Station;
        Stations = _result.Stations.OrderBy(item => item.Value, StringComparer.CurrentCultureIgnoreCase)
            .Select(item => item.Key == LogFilter.UnspecifiedStation ? new LogChoice(item.Key, "LogNoStation") : new LogChoice(item.Key, item.Value, false))
            .Prepend(new("", "LogAllStations")).ToArray();
        Station = Stations.Any(item => item.Key == previous) ? previous : "";
    }

    private static (LogGroup[] Incidents, LogGroup[] Runs) BuildGroups(LogQueryResult result, CancellationToken token)
    {
        // 归组使用稳定轮次 ID 或异常消息。数据库状态与日志级别分别显示。
        var incidents = result.Events.Where(entry => entry.Incident is not null)
            .GroupBy(entry => entry.Scope + "|" + entry.Incident!.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                token.ThrowIfCancellationRequested();
                var first = group.First();
                return new LogGroup(group.Key, new LogRow(first, result).Message, first.Scope, null, group.ToArray());
            }).ToArray();
        var runs = result.Events.Where(entry => entry.RunId.HasValue).GroupBy(entry => entry.RunId!.Value)
            .Select(group =>
            {
                token.ThrowIfCancellationRequested();
                var run = result.Runs.GetValueOrDefault(group.Key);
                return new LogGroup(group.Key.ToString(), run?.BarNo ?? LogRow.ShortId(group.Key.ToString()),
                    LogScope.Production, run?.State, group.ToArray());
            }).ToArray();
        return (incidents, runs);
    }

    private void ApplyMode(LogEvent? preferred)
    {
        _rebind = true;
        try
        {
            Groups = IsRunMode ? _runs : IsGrouped ? _incidents : [];
            var group = preferred is null ? null : Groups.FirstOrDefault(item => item.Events.Any(entry => entry.Location == preferred.Location));
            SetProperty(ref _selectedGroup, group ?? Groups.FirstOrDefault(), nameof(SelectedGroup));
        }
        finally { _rebind = false; }
        Populate(preferred?.Location, true);
        foreach (var property in new[] { nameof(IsGrouped), nameof(IsRunMode), nameof(IndexTitle), nameof(ResultsTitle), nameof(GroupStatus) })
            RaisePropertyChanged(property);
    }

    private void Populate(LogLocation? preferred, bool resetPage)
    {
        var events = IsGrouped ? SelectedGroup?.Events ?? [] : _result.Events;
        _ordered = Newest ? events : events.Reverse().ToArray();
        if (resetPage)
        {
            _page = 0;
            if (preferred is not null)
            {
                for (var index = 0; index < _ordered.Count; index++)
                    if (_ordered[index].Location == preferred) { _page = index / PageSize; break; }
            }
        }
        _rebind = true;
        try
        {
            Rows = _ordered.Skip(_page * PageSize).Take(PageSize).Select(entry => new LogRow(entry, _result)).ToArray();
            var selected = Rows.FirstOrDefault(item => item.Record.Location == preferred)
                ?? (IsGrouped ? Rows.FirstOrDefault(item => item.IsFailure) : null) ?? Rows.FirstOrDefault();
            SetProperty(ref _selectedRow, selected, nameof(SelectedRow));
        }
        finally { _rebind = false; }
        SelectDetail(SelectedRow);
        NotifyResults();
    }

    [RelayCommand]
    private void Sort()
    {
        if (!CanWork || !CanSort) return;
        if (IsRunMode) _timelineNewest = !_timelineNewest;
        else _newest = !_newest;
        Populate(null, true);
    }

    [RelayCommand]
    private void Previous()
    {
        if (!CanWork || !CanGoBack) return;
        _page--;
        Populate(null, false);
    }

    [RelayCommand]
    private void Next()
    {
        if (!CanWork || !CanGoForward) return;
        _page++;
        Populate(null, false);
    }

    private void NotifyResults()
    {
        foreach (var property in new[] { nameof(Total), nameof(HasRows), nameof(ShowEmpty), nameof(CanExport), nameof(CanSort),
            nameof(CanGoBack), nameof(CanGoForward), nameof(ResultCount), nameof(PageText), nameof(OrderText) })
            RaisePropertyChanged(property);
    }

    private void SelectDetail(LogRow? row)
    {
        _relatedRequest?.Cancel();
        _relatedRequest = null;
        RelatedBusy = false;
        Related = [];
        _relatedStarted = _relatedRead = false;
        DetailTab = 0;
        DetailRow = row;
        RaisePropertyChanged(nameof(ShowDetails));
        RaisePropertyChanged(nameof(CanOpenRun));
        RaisePropertyChanged(nameof(RelatedTitle));
        RaisePropertyChanged(nameof(ShowRelatedEmpty));
    }

    private void RequestRelated()
    {
        if (!CanWork || _relatedStarted || DetailRow is not { } row) return;
        _relatedStarted = true;
        _ = ReadRelatedAsync(row);
    }

    private async Task ReadRelatedAsync(LogRow row)
    {
        using var request = new CancellationTokenSource();
        _relatedRequest = request;
        RelatedBusy = true;
        try
        {
            var result = await service.RelatedAsync(row.Record, _imported, request.Token);
            if (CanWork && ReferenceEquals(DetailRow, row) && !request.IsCancellationRequested)
            {
                Related = result.Events.OrderBy(entry => Math.Abs((entry.Timestamp - row.Record.Timestamp).Ticks)).Take(10)
                    .OrderBy(entry => entry.Timestamp).Select(entry => new LogRow(entry, result)).ToArray();
                _relatedRead = true;
                RaisePropertyChanged(nameof(ShowRelatedEmpty));
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception) { if (CanWork && ReferenceEquals(DetailRow, row)) Notice(T("LogRelatedUnavailable"), true); }
        finally
        {
            if (ReferenceEquals(_relatedRequest, request))
            {
                _relatedRequest = null;
                RelatedBusy = false;
            }
        }
    }

    [RelayCommand]
    private void CloseDetail()
    {
        SetProperty(ref _selectedRow, null, nameof(SelectedRow));
        SelectDetail(null);
    }

    [RelayCommand]
    private void OpenRelated(LogRow? row)
    {
        if (row is null || !CanWork) return;
        if (_ordered.Any(entry => entry.Location == row.Record.Location)) Populate(row.Record.Location, true);
        else SelectDetail(row);
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (!CanExport) return;
        var dialog = new SaveFileDialog
        {
            AddExtension = true, DefaultExt = ".csv", Filter = T("UiCSVFilesCsvCsv"),
            FileName = $"BarChip-logs-{DateTime.Now:yyyyMMdd-HHmmss}.csv"
        };
        if (dialog.ShowDialog() != true || !CanExport) return;

        using var request = new CancellationTokenSource();
        _export = request;
        RaisePropertyChanged(nameof(CanExport));
        var items = _ordered;
        var result = _result;
        var imported = _imported;
        try
        {
            await Task.Run(() => service.ExportAsync(dialog.FileName, items, result, imported, request.Token));
            if (CanWork && ReferenceEquals(_export, request))
                Notice(LangService.Instance.Format("LogExported", items.Count));
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (CanWork && ReferenceEquals(_export, request))
            {
                Serilog.Log.Warning(ex, "导出日志失败");
                Notice(T("LogExportFailed"), true);
            }
        }
        finally
        {
            if (ReferenceEquals(_export, request)) _export = null;
            RaisePropertyChanged(nameof(CanExport));
        }
    }

    private static string T(string key) => LangService.Instance.GetValue(key);
    private static void Notice(string message, bool warning = false)
    {
        var info = new GrowlInfo { Message = message, Token = "HomePage", ShowDateTime = false, ShowCloseButton = true };
        if (warning) Growl.Warning(info);
        else Growl.Success(info);
    }
}

using System.Collections.ObjectModel;
using BarChip.View.Models;
using BarChip.View.Services;
using CommunityToolkit.Mvvm.Input;
using FileOperation.Csv;

namespace BarChip.View.ViewModels;

public partial class CsvTemplateDesignerViewModel
{
    private bool _refreshing, _settingPublicName;
    private string? _editKey, _publicId;
    private int? _invalidColumn;
    private bool _publicNameEdited;
    /// <summary>
    /// 结束当前编辑会话。
    /// </summary>
    public void EndEdit() => _editKey = null;
    /// <summary>
    /// 判断是否存在可撤销的编辑记录。
    /// </summary>
    /// <returns>存在可撤销的编辑记录的判断结果。</returns>
    private bool CanUndo() => CanEdit && _undo.Count > 0;
    /// <summary>
    /// 判断是否存在可重做的编辑记录。
    /// </summary>
    /// <returns>存在可重做的编辑记录的判断结果。</returns>
    private bool CanRedo() => CanEdit && _redo.Count > 0;
    /// <summary>
    /// 型号或编辑模型名称。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string ModelName => _context.ActiveModel?.Name ?? BarChip.Language.LangService.Instance.GetValue("UiCurrentModel");
    /// <summary>
    /// 保存状态提示。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string SaveStatus => IsDirty ? BarChip.Language.LangService.Instance.GetValue("DbModified") : _persisted ? BarChip.Language.LangService.Instance.GetValue("UiSavedToCurrentModel") : BarChip.Language.LangService.Instance.GetValue("UiNotSavedYet");
    /// <summary>
    /// 数据来源摘要。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string SourceSummary => BarChip.Language.LangService.Instance.Format("Ui0SourcesSampleResultsFor3Chips", SourceChoices.Count);
    /// <summary>
    /// 摘要信息。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string Summary => BarChip.Language.LangService.Instance.Format("Ui1Bar3Chips0Stations1Columns", _definition.Stations.Count, OutputColumns.Count);
    /// <summary>
    /// 工位数量。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string StationCount => BarChip.Language.LangService.Instance.Format("Ui0Selected", _definition.Stations.Count);
    /// <summary>
    /// 测试条件摘要。
    /// </summary>
    public string ConditionSummary => string.Join("　 ", _definition.Stations.Select(id =>
    {
        var station = _definition.StationSnapshots.Single(s => s.StationId == id);
        return station.Code + " · " + string.Join(" / ", SelectedPoints(station).Select(p => p.Label()));
    }));
    /// <summary>
    /// CSV 表头文本。
    /// </summary>
    public int HeaderLine => _definition.FileFields.Count + _definition.Notes.Count + (_definition.Blank ? 1 : 0) + 1;
    /// <summary>
    /// 是否具有列集合。
    /// </summary>
    public bool HasColumns => OutputColumns.Count > 0;
    /// <summary>
    /// 是否具有错误信息。
    /// </summary>
    public bool HasError => Error.Length > 0;
    /// <summary>
    /// 是否具有提示或日志消息。
    /// </summary>
    public bool HasMessage => Message.Length > 0;
    /// <summary>
    /// 当前模型无法提供的指标仍保留在模板中，由操作员明确处理。
    /// </summary>
    public bool HasUnavailableMetrics => _definition.GetUnavailableMetrics().Count > 0;
    /// <summary>
    /// 清理失效指标及关联列设置，使用普通编辑流程支持撤销和重做。
    /// </summary>
    [RelayCommand] private void RemoveUnavailableMetrics()
    {
        if (!CanEdit || !HasUnavailableMetrics) return;
        Change(definition => definition.RemoveUnavailableMetrics());
        Message = BarChip.Language.LangService.Instance.GetValue("UiUnavailableFieldsWereRemovedFromTheDraftYouCan");
        Notify();
    }
    /// <summary>
    /// 是否需要同步条件快照。
    /// </summary>
    public bool NeedsSync => _definition.Stations.Any(id =>
        CsvTemplateDefinition.Conditions(_catalog).FirstOrDefault(s => s.StationId == id)?.Signature != _definition.StationSnapshots.Single(s => s.StationId == id).Signature);
    /// <summary>
    /// 模板名称。
    /// </summary>
    public string TemplateName { get => _definition.Name; set => Change(s => s.Name = value, "name"); }
    /// <summary>
    /// 默认列名生成方式。
    /// </summary>
    public string Naming { get => _definition.Naming; set => Change(s => s.Naming = value); }
    /// <summary>
    /// 数组显示序号的起始值。
    /// </summary>
    public int ArrayStartIndex { get => _definition.ArrayStartIndex; set => Change(s => s.ArrayStartIndex = value, "arrayStartIndex"); }
    /// <summary>
    /// 默认小数位数。
    /// </summary>
    public string Decimals { get => _definition.Decimals; set => Change(s => s.Decimals = value); }
    /// <summary>
    /// CSV 字段分隔符。
    /// </summary>
    public string Delimiter { get => _definition.Delimiter; set => Change(s => s.Delimiter = value); }
    /// <summary>
    /// 说明区与数据表之间是否保留空行。
    /// </summary>
    public bool Blank { get => _definition.Blank; set => Change(s => s.Blank = value); }
    /// <summary>
    /// 是否在列名中添加工位前缀。
    /// </summary>
    public bool UseStationPrefix { get => _definition.UseStationPrefix; set => Change(s => s.UseStationPrefix = value); }
    /// <summary>
    /// 是否在列名中显示测量条件。
    /// </summary>
    public bool ShowCondition { get => _definition.ShowCondition; set => Change(s => s.ShowCondition = value); }
    /// <summary>
    /// 默认列名生成方式可选项。
    /// </summary>
    public static IReadOnlyList<CsvEditorOption> NamingChoices { get; } = [new("code", BarChip.Language.LangService.Instance.GetValue("UiStationExportName")), new("label", BarChip.Language.LangService.Instance.GetValue("UiStationMetricName")), new("suffix", BarChip.Language.LangService.Instance.GetValue("UiExportNameStation"))];
    /// <summary>
    /// 可选数值格式。
    /// </summary>
    public static IReadOnlyList<CsvEditorOption> NumberFormats { get; } = [new("raw", BarChip.Language.LangService.Instance.GetValue("UiRawValue")), .. Enumerable.Range(0, 7).Select(i => new CsvEditorOption(i.ToString(), i + BarChip.Language.LangService.Instance.GetValue("UiDecimalPlaces")))];
    /// <summary>
    /// 可选的列格式。
    /// </summary>
    public static IReadOnlyList<CsvEditorOption> ColumnFormats { get; } = [.. NumberFormats, new("yyyy-MM-dd", BarChip.Language.LangService.Instance.GetValue("UiDateYyyyMMDd")), new("yyyy-MM-dd HH:mm:ss", BarChip.Language.LangService.Instance.GetValue("UiDateAndTime")), new("O", BarChip.Language.LangService.Instance.GetValue("UiFullTimestampWithTimeZone"))];
    /// <summary>
    /// CSV 字段分隔符可选项。
    /// </summary>
    public static IReadOnlyList<CsvEditorOption> DelimiterChoices { get; } = [new(",", BarChip.Language.LangService.Instance.GetValue("UiComma")), new(";", BarChip.Language.LangService.Instance.GetValue("UiSemicolon")), new("\t", "Tab")];
    /// <summary>
    /// 文件说明区可选字段。
    /// </summary>
    public ObservableCollection<CsvEditorChoice> FileChoices { get; } = [];
    /// <summary>
    /// 每行输出的公共字段键可选项。
    /// </summary>
    public ObservableCollection<CsvEditorChoice> CommonChoices { get; } = [];
    /// <summary>
    /// 工位可选项。
    /// </summary>
    public ObservableCollection<CsvEditorChoice> StationChoices { get; } = [];
    /// <summary>
    /// 普通结果输出指标。
    /// </summary>
    public ObservableCollection<CsvEditorChoice> ResultMetrics { get; } = [];
    /// <summary>
    /// 测量点输出指标。
    /// </summary>
    public ObservableCollection<CsvEditorChoice> PointMetrics { get; } = [];
    /// <summary>
    /// 最终输出列。
    /// </summary>
    public ObservableCollection<CsvPreviewColumn> OutputColumns { get; } = [];
    /// <summary>
    /// 输出列分组。
    /// </summary>
    public ObservableCollection<CsvPreviewGroup> OutputGroups { get; } = [];
    /// <summary>
    /// 说明信息行。
    /// </summary>
    public ObservableCollection<CsvPreviewInfoRow> InfoRows { get; } = [];
    /// <summary>
    /// 预览表格的数据行。
    /// </summary>
    public ObservableCollection<CsvPreviewDataRow> DataRows { get; } = [];
    /// <summary>
    /// 筛选或解析使用的标记集合。
    /// </summary>
    public ObservableCollection<CsvPreviewToken> Tokens { get; } = [];
    /// <summary>
    /// 文件说明行集合。
    /// </summary>
    public ObservableCollection<CsvEditorNote> Notes { get; } = [];
    /// <summary>
    /// 数据来源可选项。
    /// </summary>
    public ObservableCollection<CsvSourceChoice> SourceChoices { get; } = [];
    /// <summary>
    /// 已配置公共字段列表。
    /// </summary>
    public ObservableCollection<CsvManagedField> ManagedFields { get; } = [];
    /// <summary>
    /// 抽屉中的可选测量点。
    /// </summary>
    public ObservableCollection<CsvEditorChoice> DrawerPoints { get; } = [];
    /// <summary>
    /// 抽屉中的普通结果指标。
    /// </summary>
    public ObservableCollection<CsvEditorChoice> DrawerResultMetrics { get; } = [];
    /// <summary>
    /// 抽屉中的测量点指标。
    /// </summary>
    public ObservableCollection<CsvEditorChoice> DrawerPointMetrics { get; } = [];
    /// <summary>
    /// 已配置公共字段的数量。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string ManagedCount => _definition.PublicFields.Count == 0 ? BarChip.Language.LangService.Instance.GetValue("UiManageFields") : BarChip.Language.LangService.Instance.Format("UiManageFields0", _definition.PublicFields.Count);

    /// <summary>
    /// 应用一次编辑并记录撤销历史。
    /// </summary>
    /// <param name="change">修改模板定义的回调。</param>
    /// <param name="editKey">正在编辑条目的稳定键。</param>
    private void Change(Action<CsvTemplateDefinition> change, string? editKey = null)
    {
        if (_refreshing || !CanEdit) return;
        try { var definition = Definition; change(definition); UpdateDefinition(definition.Json(), editKey); }
        catch (Exception ex) { Message = ex.Message; Notify(); }
    }
    /// <summary>
    /// 更新当前选择。
    /// </summary>
    /// <param name="values">值集合。</param>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="selected">当前选中项。</param>
    private static void Select(List<string> values, string key, bool selected)
    { if (selected && !values.Contains(key)) values.Add(key); else if (!selected) values.Remove(key); }
    /// <summary>
    /// 协调当前选择与可用来源，保留仍然有效的配置。
    /// </summary>
    /// <param name="target">需要按新顺序更新的界面集合。</param>
    /// <param name="values">值集合。</param>
    private static void Reconcile<T>(ObservableCollection<T> target, IEnumerable<T> values) where T : class
    {
        var next = values.ToArray();
        for (var i = 0; i < next.Length; i++)
        {
            if (i < target.Count && ReferenceEquals(target[i], next[i])) continue;
            var index = target.IndexOf(next[i]); if (index >= 0) target.Move(index, i); else target.Insert(i, next[i]);
        }
        while (target.Count > next.Length) target.RemoveAt(target.Count - 1);
    }
    /// <summary>
    /// 根据字段类别选择预览使用的色调。
    /// </summary>
    /// <param name="code">字段类别对应的色调代码。</param>
    /// <returns>预览字段使用的色调名称。</returns>
    private static string Tone(string? code) => code is "H" or "N" or "P" or "A" ? code : "common";
    /// <summary>
    /// 生成公共字段来源的稳定键。
    /// </summary>
    /// <param name="field">字段。</param>
    /// <returns>公共字段来源的稳定匹配键。</returns>
    private static string SourceKey(CsvPublicField field) => field.Path.Contains('.') ? field.Path.Split('.')[0] : field.Source == CsvValueSource.Common ? "chip" : "document";
    /// <summary>
    /// 生成公共字段的来源说明。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>公共字段的标签、来源说明和逐芯片标记。</returns>
    private (string Label, string Source, bool Chip) PublicInfo(string id)
    {
        var custom = _definition.PublicFields.FirstOrDefault(f => f.Id == id);
        var chip = custom?.PerChip == true || custom?.SourceId == "chip" || custom is null && id is "ChipNumber" or "SlotNumber";
        var source = custom?.IsLiteral == true ? BarChip.Language.LangService.Instance.GetValue("CsvTemplateLiteral") : custom is null ? chip ? BarChip.Language.LangService.Instance.GetValue("UiChipRecords") : BarChip.Language.LangService.Instance.GetValue("UiTestFileRecord") : SourceChoices.FirstOrDefault(s => s.Key == custom.SourceId)?.Label ?? BarChip.Language.LangService.Instance.GetValue("UiSourceUnavailable");
        return (custom?.Label ?? BarChip.Language.LangService.Instance.TranslateDisplay(CsvTemplateDefinition.StandardFields[id]), source, chip);
    }
    /// <summary>
    /// 取得指定工位当前选中的测量点。
    /// </summary>
    /// <param name="station">工位。</param>
    /// <returns>当前选择的测量点快照集合。</returns>
    private IEnumerable<CsvPointSnapshot> SelectedPoints(CsvStationSnapshot station) => station.Points.Where(p =>
        !_definition.PointSelections.TryGetValue(station.StationId, out var selected) || selected.Contains(p.Key));
    /// <summary>
    /// 计算指定工位应用例外规则后的有效指标。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>允许输出的结果指标集合。</returns>
    private IEnumerable<CsvMetric> MetricsFor(string id)
    {
        _definition.StationRules.TryGetValue(id, out var rule);
        return CsvTemplateDefinition.AllMetrics.Where(m => (_definition.Metrics.Contains(m.Id) || rule?.Include.Contains(m.Id) == true) && rule?.Exclude.Contains(m.Id) != true);
    }
    /// <summary>
    /// 更新可选项。
    /// </summary>
    /// <param name="target">需要按新顺序更新的界面集合。</param>
    /// <param name="values">值集合。</param>
    /// <param name="callback">执行回调。</param>
    private void UpdateChoices(ObservableCollection<CsvEditorChoice> target, IEnumerable<(string Key, string Label, string Detail, bool Selected, string Unit, string Tone, string Badge)> values, Action<string, bool> callback)
    {
        var result = values.Select(v =>
        {
            var choice = target.FirstOrDefault(c => c.Key == v.Key) ?? new CsvEditorChoice(v.Key, callback);
            choice.Update(v.Label, v.Detail, v.Selected, v.Unit, v.Tone, v.Badge); return choice;
        }).ToArray(); Reconcile(target, result);
    }
    /// <summary>
    /// 刷新编辑器。
    /// </summary>
    private void RefreshEditor()
    {
        if (!_initialized || _refreshing) return;
        _refreshing = true;
        try
        {
            Reconcile(SourceChoices, _catalog.PublicFields.GroupBy(SourceKey).Select(g =>
                SourceChoices.FirstOrDefault(s => s.Key == g.Key && s.Label == g.First().SourceLabel && s.PerChip == (g.First().Source == CsvValueSource.Common))
                    ?? new(g.Key, g.First().SourceLabel, g.First().Source == CsvValueSource.Common))
                .Append(SourceChoices.FirstOrDefault(s => s.Key == "@literal") ?? new("@literal", BarChip.Language.LangService.Instance.GetValue("CsvTemplateLiteral"))).ToArray());
            var publicIds = CsvTemplateDefinition.StandardFields.Keys.Concat(_definition.PublicFields.Select(f => f.Id)).ToArray();
            UpdateChoices(FileChoices, publicIds.Where(id => !PublicInfo(id).Chip).Select(id =>
            { var f = PublicInfo(id); return (id, f.Label, f.Source, _definition.FileFields.Contains(id), "", "common", ""); }), (id, on) => Change(s => Select(s.FileFields, id, on)));
            UpdateChoices(CommonChoices, publicIds.Select(id =>
            { var f = PublicInfo(id); return (id, f.Label, f.Source, _definition.Common.Contains(id), "", "common", ""); }), (id, on) => Change(s => Select(s.Common, id, on)));
            var stations = CsvTemplateDefinition.Conditions(_catalog).Concat(_definition.StationSnapshots.Where(s => _definition.Stations.Contains(s.StationId) && _catalog.Stations.All(l => l.Key != s.StationId))).ToArray();
            UpdateChoices(StationChoices, stations.Select(s => (s.StationId, s.Code + "   " + s.Name,
                _catalog.Stations.All(l => l.Key != s.StationId) ? BarChip.Language.LangService.Instance.GetValue("UiStationIsUnavailableSelectAgain") : s.Points.Count == 0 ? BarChip.Language.LangService.Instance.GetValue("UiNoMeasurementPoints") : string.Join(" / ", s.Points.Select(p => p.Label())),
                _definition.Stations.Contains(s.StationId), "", Tone(s.Code), "")), (id, on) => Change(s =>
                { if (s.StationSnapshots.All(x => x.StationId != id)) s.StationSnapshots.Add(stations.Single(x => x.StationId == id)); Select(s.Stations, id, on); }));
            foreach (var (items, point) in new[] { (ResultMetrics, false), (PointMetrics, true) })
                UpdateChoices(items, CsvTemplateDefinition.AllMetrics.Where(m => m.Point == point).Select(m =>
                    (m.Id, m.SelectionLabel, m.Point ? BarChip.Language.LangService.Instance.GetValue("UiEachSelectedMeasurementPointAtEachStation") : BarChip.Language.LangService.Instance.GetValue("UiScalarTestResultsForEachStation"), _definition.Metrics.Contains(m.Id), m.Unit, "common", "")),
                    (id, on) => Change(s => Select(s.Metrics, id, on)));
            var template = _definition.CompileEditorLayout(out var columnKeys);
            var columns = template.Columns.Select((column, index) =>
            {
                var value = column.Value; var common = value.Source != CsvValueSource.Test;
                var key = columnKeys[index];
                var item = OutputColumns.FirstOrDefault(c => c.Key == key) ?? new CsvPreviewColumn(key,
                    (id, header) => Change(s => { if (!s.Overrides.TryGetValue(id, out var edit)) s.Overrides[id] = edit = new(); edit.Header = header; }, "header:" + key));
                item.SetHeader(column.Header); item.Group = common ? "common" : value.TestKey;
                item.Metric = common ? key[7..] : key.Split('|')[2];
                var station = _definition.StationSnapshots.FirstOrDefault(s => s.StationId == value.TestKey);
                var point = station?.Points.FirstOrDefault(p => p.Key == key.Split('|')[1]);
                var metric = CsvTemplateDefinition.AllMetrics.FirstOrDefault(m => m.Id == item.Metric);
                item.Tone = Tone(station?.Code);
                item.Condition = common ? PublicInfo(item.Metric).Source : point?.Label() ?? BarChip.Language.LangService.Instance.GetValue("UiScalarResults");
                item.Label = common ? PublicInfo(item.Metric).Label : BarChip.Language.LangService.Instance.TranslateDisplay(metric!.Label) + (metric.Unit.Length > 0 ? " · " + metric.Unit : "");
                item.BindingText = value.Source == CsvValueSource.Literal ? BarChip.Language.LangService.Instance.GetValue("UiFixedContent") + value.Text : common ? (value.Source == CsvValueSource.Common ? BarChip.Language.LangService.Instance.GetValue("UiCurrentChip2") : BarChip.Language.LangService.Instance.GetValue("UiFileCommonFields")) + value.Path
                    : BarChip.Language.LangService.Instance.Format("UiStation03", value.TestKey) + (point is null ? value.Path : BarChip.Language.LangService.Instance.Format("UiMeasurementPoint012", point.PointId, value.CollectionPath, value.Path));
                item.Error = string.IsNullOrWhiteSpace(column.Header) ? BarChip.Language.LangService.Instance.GetValue("UiEnterAHeader") : _invalidColumn == index ? Error
                    : common && value.Source != CsvValueSource.Literal && !_catalog.PublicFields.Any(f => f.Source == value.Source && f.Path == value.Path) ? BarChip.Language.LangService.Instance.GetValue("UiSelectSourceAgain") : "";
                return item;
            }).ToArray(); Reconcile(OutputColumns, columns);
            var segments = new List<List<CsvPreviewColumn>>();
            foreach (var column in columns)
            { if (segments.Count == 0 || segments[^1][0].Group != column.Group) segments.Add([]); segments[^1].Add(column); }
            var stationOrder = columns.Where(c => c.Group != "common").Select(c => c.Group).Distinct().ToList();
            Reconcile(OutputGroups, segments.Select(segment =>
            {
                var id = segment[0].Group; var key = segment[0].Key;
                var group = OutputGroups.FirstOrDefault(g => g.Key == key) ?? new() { Key = key, GroupId = id };
                var station = _definition.StationSnapshots.FirstOrDefault(s => s.StationId == id);
                group.Label = station is null ? BarChip.Language.LangService.Instance.GetValue("UiCommonFields") : station.Code + " · " + station.Name; group.Tone = Tone(station?.Code);
                group.Width = segment.Count * 136; var index = stationOrder.IndexOf(id);
                group.CanMoveLeft = index > 0; group.CanMoveRight = index >= 0 && index < stationOrder.Count - 1;
                group.HasOverrides = _definition.StationRules.ContainsKey(id) || _definition.PointSelections.ContainsKey(id) || _definition.ExcludedColumns.Any(k => k.StartsWith(id + "|")); return group;
            }).ToArray());
            InfoRows.Clear();
            for (var i = 0; i < template.PreambleRows.Count; i++)
            {
                var row = Preview?.Rows[i] ?? template.PreambleRows[i].Select(c => c.Source == CsvValueSource.Literal ? c.Text : "").ToArray();
                InfoRows.Add(new(i + 1, row.FirstOrDefault() ?? "", string.Join("    ", row.Skip(1)), row.Count == 0));
            }
            DataRows.Clear();
            for (var i = 0; i < 3; i++) DataRows.Add(new(HeaderLine + i + 1, Preview?.Rows[HeaderLine + i]
                ?? columns.Select(_ => NeedsSync ? BarChip.Language.LangService.Instance.GetValue("UiSyncNeeded") : "").ToArray(), i % 2 == 0));
            Tokens.Clear(); foreach (var group in OutputGroups) Tokens.Add(new(group.Label + " " + (group.Width / 136) + BarChip.Language.LangService.Instance.GetValue("UiColumns2"), group.Tone));
            Notes.Clear(); foreach (var (note, i) in _definition.Notes.Select((n, i) => (n, i))) Notes.Add(new(i, note.Label + (note.Value.Length > 0 ? " · " + note.Value : "")));
            ManagedFields.Clear(); foreach (var field in _definition.PublicFields)
            {
                var path = field.SourceId is "document" or "chip" ? field.Path : field.SourceId + "." + field.Path;
                ManagedFields.Add(new(field.Id, field.Label, field.IsLiteral ? BarChip.Language.LangService.Instance.GetValue("UiFixedContent") + field.Text : field.SourceId + "." + field.Path,
                    field.IsLiteral || _catalog.PublicFields.Any(f => f.Path == path && SourceKey(f) == field.SourceId) ? "" : BarChip.Language.LangService.Instance.GetValue("UiSourceOrPropertyMissingSelectAgain")));
            }
            RefreshDrawer();
            foreach (var name in new[] { nameof(ModelName), nameof(SaveStatus), nameof(SourceSummary), nameof(Summary), nameof(StationCount), nameof(ConditionSummary), nameof(HeaderLine), nameof(HasColumns),
                nameof(HasError), nameof(HasMessage), nameof(HasUnavailableMetrics), nameof(NeedsSync), nameof(TemplateName), nameof(Naming), nameof(ArrayStartIndex), nameof(Decimals), nameof(Delimiter), nameof(Blank), nameof(UseStationPrefix), nameof(ShowCondition),
                nameof(ManagedCount), nameof(CsvText), nameof(HasNoStations), nameof(MaxColumnPosition), nameof(PublicMaxPosition) }) RaisePropertyChanged(name);
        }
        finally { _refreshing = false; }
    }
    /// <summary>
    /// 刷新原生界面的命令状态。
    /// </summary>
    private void RefreshNativeCommands()
    { SaveCommand.NotifyCanExecuteChanged(); UndoCommand.NotifyCanExecuteChanged(); RedoCommand.NotifyCanExecuteChanged(); ExportExampleCommand.NotifyCanExecuteChanged(); ExportTemplateFileCommand.NotifyCanExecuteChanged(); }
    /// <summary>
    /// 选择模板文件并载入当前编辑器。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand] private async Task ImportTemplateAsync() { IsMoreOpen = false; try { await ImportAsync(); } catch (Exception ex) { Message = ex.Message; Notify(); } }
    /// <summary>
    /// 选择路径并导出当前模板配置文件。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand(CanExecute = nameof(CanOutput))] private async Task ExportTemplateFileAsync() { IsMoreOpen = false; try { await ExportTemplateAsync(); Notify(); } catch (Exception ex) { Message = ex.Message; Notify(); } }
    /// <summary>
    /// 将当前模板的示例数据导出为 CSV 文件。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand(CanExecute = nameof(CanOutput))] private async Task ExportExampleAsync() { try { await ExportSampleAsync(); Notify(); } catch (Exception ex) { Message = ex.Message; Notify(); } }
    /// <summary>
    /// 移动工位分组左移。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    [RelayCommand] private void MoveStationLeft(string id) => MoveStation(id, -1);
    /// <summary>
    /// 移动工位分组右移。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    [RelayCommand] private void MoveStationRight(string id) => MoveStation(id, 1);
    /// <summary>
    /// 移动工位。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <param name="delta">滚轮或移动的增量。</param>
    private void MoveStation(string id, int delta) => Change(s =>
    {
        var stations = OutputColumns.Where(c => c.Group != "common").Select(c => c.Group).Distinct().ToList(); var index = stations.IndexOf(id);
        if (index < 0 || index + delta < 0 || index + delta >= stations.Count) return;
        var neighbor = stations[index + delta]; var moving = OutputColumns.Where(c => c.Group == id).Select(c => c.Key).ToArray();
        var remaining = OutputColumns.Where(c => c.Group != id).ToList();
        var target = delta < 0 ? remaining.FindIndex(c => c.Group == neighbor) : remaining.FindLastIndex(c => c.Group == neighbor) + 1;
        var order = remaining.Select(c => c.Key).ToList(); order.InsertRange(target, moving); s.SetColumnOrder(order); Move(s.Stations, id, delta);
    });
    /// <summary>
    /// 将当前条目移动到指定位置。
    /// </summary>
    /// <param name="list">待调整的条目列表。</param>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="delta">滚轮或移动的增量。</param>
    private static void Move(List<string> list, string key, int delta)
    { var i = list.IndexOf(key); if (i < 0 || i + delta < 0 || i + delta >= list.Count) return; (list[i], list[i + delta]) = (list[i + delta], list[i]); }
    /// <summary>
    /// 刷新模板中的工位和测量条件快照。
    /// </summary>
    [RelayCommand] private void SynchronizeConditions() => Change(s =>
    {
        foreach (var current in CsvTemplateDefinition.Conditions(_catalog))
        {
            var index = s.StationSnapshots.FindIndex(old => old.StationId == current.StationId);
            if (index >= 0) s.StationSnapshots[index] = current; else s.StationSnapshots.Add(current);
            if (s.PointSelections.TryGetValue(current.StationId, out var points)) points.RemoveAll(id => current.Points.All(p => p.Key != id));
        }
        // 同步只处理工位/点位变化，不能顺便删除当前模型已不可用的字段。
        s.ExcludedColumns.RemoveAll(k => !s.IsColumnKeyValid(k));
        foreach (var order in s.Orders.Values) order.RemoveAll(k => !s.IsColumnKeyValid(k));
        s.ColumnOrder.RemoveAll(k => !s.IsColumnKeyValid(k));
        foreach (var key in s.Overrides.Keys.Where(k => !s.IsColumnKeyValid(k)).ToArray()) s.Overrides.Remove(key);
    });

    /// <summary>
    /// 浮层。
    /// </summary>
    public string Overlay { get; private set { if (SetProperty(ref field, value)) foreach (var name in new[] { nameof(IsOverlayOpen), nameof(IsPublicOpen), nameof(IsManageOpen), nameof(IsNoteOpen), nameof(IsCsvOpen), nameof(IsDrawerOpen), nameof(IsStationDrawer), nameof(IsColumnDrawer) }) RaisePropertyChanged(name); } } = "";
    /// <summary>
    /// 是否存在打开的浮层。
    /// </summary>
    public bool IsOverlayOpen => Overlay.Length > 0;
    /// <summary>
    /// 公共字段编辑窗口是否打开。
    /// </summary>
    public bool IsPublicOpen => Overlay == "public";
    /// <summary>
    /// 公共字段管理窗口是否打开。
    /// </summary>
    public bool IsManageOpen => Overlay == "manage";
    /// <summary>
    /// 说明行编辑窗口是否打开。
    /// </summary>
    public bool IsNoteOpen => Overlay == "note";
    /// <summary>
    /// 是否显示 CSV 文本预览。
    /// </summary>
    public bool IsCsvOpen => Overlay == "csv";
    /// <summary>
    /// 属性抽屉是否打开。
    /// </summary>
    public bool IsDrawerOpen => Overlay is "station" or "column";
    /// <summary>
    /// 属性抽屉是否用于编辑工位。
    /// </summary>
    public bool IsStationDrawer => Overlay == "station";
    /// <summary>
    /// 属性抽屉是否用于编辑数据列。
    /// </summary>
    public bool IsColumnDrawer => Overlay == "column";
    /// <summary>
    /// 更多操作菜单是否打开。
    /// </summary>
    public bool IsMoreOpen { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 切换更多操作菜单的展开状态。
    /// </summary>
    [RelayCommand] private void ToggleMore() => IsMoreOpen = !IsMoreOpen;
    /// <summary>
    /// 关闭浮层。
    /// </summary>
    [RelayCommand] private void CloseOverlay() { Overlay = ""; IsMoreOpen = false; EndEdit(); }
    /// <summary>
    /// 显示当前模板生成的 CSV 文本预览。
    /// </summary>
    [RelayCommand] private void ShowCsv() { if (CanOutput()) Overlay = "csv"; }
    /// <summary>
    /// 打开公共字段管理窗口。
    /// </summary>
    [RelayCommand] private void ManagePublicFields() => Overlay = "manage";

    private bool _addingDataColumn;
    /// <summary>
    /// 公共字段编辑窗口标题。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string PublicDialogTitle => _publicId is null ? _addingDataColumn ? BarChip.Language.LangService.Instance.GetValue("UiAddDataColumn2") : BarChip.Language.LangService.Instance.GetValue("UiAddCommonField2") : BarChip.Language.LangService.Instance.GetValue("UiEditCommonField");
    /// <summary>
    /// 公共字段确认按钮文字。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string PublicSubmitText => _publicId is null ? BarChip.Language.LangService.Instance.GetValue("UiAddToTemplate") : BarChip.Language.LangService.Instance.GetValue("UiSaveChanges2");
    /// <summary>
    /// 所选公共数据来源。
    /// </summary>
    public CsvSourceChoice? PublicSource
    {
        get; set
        {
            if (!SetProperty(ref field, value)) return;
            PropertySearch = ""; RefreshProperties(null);
            foreach (var name in new[] { nameof(CanPlaceAtTop), nameof(IsLiteralSource), nameof(IsObjectSource), nameof(PublicValue), nameof(PublicBinding) }) RaisePropertyChanged(name);
            if (!CanPlaceAtTop) { PublicAtTop = false; PublicInRows = true; }
        }
    }
    /// <summary>
    /// 属性元数据可选项。
    /// </summary>
    public ObservableCollection<CsvPropertyChoice> PropertyChoices { get; } = [];
    /// <summary>
    /// 所选公共对象属性。
    /// </summary>
    public CsvPropertyChoice? PublicProperty
    {
        get; set
        {
            if (!SetProperty(ref field, value)) return;
            if (!_publicNameEdited) { _settingPublicName = true; PublicName = value?.Label ?? ""; _settingPublicName = false; }
            RaisePropertyChanged(nameof(PublicValue)); RaisePropertyChanged(nameof(PublicBinding)); RaisePropertyChanged(nameof(PublicPropertyCount));
        }
    }
    /// <summary>
    /// 属性搜索文本。
    /// </summary>
    public string PropertySearch { get; set { if (SetProperty(ref field, value)) RefreshProperties(PublicProperty?.Path); } } = "";
    /// <summary>
    /// 公共信息名称。
    /// </summary>
    public string PublicName { get; set { if (SetProperty(ref field, value) && !_settingPublicName) _publicNameEdited = true; } } = "";
    /// <summary>
    /// 是否将公共字段放入文件说明区。
    /// </summary>
    public bool PublicAtTop { get; set => SetProperty(ref field, value); } = true;
    /// <summary>
    /// 是否将公共字段放入数据行。
    /// </summary>
    public bool PublicInRows { get; set => SetProperty(ref field, value); }
    /// <summary>
    /// 公共字段在数据列中的位置。
    /// </summary>
    public int PublicColumnPosition { get; set => SetProperty(ref field, value); } = 1;
    /// <summary>
    /// 公共字段允许的最大位置。
    /// </summary>
    public int PublicMaxPosition => Math.Max(1, OutputColumns.Count + (OutputColumns.Any(c => c.Key == "common|" + _publicId) ? 0 : 1));
    /// <summary>
    /// 是否使用固定文本来源。
    /// </summary>
    public bool IsLiteralSource => PublicSource?.Key == "@literal";
    /// <summary>
    /// 是否从已登记公共对象读取值。
    /// </summary>
    public bool IsObjectSource => !IsLiteralSource;
    /// <summary>
    /// 公共信息文本。
    /// </summary>
    public string PublicText { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(PublicValue)); } } = "";
    /// <summary>
    /// 是否允许放入文件说明区。
    /// </summary>
    public bool CanPlaceAtTop => PublicSource?.PerChip != true;
    /// <summary>
    /// 公共字段的固定值。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string PublicValue => IsLiteralSource ? PublicText : PublicProperty?.Value ?? BarChip.Language.LangService.Instance.GetValue("UiSelectAnObjectProperty");
    /// <summary>
    /// 公共字段的取值绑定。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string PublicBinding => IsLiteralSource ? BarChip.Language.LangService.Instance.GetValue("UiRepeatTheSameContentInEveryRow") : PublicProperty is null ? "" : PublicSource?.Key + "." + PublicProperty.Path;
    /// <summary>
    /// 可选公共对象属性数量。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string PublicPropertyCount => BarChip.Language.LangService.Instance.Format("Ui0PropertiesAvailableScrollOrSearchToSelect", PropertyChoices.Count);
    /// <summary>
    /// 公共信息错误信息。
    /// </summary>
    public string PublicError { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 刷新属性集合。
    /// </summary>
    /// <param name="selection">当前选择。</param>
    private void RefreshProperties(string? selection)
    {
        PropertyChoices.Clear();
        foreach (var field in _catalog.PublicFields.Where(f => SourceKey(f) == PublicSource?.Key))
        {
            var path = PublicSource!.Key is "document" or "chip" ? field.Path : field.Path[(PublicSource.Key.Length + 1)..];
            if ((BarChip.Language.LangService.Instance.TranslateDisplay(field.Label) + " " + path).Contains(PropertySearch, StringComparison.OrdinalIgnoreCase)) PropertyChoices.Add(new(path, field.Label, field.Preview));
        }
        PublicProperty = PropertyChoices.FirstOrDefault(p => p.Path == selection) ?? PropertyChoices.FirstOrDefault(); RaisePropertyChanged(nameof(PublicPropertyCount));
    }
    /// <summary>
    /// 添加公共字段。
    /// </summary>
    [RelayCommand] private void AddPublicField() => OpenPublic(null);
    /// <summary>
    /// 添加数据列。
    /// </summary>
    [RelayCommand] private void AddDataColumn() => OpenPublic(null, true);
    /// <summary>
    /// 打开已有公共字段的编辑窗口。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    [RelayCommand] private void EditPublicField(string id) => OpenPublic(id);
    /// <summary>
    /// 打开公共信息。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <param name="dataColumn">数据列。</param>
    private void OpenPublic(string? id, bool dataColumn = false)
    {
        _publicId = id; _addingDataColumn = dataColumn; _publicNameEdited = false; PublicError = ""; PropertySearch = "";
        var existing = _definition.PublicFields.FirstOrDefault(f => f.Id == id);
        var source = existing?.IsLiteral == true || existing is null && dataColumn ? "@literal" : existing?.SourceId;
        if (existing is not null && SourceChoices.All(s => s.Key != source)) SourceChoices.Add(new(source!, BarChip.Language.LangService.Instance.GetValue("UiSourceNotConnectedYet"), existing.PerChip || existing.SourceId == "chip"));
        PublicSource = SourceChoices.FirstOrDefault(s => s.Key == source) ?? SourceChoices.FirstOrDefault();
        RefreshProperties(existing?.Path);
        PublicText = existing?.Text ?? "";
        _settingPublicName = true; PublicName = existing?.Label ?? PublicProperty?.Label ?? ""; _settingPublicName = false; _publicNameEdited = existing is not null;
        PublicAtTop = CanPlaceAtTop && !dataColumn && (existing is null || _definition.FileFields.Contains(id!));
        PublicInRows = dataColumn || !CanPlaceAtTop || existing is not null && _definition.Common.Contains(id!);
        var column = OutputColumns.FirstOrDefault(c => c.Key == "common|" + id);
        PublicColumnPosition = column is not null ? OutputColumns.IndexOf(column) + 1 : dataColumn ? OutputColumns.Count + 1 : _definition.Common.Count + 1;
        if (existing is { IsLiteral: false } && PropertyChoices.All(p => p.Path != existing.Path)) { PublicProperty = null; PublicError = BarChip.Language.LangService.Instance.GetValue("UiTheOriginalPropertyIsUnavailableSelectAgain"); }
        RaisePropertyChanged(nameof(PublicDialogTitle)); RaisePropertyChanged(nameof(PublicSubmitText)); RaisePropertyChanged(nameof(PublicMaxPosition)); Overlay = "public";
    }
    /// <summary>
    /// 应用公共字段。
    /// </summary>
    [RelayCommand] private void ApplyPublicField()
    {
        if (!CanEdit) return;
        if (PublicSource is null || !IsLiteralSource && PublicProperty is null || string.IsNullOrWhiteSpace(PublicName) || !(PublicAtTop || PublicInRows))
        { PublicError = BarChip.Language.LangService.Instance.GetValue("UiSelectAContentSourceEnterAnOutputNameAnd"); return; }
        if (PublicAtTop && !CanPlaceAtTop) { PublicError = BarChip.Language.LangService.Instance.GetValue("UiChipInformationCanOnlyAppearInDataRows"); return; }
        var id = _publicId ?? "custom-" + Guid.NewGuid(); var label = PublicName.Trim();
        try
        {
            var definition = Definition; var old = definition.PublicFields.FindIndex(f => f.Id == id);
            var renamed = old >= 0 && definition.PublicFields[old].Label != label;
            var field = new CsvPublicDefinition { Id = id, Label = label, IsLiteral = IsLiteralSource, PerChip = PublicSource.PerChip, Text = IsLiteralSource ? PublicText : "",
                SourceId = IsLiteralSource ? "document" : PublicSource.Key, Path = IsLiteralSource ? "" : PublicProperty!.Path };
            if (old >= 0) definition.PublicFields[old] = field; else definition.PublicFields.Add(field);
            Select(definition.FileFields, id, PublicAtTop); Select(definition.Common, id, PublicInRows);
            if (renamed && definition.Overrides.TryGetValue("common|" + id, out var edit) && edit.Header is not null) edit.Header = label;
            if (PublicInRows) definition.PlaceColumn("common|" + id, PublicColumnPosition);
            UpdateDefinition(definition.Json()); CloseOverlay();
        }
        catch (Exception ex) { PublicError = ex.Message; }
    }
    /// <summary>
    /// 删除公共字段。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    [RelayCommand] private void DeletePublicField(string id) => Change(s =>
    { s.PublicFields.RemoveAll(f => f.Id == id); s.Common.Remove(id); s.FileFields.Remove(id); s.Overrides.Remove("common|" + id); s.ColumnOrder.Remove("common|" + id); });
    /// <summary>
    /// 说明行标签。
    /// </summary>
    public string NoteLabel { get; set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 说明行的内容。
    /// </summary>
    public string NoteValue { get; set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 说明行错误信息。
    /// </summary>
    public string NoteError { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 添加说明行。
    /// </summary>
    [RelayCommand] private void AddNote() { NoteLabel = NoteValue = NoteError = ""; Overlay = "note"; }
    /// <summary>
    /// 应用说明行。
    /// </summary>
    [RelayCommand] private void ApplyNote()
    {
        if (!CanEdit) return;
        if (string.IsNullOrWhiteSpace(NoteLabel)) { NoteError = BarChip.Language.LangService.Instance.GetValue("UiEnterNoteText"); return; }
        try { var definition = Definition; definition.Notes.Add(new() { Label = NoteLabel, Value = NoteValue }); UpdateDefinition(definition.Json()); CloseOverlay(); }
        catch (Exception ex) { NoteError = ex.Message; }
    }
    /// <summary>
    /// 移除说明行。
    /// </summary>
    /// <param name="note">说明行。</param>
    [RelayCommand] private void RemoveNote(CsvEditorNote note) => Change(s => s.Notes.RemoveAt(note.Index));

    private string _drawerStation = "", _drawerColumn = "";
    /// <summary>
    /// 当前选中的输出列。
    /// </summary>
    public CsvPreviewColumn? SelectedOutputColumn { get; private set => SetProperty(ref field, value); }
    /// <summary>
    /// 属性抽屉标题。
    /// </summary>
    public string DrawerTitle { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 属性抽屉的说明文字。
    /// </summary>
    public string DrawerIntro { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 属性抽屉的配置摘要。
    /// </summary>
    public string DrawerSummary { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 是否允许批量应用列格式。
    /// </summary>
    public bool CanApplyAllFormats => SelectedOutputColumn is { Group: not "common" };
    /// <summary>
    /// 是否允许编辑列来源。
    /// </summary>
    public bool CanEditColumnSource => SelectedOutputColumn is { Group: "common" } column && _definition.PublicFields.Any(f => f.Id == column.Metric);
    /// <summary>
    /// 允许的最大列位置。
    /// </summary>
    public int MaxColumnPosition => Math.Max(1, OutputColumns.Count);
    /// <summary>
    /// 列在输出中的位置。
    /// </summary>
    public int ColumnPosition
    {
        get => SelectedOutputColumn is { } column ? OutputColumns.IndexOf(column) + 1 : 1;
        set { if (SelectedOutputColumn is { } column && value != ColumnPosition) Change(s => s.PlaceColumn(column.Key, value)); }
    }
    /// <summary>
    /// 打开所选列的数据来源编辑。
    /// </summary>
    [RelayCommand] private void EditColumnSource() { if (CanEditColumnSource) OpenPublic(SelectedOutputColumn!.Metric); }
    /// <summary>
    /// 当前列的数值格式。
    /// </summary>
    public string ColumnFormat
    {
        get => _definition.Overrides.GetValueOrDefault(_drawerColumn)?.Format ?? (SelectedOutputColumn?.Group == "common" ? "raw" : _definition.Decimals);
        set => Change(s => { if (!s.Overrides.TryGetValue(_drawerColumn, out var edit)) s.Overrides[_drawerColumn] = edit = new(); edit.Format = value; });
    }
    /// <summary>
    /// 打开工位指标和测量点设置抽屉。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    [RelayCommand] private void EditStation(string id) { _drawerStation = id; Overlay = "station"; RefreshDrawer(); }
    /// <summary>
    /// 打开所选列的表头和格式编辑。
    /// </summary>
    /// <param name="column">当前列。</param>
    [RelayCommand] private void EditColumn(CsvPreviewColumn column) { _drawerColumn = column.Key; Overlay = "column"; RefreshDrawer(); }
    /// <summary>
    /// 刷新属性抽屉。
    /// </summary>
    private void RefreshDrawer()
    {
        if (IsStationDrawer && _definition.StationSnapshots.FirstOrDefault(s => s.StationId == _drawerStation) is { } station)
        {
            DrawerTitle = station.Code + " · " + station.Name;
            DrawerIntro = BarChip.Language.LangService.Instance.GetValue("UiMeasurementPointsComeFromStationTestConditionsAllPoints");
            var selected = SelectedPoints(station).Select(p => p.Key).ToHashSet(); var active = MetricsFor(station.StationId).Select(m => m.Id).ToHashSet();
            UpdateChoices(DrawerPoints, station.Points.Select(p => (p.Key, p.Label(), p.SourceId + " · " + p.Name, selected.Contains(p.Key), "", "common", "")),
                (id, on) => Change(s => { if (!s.PointSelections.TryGetValue(_drawerStation, out var points)) s.PointSelections[_drawerStation] = points = station.Points.Select(p => p.Key).ToList(); Select(points, id, on); }));
            _definition.StationRules.TryGetValue(station.StationId, out var rule);
            foreach (var (items, point) in new[] { (DrawerResultMetrics, false), (DrawerPointMetrics, true) })
                UpdateChoices(items, CsvTemplateDefinition.AllMetrics.Where(m => m.Point == point).Select(m => (m.Id, m.SelectionLabel, "", active.Contains(m.Id), m.Unit, "common",
                    rule?.Include.Contains(m.Id) == true ? BarChip.Language.LangService.Instance.GetValue("UiAddIndividually") : rule?.Exclude.Contains(m.Id) == true ? BarChip.Language.LangService.Instance.GetValue("UiExcludeIndividually") : "")), ChangeStationMetric);
            DrawerSummary = BarChip.Language.LangService.Instance.Format("Ui0MeasurementPoints1OutputColumns", selected.Count, OutputColumns.Count(c => c.Group == _drawerStation)) + (_definition.PointSelections.ContainsKey(_drawerStation) ? BarChip.Language.LangService.Instance.GetValue("UiPointModeManualSelection") : BarChip.Language.LangService.Instance.GetValue("UiPointModeAllConfiguredPoints"));
        }
        if (IsColumnDrawer)
        {
            SelectedOutputColumn = OutputColumns.FirstOrDefault(c => c.Key == _drawerColumn);
            if (SelectedOutputColumn is not { } column) { CloseOverlay(); return; }
            DrawerTitle = BarChip.Language.LangService.Instance.GetValue("UiEditThisColumn"); DrawerIntro = BarChip.Language.LangService.Instance.GetValue("UiSource2") + column.Condition + " / " + column.Label;
            DrawerSummary = BarChip.Language.LangService.Instance.GetValue("UiChangingHeadersDoesNotChangeDataSourcesStationsAnd");
            RaisePropertyChanged(nameof(ColumnFormat)); RaisePropertyChanged(nameof(CanApplyAllFormats)); RaisePropertyChanged(nameof(ColumnPosition)); RaisePropertyChanged(nameof(CanEditColumnSource));
        }
    }
    /// <summary>
    /// 修改指定工位对共用指标的包含或排除规则。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <param name="on">是否启用。</param>
    private void ChangeStationMetric(string id, bool on) => Change(s =>
    {
        if (!s.StationRules.TryGetValue(_drawerStation, out var rule)) s.StationRules[_drawerStation] = rule = new();
        rule.Include.Remove(id); rule.Exclude.Remove(id);
        if (on && !s.Metrics.Contains(id)) rule.Include.Add(id); if (!on && s.Metrics.Contains(id)) rule.Exclude.Add(id);
        if (on) s.ExcludedColumns.RemoveAll(k => k.StartsWith(_drawerStation + "|") && k.EndsWith("|" + id));
    });
    /// <summary>
    /// 重置工位。
    /// </summary>
    [RelayCommand] private void ResetStation() => Change(s => { s.StationRules.Remove(_drawerStation); s.PointSelections.Remove(_drawerStation); s.ExcludedColumns.RemoveAll(k => k.StartsWith(_drawerStation + "|")); });
    /// <summary>
    /// 重置当前列。
    /// </summary>
    [RelayCommand] private void ResetColumn() => Change(s => s.Overrides.Remove(_drawerColumn));
    /// <summary>
    /// 移除当前列。
    /// </summary>
    [RelayCommand] private void RemoveColumn()
    {
        if (SelectedOutputColumn is not { } column) return;
        Change(s => { if (column.Group == "common") s.Common.Remove(column.Metric); else Select(s.ExcludedColumns, column.Key, true); }); CloseOverlay();
    }
    /// <summary>
    /// 移动数据列左移。
    /// </summary>
    [RelayCommand] private void MoveColumnLeft() => MoveColumn(-1);
    /// <summary>
    /// 移动数据列右移。
    /// </summary>
    [RelayCommand] private void MoveColumnRight() => MoveColumn(1);
    /// <summary>
    /// 移动当前列。
    /// </summary>
    /// <param name="delta">滚轮或移动的增量。</param>
    private void MoveColumn(int delta)
    {
        if (SelectedOutputColumn is not { } column) return;
        Change(s => s.PlaceColumn(column.Key, OutputColumns.IndexOf(column) + 1 + delta));
    }
    /// <summary>
    /// 应用全部列的格式。
    /// </summary>
    [RelayCommand] private void ApplyAllFormats()
    {
        if (SelectedOutputColumn is not { Group: not "common" } column) return;
        Change(s =>
        {
            var metric = CsvTemplateDefinition.AllMetrics.Single(m => m.Id == column.Metric);
            foreach (var station in s.StationSnapshots)
            foreach (var key in metric.Point ? station.Points.Where(p => p.SourceId == metric.SourceId).Select(p => CsvTemplateDefinition.Key(station.StationId, p.Key, metric.Id)) : [CsvTemplateDefinition.Key(station.StationId, null, metric.Id)])
            { if (!s.Overrides.TryGetValue(key, out var edit)) s.Overrides[key] = edit = new(); edit.Format = ColumnFormat; }
        });
    }
}

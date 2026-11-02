using BarChip.View.Services.Csv;
using System.Collections.ObjectModel;
using BarChip.View.Models;
using BarChip.View.Models.Csv;
using BarChip.View.ViewModels.Csv;
using CommunityToolkit.Mvvm.Input;
using FileOperation.Csv;

namespace BarChip.View.ViewModels;

public partial class CsvTemplateDesignerViewModel
{
    private bool _refreshing;
    private string? _editKey, _publicId;
    private int? _invalidColumn;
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
    [Language.LocalizedProperty] public string ModelName => _context.ActiveModel?.Name ?? Language.LangService.Instance.GetValue("UiCurrentModel");
    /// <summary>
    /// 保存状态提示。
    /// </summary>
    [Language.LocalizedProperty] public string SaveStatus => IsDirty ? Language.LangService.Instance.GetValue("DbModified") : _persisted ? Language.LangService.Instance.GetValue("UiSavedToCurrentModel") : Language.LangService.Instance.GetValue("UiNotSavedYet");
    /// <summary>
    /// 数据来源摘要。
    /// </summary>
    [Language.LocalizedProperty] public string SourceSummary => Language.LangService.Instance.Format("Ui0SourcesSampleResultsFor3Chips", CsvPublicFieldCatalog.Fields.Count);
    /// <summary>
    /// 摘要信息。
    /// </summary>
    [Language.LocalizedProperty] public string Summary => Language.LangService.Instance.Format("Ui1Bar3Chips0Stations1Columns", _definition.Stations.Count, OutputColumns.Count);
    /// <summary>
    /// 工位数量。
    /// </summary>
    [Language.LocalizedProperty] public string StationCount => Language.LangService.Instance.Format("Ui0Selected", _definition.Stations.Count);
    /// <summary>
    /// 测试条件摘要。
    /// </summary>
    public string ConditionSummary => string.Join("　 ", _definition.Stations.Select(id =>
    {
        var station = _definition.StationSnapshots.Single(s => s.StationId == id);
        return station.Code + " · " + string.Join(" / ", station.Points.Select(p => p.Label()));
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
        Message = Language.LangService.Instance.GetValue("UiUnavailableFieldsWereRemovedFromTheDraftYouCan");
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
    public static IReadOnlyList<CsvEditorOptionViewModel> NamingChoices { get; } = [new("code", Language.LangService.Instance.GetValue("UiStationExportName")), new("label", Language.LangService.Instance.GetValue("UiStationMetricName")), new("suffix", Language.LangService.Instance.GetValue("UiExportNameStation"))];
    /// <summary>
    /// 可选数值格式。
    /// </summary>
    public static IReadOnlyList<CsvEditorOptionViewModel> NumberFormats { get; } = [new("raw", Language.LangService.Instance.GetValue("UiRawValue")), .. Enumerable.Range(0, 7).Select(i => new CsvEditorOptionViewModel(i.ToString(), i + Language.LangService.Instance.GetValue("UiDecimalPlaces")))];
    /// <summary>
    /// CSV 字段分隔符可选项。
    /// </summary>
    public static IReadOnlyList<CsvEditorOptionViewModel> DelimiterChoices { get; } = [new(",", Language.LangService.Instance.GetValue("UiComma")), new(";", Language.LangService.Instance.GetValue("UiSemicolon")), new("\t", "Tab")];
    /// <summary>
    /// 工位可选项。
    /// </summary>
    public ObservableCollection<CsvEditorChoiceViewModel> StationChoices { get; } = [];
    /// <summary>
    /// 普通结果输出指标。
    /// </summary>
    public ObservableCollection<CsvEditorChoiceViewModel> ResultMetrics { get; } = [];
    /// <summary>
    /// 测量点输出指标。
    /// </summary>
    public ObservableCollection<CsvEditorChoiceViewModel> PointMetrics { get; } = [];
    /// <summary>
    /// 最终输出列。
    /// </summary>
    public ObservableCollection<CsvPreviewColumnViewModel> OutputColumns { get; } = [];
    /// <summary>
    /// 输出列分组。
    /// </summary>
    public ObservableCollection<CsvPreviewGroupViewModel> OutputGroups { get; } = [];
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
    /// 更新可选项。
    /// </summary>
    /// <param name="target">需要按新顺序更新的界面集合。</param>
    /// <param name="values">值集合。</param>
    /// <param name="callback">执行回调。</param>
    private void UpdateChoices(ObservableCollection<CsvEditorChoiceViewModel> target, IEnumerable<(string Key, string Label, string Detail, bool Selected, string Unit, string Tone, string Badge)> values, Action<string, bool> callback)
    {
        var result = values.Select(v =>
        {
            var choice = target.FirstOrDefault(c => c.Key == v.Key) ?? new CsvEditorChoiceViewModel(v.Key, callback);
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
            RefreshPublicFields();
            var stations = CsvTemplateDefinition.Conditions(_catalog).Concat(_definition.StationSnapshots.Where(s => _definition.Stations.Contains(s.StationId) && _catalog.Stations.All(l => l.Key != s.StationId))).ToArray();
            UpdateChoices(StationChoices, stations.Select(s => (s.StationId, s.Code + "   " + s.Name,
                _catalog.Stations.All(l => l.Key != s.StationId) ? Language.LangService.Instance.GetValue("UiStationIsUnavailableSelectAgain") : s.Points.Count == 0 ? Language.LangService.Instance.GetValue("UiNoMeasurementPoints") : string.Join(" / ", s.Points.Select(p => p.Label())),
                _definition.Stations.Contains(s.StationId), "", Tone(s.Code), "")), (id, on) => Change(s =>
                { if (s.StationSnapshots.All(x => x.StationId != id)) s.StationSnapshots.Add(stations.Single(x => x.StationId == id)); Select(s.Stations, id, on); }));
            foreach (var (items, point) in new[] { (ResultMetrics, false), (PointMetrics, true) })
                UpdateChoices(items, CsvTemplateDefinition.AllMetrics.Where(m => m.Point == point).Select(m =>
                    (m.Id, m.SelectionLabel, m.Point ? Language.LangService.Instance.GetValue("UiEachSelectedMeasurementPointAtEachStation") : Language.LangService.Instance.GetValue("UiScalarTestResultsForEachStation"), _definition.Metrics.Contains(m.Id), m.Unit, "common", "")),
                    (id, on) => Change(s => Select(s.Metrics, id, on)));
            var template = _definition.CompileEditorLayout(out var columnKeys);
            var columns = template.Columns.Select((column, index) =>
            {
                var value = column.Value; var common = value.Source != CsvValueSource.Test;
                var key = columnKeys[index];
                var item = OutputColumns.FirstOrDefault(c => c.Key == key) ?? new CsvPreviewColumnViewModel(key,
                    (id, header) => Change(s => { if (!s.Overrides.TryGetValue(id, out var edit)) s.Overrides[id] = edit = new(); edit.Header = header; }, "header:" + key));
                item.Position = index + 1; item.SetHeader(column.Header); item.Group = common ? "common" : value.TestKey;
                item.Metric = common ? key[7..] : key.Split('|')[2];
                var station = _definition.StationSnapshots.FirstOrDefault(s => s.StationId == value.TestKey);
                var point = station?.Points.FirstOrDefault(p => p.Key == key.Split('|')[1]);
                var metric = CsvTemplateDefinition.AllMetrics.FirstOrDefault(m => m.Id == item.Metric);
                item.Tone = Tone(station?.Code);
                item.Condition = common ? PublicInfo(item.Metric).Source : point?.Label() ?? Language.LangService.Instance.GetValue("UiScalarResults");
                item.Label = common ? PublicInfo(item.Metric).Label : Language.LangService.Instance.TranslateDisplay(metric!.Label) + (metric.Unit.Length > 0 ? " · " + metric.Unit : "");
                item.BindingText = value.Source == CsvValueSource.Literal ? Language.LangService.Instance.GetValue("UiFixedContent") + value.Text : common ? (value.Source == CsvValueSource.Common ? Language.LangService.Instance.GetValue("UiCurrentChip2") : Language.LangService.Instance.GetValue("UiFileCommonFields")) + value.Path
                    : Language.LangService.Instance.Format("UiStation03", value.TestKey) + (point is null ? value.Path : Language.LangService.Instance.Format("UiMeasurementPoint012", point.PointId, value.CollectionPath, value.Path));
                item.Error = string.IsNullOrWhiteSpace(column.Header) ? Language.LangService.Instance.GetValue("UiEnterAHeader") : _invalidColumn == index ? Error
                    : common && value.Source != CsvValueSource.Literal && !_catalog.PublicFields.Any(f => f.Source == value.Source && f.Path == value.Path) ? Language.LangService.Instance.GetValue("UiSelectSourceAgain") : "";
                return item;
            }).ToArray(); Reconcile(OutputColumns, columns);
            var segments = new List<List<CsvPreviewColumnViewModel>>();
            foreach (var column in columns)
            { if (segments.Count == 0 || segments[^1][0].Group != column.Group) segments.Add([]); segments[^1].Add(column); }
            Reconcile(OutputGroups, segments.Select(segment =>
            {
                var id = segment[0].Group; var key = segment[0].Key;
                var group = OutputGroups.FirstOrDefault(g => g.Key == key) ?? new() { Key = key, GroupId = id };
                var station = _definition.StationSnapshots.FirstOrDefault(s => s.StationId == id);
                group.Label = station is null ? Language.LangService.Instance.GetValue("UiCommonFields") : station.Code + " · " + station.Name; group.Tone = Tone(station?.Code);
                group.Width = segment.Count * 160; return group;
            }).ToArray());
            InfoRows.Clear();
            for (var i = 0; i < template.PreambleRows.Count; i++)
            {
                var row = Preview?.Rows[i] ?? template.PreambleRows[i].Select(c => c.Source == CsvValueSource.Literal ? c.Text : "").ToArray();
                var fieldId = i < _definition.FileFields.Count ? _definition.FileFields[i] : "";
                InfoRows.Add(new(i + 1, row.FirstOrDefault() ?? "", string.Join("    ", row.Skip(1)), row.Count == 0,
                    fieldId));
            }
            DataRows.Clear();
            for (var i = 0; i < 3; i++) DataRows.Add(new(HeaderLine + i + 1, Preview?.Rows[HeaderLine + i]
                ?? columns.Select(_ => NeedsSync ? Language.LangService.Instance.GetValue("UiSyncNeeded") : "").ToArray(), i % 2 == 0));
            Tokens.Clear(); foreach (var group in OutputGroups) Tokens.Add(new(group.Label + " " + (group.Width / 160) + Language.LangService.Instance.GetValue("UiColumns2"), group.Tone));
            Notes.Clear(); foreach (var (note, i) in _definition.Notes.Select((n, i) => (n, i))) Notes.Add(new(i, note.Label + (note.Value.Length > 0 ? " · " + note.Value : "")));
            RefreshSelection(); RefreshWorkspace();
            foreach (var name in new[] { nameof(ModelName), nameof(SaveStatus), nameof(SourceSummary), nameof(Summary), nameof(StationCount), nameof(ConditionSummary), nameof(HeaderLine), nameof(HasColumns),
                nameof(HasError), nameof(HasMessage), nameof(HasUnavailableMetrics), nameof(NeedsSync), nameof(TemplateName), nameof(Naming), nameof(ArrayStartIndex), nameof(Decimals), nameof(Delimiter), nameof(Blank), nameof(UseStationPrefix), nameof(ShowCondition),
                nameof(CsvText), nameof(HasNoStations) }) RaisePropertyChanged(name);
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
    [RelayCommand] private async Task ImportTemplateAsync() { try { await ImportAsync(); } catch (Exception ex) { Message = ex.Message; Notify(); } }
    /// <summary>
    /// 选择路径并导出当前模板配置文件。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand(CanExecute = nameof(CanOutput))] private async Task ExportTemplateFileAsync() { try { await ExportTemplateAsync(); Notify(); } catch (Exception ex) { Message = ex.Message; Notify(); } }
    /// <summary>
    /// 将当前模板的示例数据导出为 CSV 文件。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand(CanExecute = nameof(CanOutput))] private async Task ExportExampleAsync() { try { await ExportSampleAsync(); Notify(); } catch (Exception ex) { Message = ex.Message; Notify(); } }
    /// <summary>
    /// 刷新模板中的工位和测量条件快照。
    /// </summary>
    [RelayCommand] private void SynchronizeConditions() => Change(s =>
    {
        foreach (var current in CsvTemplateDefinition.Conditions(_catalog))
        {
            var index = s.StationSnapshots.FindIndex(old => old.StationId == current.StationId);
            if (index >= 0) s.StationSnapshots[index] = current; else s.StationSnapshots.Add(current);
        }
        // 同步只处理工位/点位变化，不能顺便删除当前模型已不可用的字段。
        s.ColumnOrder.RemoveAll(k => !s.IsColumnKeyValid(k));
        foreach (var key in s.Overrides.Keys.Where(k => !s.IsColumnKeyValid(k)).ToArray()) s.Overrides.Remove(key);
    });

    /// <summary>
    /// 浮层。
    /// </summary>
    public string Overlay { get; private set { if (SetProperty(ref field, value)) foreach (var name in new[] { nameof(IsOverlayOpen), nameof(IsPublicOpen), nameof(IsCatalogOpen), nameof(IsNoteOpen), nameof(IsCsvOpen), nameof(IsColumnOpen) }) RaisePropertyChanged(name); } } = "";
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
    public bool IsCatalogOpen => Overlay == "catalog";
    /// <summary>
    /// 说明行编辑窗口是否打开。
    /// </summary>
    public bool IsNoteOpen => Overlay == "note";
    /// <summary>
    /// 是否显示 CSV 文本预览。
    /// </summary>
    public bool IsCsvOpen => Overlay == "csv";
    /// <summary>表头改名使用独立草稿，取消窗口不修改模板。</summary>
    public bool IsColumnOpen => Overlay == "column";
    /// <summary>
    /// 关闭浮层。
    /// </summary>
    [RelayCommand] private void CloseOverlay() { Overlay = ""; EndEdit(); }
    /// <summary>
    /// 显示当前模板生成的 CSV 文本预览。
    /// </summary>
    [RelayCommand] private void ShowCsv() { if (CanOutput()) Overlay = "csv"; }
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
        if (string.IsNullOrWhiteSpace(NoteLabel)) { NoteError = Language.LangService.Instance.GetValue("UiEnterNoteText"); return; }
        try { var definition = Definition; definition.Notes.Add(new() { Label = NoteLabel, Value = NoteValue }); UpdateDefinition(definition.Json()); CloseOverlay(); }
        catch (Exception ex) { NoteError = ex.Message; }
    }
    /// <summary>
    /// 移除说明行。
    /// </summary>
    /// <param name="note">说明行。</param>
    [RelayCommand] private void RemoveNote(CsvEditorNote note) => Change(s => s.Notes.RemoveAt(note.Index));

    private string _selectedColumnKey = "";
    public CsvPreviewColumnViewModel? SelectedOutputColumn { get; private set => SetProperty(ref field, value); }

    private void RefreshSelection()
    {
        SelectedOutputColumn = OutputColumns.FirstOrDefault(column => column.Key == _selectedColumnKey);
        if (SelectedOutputColumn is null) _selectedColumnKey = "";
        foreach (var column in OutputColumns) column.IsSelected = column.Key == _selectedColumnKey;
        RaisePropertyChanged(nameof(HasColumnSelection));
    }
}

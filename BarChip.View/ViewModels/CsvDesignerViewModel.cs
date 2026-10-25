using System.Collections.ObjectModel;
using System.Data;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using BarChip.View.Models;
using BarChip.View.Services;
using CommunityToolkit.Mvvm.Input;
using FileOperation.Csv;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Prism.Mvvm;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;
using BarChip.View.Store;

namespace BarChip.View.ViewModels;

public partial class CsvDesignerViewModel : BindableBase, INavigationAware, IModelDraft
{
    private readonly CsvDesignerStore _store;
    private readonly Stack<string> _undo = new(), _redo = new();
    private Dictionary<string, string?> _conditions = new(StringComparer.Ordinal);
    private bool _applying, _initialized;
    private string _lastState = "", _savedState = "", _editKey = "";
    public CsvDesignerViewModel(AppContext context) : this(context.CsvDesigner) => context.RegisterModelDraft(this);
    internal CsvDesignerViewModel(CsvDesignerStore store)
    {
        _store = store;
        Apply(Example(true));
    }

    public ObservableCollection<CsvFieldEditor> Fields { get; } = new();
    public ObservableCollection<string> Prefixes { get; } = new();
    public ObservableCollection<CsvChoice<string>> DelimiterChoices { get; } = new(Delimiters);
    public ObservableCollection<CsvConditionEditor> Conditions { get; } = new();
    public CsvFieldEditor? SelectedField { get; set { if (SetProperty(ref field, value)) RefreshCommands(); } }
    public bool IsAggregate { get; set { if (SetProperty(ref field, value)) Edited("mode"); } } = true;
    public string SplitChar { get; set { if (SetProperty(ref field, value)) Edited("delimiter"); } } = ",";
    public string HeaderJoinChar { get; set { if (SetProperty(ref field, value)) Edited("join"); } } = "_";
    public string ResultCountText { get; set { if (SetProperty(ref field, value)) Edited("count"); } } = "3";
    public string NewPrefix { get; set => SetProperty(ref field, value); } = "";
    public bool IsBusy { get; private set { if (SetProperty(ref field, value)) { RaisePropertyChanged(nameof(CanEdit)); RefreshCommands(); } } }
    public bool CanEdit => _initialized && !IsBusy;
    public bool IsDirty { get; private set => SetProperty(ref field, value); }
    public bool HasUnsavedChanges => _initialized && IsDirty;

    public async Task SavePendingAsync()
    {
        if (!HasUnsavedChanges) return;
        var saved = Capture();
        await _store.SaveAsync(Snapshot());
        _savedState = saved;
        IsDirty = Capture() != saved;
        RaisePropertyChanged(nameof(SaveStatus));
    }

    public async Task ReloadForModelAsync()
    {
        var state = await _store.LoadAsync() ?? Example(true);
        _undo.Clear(); _redo.Clear();
        Apply(state);
        _savedState = Capture();
        _initialized = true;
        IsDirty = false;
        IsPreviewOpen = IsPreviewFullscreen = IsConditionsOpen = false;
        RaisePropertyChanged(nameof(CanEdit));
        RefreshCommands();
    }
    public string SaveStatus => IsDirty ? "未保存" : "已保存";
    public string Error { get; private set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(HasError)); } } = "";
    public bool HasError => Error.Length > 0;
    public string Notice { get; private set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(HasNotice)); } } = "";
    public bool HasNotice => Notice.Length > 0;
    public string Message { get; private set => SetProperty(ref field, value); } = "";
    public string FieldSummary => $"{Fields.Count} 个字段";
    public string SourceSummary => $"{Fields.Count(f => !f.Side)} 公共 · {Fields.Count(f => f.Side)} 测试 · {Fields.Where((f, i) => f.Side && (i == 0 || !Fields[i - 1].Side)).Count()} 区块";
    public string ColumnSummary => $"{Headings.Count} 列";
    public string PrefixSummary => string.Join("   ", Enumerable.Range(0, Math.Min(ParseCount(), 4)).Select(i => $"{i + 1} → {(Prefixes.Count > 0 ? Prefixes[Math.Min(i, Prefixes.Count - 1)] : "—")}"));
    public string ConditionSummary => $"条件后缀 · {_conditions.Count(c => !string.IsNullOrWhiteSpace(c.Value))}";
    public bool IsPreviewOpen { get; set => SetProperty(ref field, value); }
    public bool IsPreviewFullscreen { get; set => SetProperty(ref field, value); }
    public bool IsConditionsOpen { get; set => SetProperty(ref field, value); }
    public int PreviewTab { get; set => SetProperty(ref field, value); }
    public DataView? PreviewData { get; private set => SetProperty(ref field, value); }
    public IReadOnlyList<CsvPreviewHeading> Headings { get; private set => SetProperty(ref field, value); } = [];
    public string HeaderText { get; private set => SetProperty(ref field, value); } = "";
    public string CsvText { get; private set => SetProperty(ref field, value); } = "";
    public string JsonText { get; private set => SetProperty(ref field, value); } = "";

    public static IReadOnlyList<CsvChoice<bool>> Modes { get; } = [new(true, "聚合导出"), new(false, "普通导出")];
    public static IReadOnlyList<CsvChoice<bool>> Sources { get; } = [new(false, "公共数据"), new(true, "测试结果")];
    public static IReadOnlyList<CsvChoice<string>> Delimiters { get; } = [new(",", "逗号 ,"), new(";", "分号 ;"), new("\t", "Tab"), new("|", "竖线 |")];
    private int ParseCount() => int.TryParse(ResultCountText, out var n) && n is >= 0 and <= 20 ? n : 0;
    public CsvProfile Profile() => new() { SplitChar = SplitChar, HeaderJoinChar = HeaderJoinChar, Prefix = Prefixes.ToArray(), Items = Fields.Select(f => f.Snapshot()).ToList() };
    public CsvDesignerState Snapshot() => new() { Profile = Profile(), IsAggregate = IsAggregate, ResultCount = ParseCount(), HeaderConditions = new(_conditions, StringComparer.Ordinal) };
    private string Capture() => JsonConvert.SerializeObject(new { State = Snapshot(), CountText = ResultCountText });
    private void Restore(string json) { var value = JObject.Parse(json); Apply(value["State"]!.ToObject<CsvDesignerState>()!, value["CountText"]!.Value<string>()); }

    [RelayCommand]
    private async Task LoadedAsync()
    {
        if (_initialized || IsBusy) return;
        IsBusy = true;
        try
        {
            var saved = await _store.LoadAsync();
            if (saved is not null) { Apply(saved); _savedState = Capture(); }
            _initialized = true;
            Refresh();
        }
        catch (Exception ex) { Error = "无法加载 CSV 配置：" + ex.GetBaseException().Message; }
        finally { IsBusy = false; RaisePropertyChanged(nameof(CanEdit)); }
    }

    private void Apply(CsvDesignerState state, string? countText = null)
    {
        _applying = true;
        try
        {
            foreach (var f in Fields) f.Edited -= FieldEdited;
            Fields.Clear(); Prefixes.Clear();
            if (DelimiterChoices.All(c => c.Value != state.Profile.SplitChar)) DelimiterChoices.Add(new(state.Profile.SplitChar, "自定义 " + state.Profile.SplitChar));
            IsAggregate = state.IsAggregate; SplitChar = state.Profile.SplitChar; HeaderJoinChar = state.Profile.HeaderJoinChar;
            ResultCountText = countText ?? state.ResultCount.ToString(CultureInfo.InvariantCulture);
            foreach (var p in state.Profile.Prefix) Prefixes.Add(p);
            foreach (var f in state.Profile.Items)
            {
                var editor = new CsvFieldEditor { ColumnName = f.ColumnName, PropertyName = f.PropertyName, Side = f.Side };
                editor.Edited += FieldEdited; Fields.Add(editor);
            }
            _conditions = new(state.HeaderConditions, StringComparer.Ordinal); SelectedField = Fields.FirstOrDefault();
            IsConditionsOpen = false; _editKey = "";
        }
        finally { _applying = false; }
        _lastState = Capture(); Refresh();
    }

    private void FieldEdited(object? sender, EventArgs e) => Edited("field:" + Fields.IndexOf((CsvFieldEditor)sender!));
    public void EndEdit() => _editKey = "";
    private void Edited(string key)
    {
        if (_applying) return;
        if (_editKey != key || key.Length == 0) { _undo.Push(_lastState); _redo.Clear(); }
        _editKey = key; _lastState = Capture(); Refresh();
    }

    private void Refresh()
    {
        for (var i = 0; i < Fields.Count; i++) Fields[i].Number = i + 1;
        Error = ""; Notice = "";
        JsonText = JsonConvert.SerializeObject(Profile(), Formatting.Indented);
        try
        {
            if (!int.TryParse(ResultCountText, out var count) || count is < 0 or > 20) throw new ArgumentException("预览测试次数必须为 0–20 的整数。");
            var columns = new CsvExport().PreviewHeaders(Profile(), IsAggregate ? count : null, _conditions);
            Headings = columns.Select((c, i) => new CsvPreviewHeading(ColumnLetter(i), c.Header, c.TestResultIndex is { } r ? $"第 {r + 1} 次 · {Prefixes[Math.Min(r, Prefixes.Count - 1)]}" : "公共数据", c.TestResultIndex.HasValue)).ToArray();
            HeaderText = string.Join(SplitChar, columns.Select(c => Escape(c.Header)));
            var table = new DataTable();
            for (var i = 0; i < columns.Count; i++) table.Columns.Add("C" + i, typeof(string));
            for (var r = 0; r < 3 && columns.Count > 0; r++) table.Rows.Add(columns.Select(c => Sample(c, r)).ToArray());
            PreviewData = table.DefaultView;
            CsvText = HeaderText + "\r\n" + string.Join("", Enumerable.Range(0, columns.Count == 0 ? 0 : 3).Select(r => string.Join(SplitChar, columns.Select(c => Escape(Sample(c, r)))) + "\r\n"));
            var duplicate = columns.GroupBy(c => c.Header, StringComparer.Ordinal).Count(g => g.Count() > 1);
            var keys = Fields.Where(f => f.Side).SelectMany(f => Enumerable.Range(0, IsAggregate ? count : 0).Select(r => $"{r}:{f.ColumnName}")).ToHashSet(StringComparer.Ordinal);
            var ignored = _conditions.Count(c => !string.IsNullOrWhiteSpace(c.Value) && !keys.Contains(c.Key));
            Notice = string.Join(" · ", new[] { duplicate > 0 ? $"{duplicate} 种重复表头，按列位置区分" : "", ignored > 0 ? $"{ignored} 项条件未匹配" : "" }.Where(s => s.Length > 0));
        }
        catch (Exception ex)
        {
            Error = ex.GetBaseException().Message.Split(" (Parameter", StringSplitOptions.None)[0]; Headings = []; PreviewData = null; HeaderText = ""; CsvText = "";
        }
        IsDirty = Capture() != _savedState;
        foreach (var name in new[] { nameof(SaveStatus), nameof(FieldSummary), nameof(SourceSummary), nameof(ColumnSummary), nameof(PrefixSummary), nameof(ConditionSummary) }) RaisePropertyChanged(name);
        RefreshCommands();
    }

    private void RefreshCommands()
    {
        SaveCommand.NotifyCanExecuteChanged(); ExportJsonCommand.NotifyCanExecuteChanged(); ExportCsvCommand.NotifyCanExecuteChanged(); CopyHeaderCommand.NotifyCanExecuteChanged();
        UndoCommand.NotifyCanExecuteChanged(); RedoCommand.NotifyCanExecuteChanged(); AddFieldCommand.NotifyCanExecuteChanged(); MoveUpCommand.NotifyCanExecuteChanged(); MoveDownCommand.NotifyCanExecuteChanged();
    }
    private bool CanOutput() => CanEdit && !HasError;
    private bool CanUndo() => CanEdit && _undo.Count > 0;
    private bool CanRedo() => CanEdit && _redo.Count > 0;
    private bool CanAdd() => CanEdit && Fields.Count < 100;
    private bool CanMoveUp(CsvFieldEditor? item) => CanEdit && Fields.IndexOf(item ?? SelectedField!) > 0;
    private bool CanMoveDown(CsvFieldEditor? item) => CanEdit && (item ?? SelectedField) is { } f && Fields.IndexOf(f) >= 0 && Fields.IndexOf(f) < Fields.Count - 1;

    [RelayCommand(CanExecute = nameof(CanUndo))] private void Undo() { _redo.Push(Capture()); Restore(_undo.Pop()); }
    [RelayCommand(CanExecute = nameof(CanRedo))] private void Redo() { _undo.Push(Capture()); Restore(_redo.Pop()); }
    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void AddField()
    {
        var n = 1; while (Fields.Any(f => f.ColumnName == "Column" + n)) n++;
        var item = new CsvFieldEditor { ColumnName = "Column" + n, PropertyName = "Property" + n };
        item.Edited += FieldEdited; Fields.Add(item); SelectedField = item; Edited("");
    }
    [RelayCommand] private void RemoveField(CsvFieldEditor? field)
    {
        if (!CanEdit || field is null) return;
        var index = Fields.IndexOf(field); field.Edited -= FieldEdited; Fields.Remove(field);
        SelectedField = Fields.ElementAtOrDefault(Math.Min(index, Fields.Count - 1)); Edited("");
    }
    public void MoveField(CsvFieldEditor field, int target)
    {
        if (!CanEdit) return;
        var index = Fields.IndexOf(field); target = Math.Clamp(target, 0, Fields.Count - 1);
        if (index < 0 || index == target) return;
        Fields.Move(index, target); SelectedField = field; Edited("");
    }
    [RelayCommand(CanExecute = nameof(CanMoveUp))] private void MoveUp(CsvFieldEditor? field) { if ((field ?? SelectedField) is { } f) MoveField(f, Fields.IndexOf(f) - 1); }
    [RelayCommand(CanExecute = nameof(CanMoveDown))] private void MoveDown(CsvFieldEditor? field) { if ((field ?? SelectedField) is { } f) MoveField(f, Fields.IndexOf(f) + 1); }
    [RelayCommand] private void AddPrefix()
    {
        var text = NewPrefix.Trim();
        if (text.Length == 0 || Prefixes.Contains(text)) { Message = "前缀不能为空或重复。"; return; }
        Prefixes.Add(text); NewPrefix = ""; Message = ""; Edited("");
    }
    [RelayCommand] private void RemovePrefix(string? prefix) { if (prefix is not null && Prefixes.Remove(prefix)) Edited(""); }
    [RelayCommand] private void LoadExample(string? mode)
    {
        _undo.Push(Capture()); _redo.Clear(); Apply(Example(mode != "normal")); Message = "已加载示例";
    }
    [RelayCommand] private void TogglePreview() { IsPreviewOpen = !IsPreviewOpen; if (!IsPreviewOpen) IsPreviewFullscreen = false; }
    [RelayCommand] private void ToggleFullscreen() { IsPreviewOpen = true; IsPreviewFullscreen = !IsPreviewFullscreen; }
    [RelayCommand] private void CloseOverlays() { if (IsConditionsOpen) IsConditionsOpen = false; else if (IsPreviewFullscreen) IsPreviewFullscreen = false; else IsPreviewOpen = false; }
    [RelayCommand] private void OpenConditions()
    {
        foreach (var c in Conditions) c.Edited -= ConditionEdited;
        Conditions.Clear();
        foreach (var r in Enumerable.Range(0, IsAggregate ? ParseCount() : 0))
            foreach (var name in Fields.Where(f => f.Side).Select(f => f.ColumnName).Distinct(StringComparer.Ordinal))
            {
                var key = $"{r}:{name}";
                var c = new CsvConditionEditor { Key = key, Test = $"第 {r + 1} 次", Value = _conditions.GetValueOrDefault(key) ?? "" };
                c.Edited += ConditionEdited; Conditions.Add(c);
            }
        IsConditionsOpen = true;
    }
    private void ConditionEdited(object? sender, EventArgs e)
    {
        var c = (CsvConditionEditor)sender!;
        if (c.Value.Length == 0) _conditions.Remove(c.Key); else _conditions[c.Key] = c.Value;
        Edited("condition:" + c.Key);
    }
    [RelayCommand] private void ClearConditions() { _conditions.Clear(); Edited(""); OpenConditions(); }
    [RelayCommand] private void CopyConditions() => Copy(JsonConvert.SerializeObject(_conditions, Formatting.Indented));
    [RelayCommand(CanExecute = nameof(CanOutput))] private void CopyHeader() => Copy(HeaderText);
    private void Copy(string text) { try { Clipboard.SetText(text); Message = "已复制"; } catch (Exception ex) { Message = "复制失败：" + ex.Message; } }

    [RelayCommand(CanExecute = nameof(CanOutput))]
    private async Task SaveAsync()
    {
        var saved = Capture(); var state = Snapshot(); IsBusy = true;
        try { await _store.SaveAsync(state); _savedState = saved; IsDirty = Capture() != saved; RaisePropertyChanged(nameof(SaveStatus)); Message = "配置已保存"; }
        catch (Exception ex) { Message = "保存失败：" + ex.GetBaseException().Message; }
        finally { IsBusy = false; }
    }
    [RelayCommand] private async Task ImportAsync()
    {
        var dialog = new OpenFileDialog { Filter = "CSV 配置 (*.json)|*.json", Title = "导入 CSV 配置" };
        if (dialog.ShowDialog() != true) return;
        try { if (new FileInfo(dialog.FileName).Length > 1024 * 1024) throw new InvalidDataException("配置文件不能超过 1 MB。"); ImportJson(await File.ReadAllTextAsync(dialog.FileName)); Message = "已导入 " + Path.GetFileName(dialog.FileName); }
        catch (Exception ex) { Message = "导入失败：" + ex.GetBaseException().Message; }
    }
    internal void ImportJson(string json)
    {
        var profile = JsonConvert.DeserializeObject<CsvProfile>(json.TrimStart('\ufeff'), CsvDesignerStore.SafeJson) ?? throw new InvalidDataException("配置不能为空。");
        var state = new CsvDesignerState { Profile = profile, IsAggregate = profile.Items?.Any(i => i?.Side == true) == true, ResultCount = ParseCount() };
        CsvDesignerStore.Validate(state);
        _undo.Push(Capture()); _redo.Clear(); Apply(state); _initialized = true; RaisePropertyChanged(nameof(CanEdit)); RefreshCommands();
    }
    [RelayCommand(CanExecute = nameof(CanOutput))] private async Task ExportJsonAsync() => await ExportAsync("bar-export.json", "JSON 配置|*.json", JsonText, false);
    [RelayCommand(CanExecute = nameof(CanOutput))] private async Task ExportCsvAsync() => await ExportAsync("bar-preview.csv", "CSV 示例|*.csv", CsvText, true);
    private async Task ExportAsync(string fileName, string filter, string text, bool bom)
    {
        var dialog = new SaveFileDialog { FileName = fileName, Filter = filter, Title = "导出 CSV " + (bom ? "示例" : "配置") };
        if (dialog.ShowDialog() != true) return;
        try { await File.WriteAllTextAsync(dialog.FileName, text, new UTF8Encoding(bom)); Message = "已导出 " + Path.GetFileName(dialog.FileName); }
        catch (Exception ex) { Message = "导出失败：" + ex.GetBaseException().Message; }
    }

    private string Escape(string value) => value.Contains(SplitChar, StringComparison.Ordinal) || value.IndexOfAny(['"', '\r', '\n']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    private static string ColumnLetter(int n) { var text = ""; for (n++; n > 0; n = (n - 1) / 26) text = (char)('A' + (n - 1) % 26) + text; return text; }
    private static string Sample(CsvHeaderColumn column, int row)
    {
        if (column.TestResultIndex is not { } r) return column.PropertyName switch { "Id" => $"BAR-{row + 1:000}", "Tester" => row == 2 ? "Tester-B" : "Tester-A", "Name" => new[] { "Test Bar", "Second Bar", "Third Bar" }[row], "Addr" => $"A-{row + 1:00}", "Result.Voltage" => new[] { "3.3", "3.5", "3.4" }[row], _ => "" };
        var values = column.PropertyName switch { "A" => new[] { 1, 3, 11 }, "B" => new[] { 2, 4, 12 }, "C" => new[] { 21, 23, 31 }, "D" => new[] { 22, 24, 32 }, _ => null };
        return values is null ? "" : ((r < 3 ? values[r] : values[2] + (r - 2) * 2) + row * 4).ToString(CultureInfo.InvariantCulture);
    }
    private static CsvDesignerState Example(bool aggregate) => new()
    {
        IsAggregate = aggregate,
        Profile = new CsvProfile
        {
            Prefix = aggregate ? ["H", "N"] : [],
            Items = aggregate
                ? [new() { ColumnName = "Id", PropertyName = "Id" }, new() { ColumnName = "Tester", PropertyName = "Tester" }, new() { ColumnName = "a", PropertyName = "A", Side = true }, new() { ColumnName = "b", PropertyName = "B", Side = true }, new() { ColumnName = "Name", PropertyName = "Name" }, new() { ColumnName = "Addr", PropertyName = "Addr" }, new() { ColumnName = "c", PropertyName = "C", Side = true }, new() { ColumnName = "d", PropertyName = "D", Side = true }]
                : [new() { ColumnName = "Id", PropertyName = "Id" }, new() { ColumnName = "Name", PropertyName = "Name" }, new() { ColumnName = "Voltage", PropertyName = "Result.Voltage" }]
        }
    };
    public bool IsNavigationTarget(NavigationContext context) => true;
    public void OnNavigatedTo(NavigationContext context) { }
    public void OnNavigatedFrom(NavigationContext context) { IsPreviewOpen = false; IsPreviewFullscreen = false; IsConditionsOpen = false; }
}

using System.IO;
using System.Windows;
using BarChip.PermissionControl;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.Store;
using CommunityToolkit.Mvvm.Input;
using FileOperation.Csv;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Prism.Mvvm;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public partial class CsvTemplateDesignerViewModel : BarChip.Share.Localization.LocalizedBindableBase, INavigationAware, IModelDraft, IModelDraftCheckpoint
{
    private readonly AppContext _context;
    private CsvTemplateCatalog _catalog = new(null);
    private CsvTemplateDefinition _definition = new();
    private readonly Stack<string> _undo = new(), _redo = new();
    private string _saved = "";
    private bool _initialized, _persisted;
    /// <summary>
    /// 初始化 CsvTemplateDesignerViewModel 实例。
    /// </summary>
    /// <param name="context">应用型号与测试参数上下文。</param>
    public CsvTemplateDesignerViewModel(AppContext context)
    {
        _context = context; context.RegisterModelDraft(this);
        WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), AccessChanged);
        WeakEventManager<AppContext, StationConfigurationChangedEventArgs>.AddHandler(context, nameof(context.StationConfigurationChanged), ConfigurationChanged);
        WeakEventManager<AppContext, StationRemovedEventArgs>.AddHandler(context, nameof(context.StationRemoved), StationRemoved);
        WeakEventManager<CsvPublicSources, EventArgs>.AddHandler(context.CsvSources, nameof(CsvPublicSources.Changed), SourcesChanged);
        WeakEventManager<BarChip.Language.LangService, EventArgs>.AddHandler(BarChip.Language.LangService.Instance,
            nameof(BarChip.Language.LangService.LanguageChanged), LanguageChanged);
    }

    // 只重算展示集合，不调用 Change，不改模板定义、用户表头和撤销记录。
    private void LanguageChanged(object? sender, EventArgs e) => RefreshEditor();
    /// <summary>
    /// 是否正在执行操作。
    /// </summary>
    public bool IsBusy { get; private set { if (SetProperty(ref field, value)) { RaisePropertyChanged(nameof(CanEdit)); RaisePropertyChanged(nameof(IsLoading)); RaisePropertyChanged(nameof(HasLoadFailure)); } } }
    /// <summary>
    /// 是否正在加载。
    /// </summary>
    public bool IsLoading => !_initialized && IsBusy;
    /// <summary>
    /// 是否存在加载失败。
    /// </summary>
    public bool HasLoadFailure => !_initialized && !IsBusy && Error.Length > 0;
    /// <summary>
    /// 是否允许编辑。
    /// </summary>
    public bool CanEdit => _initialized && !IsBusy && PermissionSession.Current.CanAccess("Test.Parameters.TemplateCsv");
    /// <summary>
    /// 是否存在未保存的修改。
    /// </summary>
    public bool IsDirty => _initialized && CurrentJson != _saved;
    /// <summary>
    /// 是否存在未保存修改。
    /// </summary>
    public bool HasUnsavedChanges => IsDirty;
    /// <summary>
    /// 错误信息。
    /// </summary>
    public string Error { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 提示或日志消息。
    /// </summary>
    public string Message { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 预览数据。
    /// </summary>
    public CsvDocumentPreview? Preview { get; private set; }
    /// <summary>
    /// CSV 文件的文本预览。
    /// </summary>
    public string CsvText => Preview?.CsvText ?? "";
    /// <summary>
    /// 是否尚未配置工位。
    /// </summary>
    public bool HasNoStations => _catalog.Stations.Count == 0;
    /// <summary>
    /// 当前编辑定义的 JSON 内容。
    /// </summary>
    public string CurrentJson => _definition.Json().ToString(Formatting.None);
    /// <summary>
    /// 配置定义。
    /// </summary>
    public CsvTemplateDefinition Definition => CsvTemplateDefinition.Parse(_definition.Json());
    /// <summary>
    /// 创建当前数据的快照。
    /// </summary>
    /// <returns>当前对象的副本。</returns>
    public CsvDocumentTemplate Snapshot() => _definition.Compile();
    /// <summary>
    /// 在权限变化后刷新可见内容和命令状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void AccessChanged(object? sender, EventArgs e) { RaisePropertyChanged(nameof(CanEdit)); Notify(); }
    /// <summary>
    /// 在配置信息变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ConfigurationChanged(object? sender, StationConfigurationChangedEventArgs e) => SourcesChanged(sender, e);
    /// <summary>
    /// 在工位删除后更新模板中的工位引用。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void StationRemoved(object? sender, StationRemovedEventArgs e) => SourcesChanged(sender, e);
    /// <summary>
    /// 在数据来源集合变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void SourcesChanged(object? sender, EventArgs e)
    {
        if (!_initialized) return;
        if (Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess()) dispatcher.BeginInvoke(new Action(RefreshSources));
        else RefreshSources();
    }
    /// <summary>
    /// 通知绑定目标刷新当前状态。
    /// </summary>
    private void Notify() { RaisePropertyChanged(nameof(CanEdit)); RaisePropertyChanged(nameof(HasLoadFailure)); RaisePropertyChanged(nameof(IsLoading)); RefreshEditor(); RefreshNativeCommands(); }
    /// <summary>
    /// 在页面加载后异步初始化内容。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand] private async Task LoadedAsync()
    {
        if (_initialized || IsBusy) return;
        IsBusy = true;
        try { await _context.InitParam; await LoadModelAsync(); }
        catch (Exception ex) { Error = BarChip.Language.LangService.Instance.GetValue("UiTemplateLoadFailed") + BarChip.Language.LangService.Instance.TranslateMessage(ex.Message); }
        finally { IsBusy = false; Notify(); }
    }
    /// <summary>
    /// 加载型号或编辑模型。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    private async Task LoadModelAsync()
    {
        var catalog = new CsvTemplateCatalog(_context.Condition, _context.CsvSources);
        var loaded = await _context.CsvTemplates.LoadForEditingAsync(catalog);
        _catalog = catalog; _definition = loaded.Definition;
        _persisted = loaded.IsSaved;
        _saved = loaded.IsSaved ? CurrentJson : ""; _initialized = true;
        _undo.Clear(); _redo.Clear(); EndEdit(); CloseOverlay();
        Message = "";
        RefreshPreview();
    }
    /// <summary>
    /// 更新配置定义。
    /// </summary>
    /// <param name="state">运行状态。</param>
    /// <param name="editKey">正在编辑条目的稳定键。</param>
    internal void UpdateDefinition(JObject state, string? editKey = null)
    {
        PermissionSession.Current.Demand("Test.Parameters.TemplateCsv");
        if (!_initialized || IsBusy) throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("UiTemplatePageIsNotReady"));
        var definition = CsvTemplateDefinition.Parse(state); var previous = CurrentJson;
        if (definition.Json().ToString(Formatting.None) == previous) return;
        if (editKey is null || editKey != _editKey) _undo.Push(previous);
        _editKey = editKey; _redo.Clear(); _definition = definition;
        RefreshPreview();
    }
    /// <summary>
    /// 恢复上一条编辑历史。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanUndo))] internal void Undo()
    {
        if (!CanEdit || _undo.Count == 0) return;
        EndEdit(); _redo.Push(CurrentJson); _definition = CsvTemplateDefinition.Parse(JObject.Parse(_undo.Pop())); RefreshPreview(); Notify();
    }
    /// <summary>
    /// 重新应用已撤销的编辑历史。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRedo))] internal void Redo()
    {
        if (!CanEdit || _redo.Count == 0) return;
        EndEdit(); _undo.Push(CurrentJson); _definition = CsvTemplateDefinition.Parse(JObject.Parse(_redo.Pop())); RefreshPreview(); Notify();
    }
    /// <summary>
    /// 恢复初始编辑配置。
    /// </summary>
    [RelayCommand] internal void Reset()
    { if (!CanEdit) return; CloseOverlay(); UpdateDefinition(CsvTemplateDefinition.Create(_catalog).Json()); Notify(); }
    /// <summary>
    /// 刷新数据来源集合。
    /// </summary>
    [RelayCommand] internal void RefreshSources()
    {
        if (!_initialized) return;
        try { _catalog = new(_context.Condition, _context.CsvSources); RefreshPreview(); }
        catch (Exception ex) { Error = BarChip.Language.LangService.Instance.GetValue("UiFailedToReadCommonSources") + BarChip.Language.LangService.Instance.TranslateMessage(ex.Message); Preview = null; }
        Notify();
    }
    /// <summary>
    /// 刷新预览数据。
    /// </summary>
    private void RefreshPreview()
    {
        Preview = null; Error = ""; _invalidColumn = null;
        try
        {
            Error = _definition.CheckSources(_catalog) ?? "";
            if (Error.Length == 0) Preview = new CsvExport().PreviewDocument(Snapshot(), _catalog.DocumentSample, _catalog.SampleRecords());
        }
        catch (Exception ex) { Error = ex.Message; _invalidColumn = (ex as CsvDocumentException)?.ColumnIndex; }
        RaisePropertyChanged(nameof(IsDirty)); RaisePropertyChanged(nameof(HasUnsavedChanges)); RefreshEditor(); RefreshNativeCommands();
    }
    /// <summary>
    /// 判断是否允许输出值。
    /// </summary>
    /// <returns>允许输出值的判断结果。</returns>
    private bool CanOutput() => CanEdit && Error.Length == 0 && Preview is not null;
    /// <summary>
    /// 保存当前作用域内尚未提交的编辑草稿。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task SavePendingAsync()
    {
        PermissionSession.Current.Demand("Test.Parameters.TemplateCsv");
        RefreshSources(); if (Error.Length > 0) throw new InvalidOperationException(Error);
        var template = Snapshot(); var json = CurrentJson; IsBusy = true;
        try
        {
            await _context.CsvTemplates.SaveAsync(template); _saved = json; _persisted = true; Message = BarChip.Language.LangService.Instance.GetValue("UiTemplateSavedToTheCurrentModel");
        }
        finally { IsBusy = false; Notify(); }
    }
    /// <summary>
    /// 异步保存当前编辑内容。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand(CanExecute = nameof(CanOutput))] private async Task SaveAsync()
    { try { await SavePendingAsync(); } catch (Exception ex) { Message = BarChip.Language.LangService.Instance.GetValue("UiSaveFailed") + BarChip.Language.LangService.Instance.TranslateMessage(ex.Message); Notify(); } }
    /// <summary>
    /// 解析导入的模板定义并重建输出列。
    /// </summary>
    /// <param name="json">JSON 配置内容。</param>
    internal void ImportJson(string json)
    {
        PermissionSession.Current.Demand("Test.Parameters.TemplateCsv");
        if (json.Length > 1024 * 1024) throw new InvalidDataException(BarChip.Language.LangService.Instance.GetValue("UiTemplateFileCannotExceed1MB"));
        var root = JObject.Parse(json.TrimStart('\ufeff'));
        var state = root["kind"] is not null ? root : CsvDocumentJson.Deserialize(json).Designer
            ?? throw new InvalidDataException(BarChip.Language.LangService.Instance.GetValue("UiThisTemplateLacksTheRequiredGroupingDefinitionsConfigureA"));
        UpdateDefinition(state); Message = BarChip.Language.LangService.Instance.GetValue("UiTemplateImportedStationsAndPointsAreMatchedByID");
        Notify();
    }
    /// <summary>
    /// 读取并验证导入的 CSV 模板文件。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    internal async Task ImportAsync()
    {
        if (!CanEdit) return;
        var dialog = new OpenFileDialog { Filter = BarChip.Language.LangService.Instance.GetValue("UiTemplatesJsonJson") }; if (dialog.ShowDialog() != true) return;
        if (new FileInfo(dialog.FileName).Length > 1024 * 1024) throw new InvalidDataException(BarChip.Language.LangService.Instance.GetValue("UiTemplateFileCannotExceed1MB"));
        ImportJson(await File.ReadAllTextAsync(dialog.FileName));
    }
    /// <summary>
    /// 导出当前模板配置文件。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    internal async Task ExportTemplateAsync()
    {
        PermissionSession.Current.Demand("Test.Parameters.TemplateCsv");
        if (!CanOutput()) throw new InvalidOperationException(Error);
        var dialog = new SaveFileDialog { Filter = BarChip.Language.LangService.Instance.GetValue("UiTemplatesJsonJson"), FileName = "CsvDocumentTemplate.json" };
        if (dialog.ShowDialog() == true) { await new CsvTemplateStore(dialog.FileName).SaveAsync(Snapshot()); Message = BarChip.Language.LangService.Instance.GetValue("UiTemplateExported"); }
    }
    /// <summary>
    /// 将当前模板的示例 CSV 写入指定路径。
    /// </summary>
    /// <param name="path">属性访问路径。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    internal async Task ExportSampleToAsync(string path)
    {
        PermissionSession.Current.Demand("Test.Parameters.TemplateCsv");
        RefreshSources(); if (Error.Length > 0) throw new InvalidOperationException(Error);
        await new CsvExport().ExportDocumentAsync(path, Snapshot(), _catalog.DocumentSample, _catalog.SampleRecords());
    }
    /// <summary>
    /// 选择路径并导出当前模板的示例 CSV。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    internal async Task ExportSampleAsync()
    {
        if (!CanOutput()) throw new InvalidOperationException(Error);
        var dialog = new SaveFileDialog { Filter = BarChip.Language.LangService.Instance.GetValue("UiCSVFilesCsvCsv"), FileName = BarChip.Language.LangService.Instance.GetValue("UiBAR001SampleCsv") };
        if (dialog.ShowDialog() == true) { await ExportSampleToAsync(dialog.FileName); Message = BarChip.Language.LangService.Instance.GetValue("UiSampleCSVExported"); }
    }
    /// <summary>
    /// 在型号切换后重新加载该型号的配置。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task ReloadForModelAsync()
    {
        _initialized = false; IsBusy = true; Message = "";
        try { await LoadModelAsync(); }
        catch (Exception ex) { Error = BarChip.Language.LangService.Instance.GetValue("UiTemplateLoadFailed") + BarChip.Language.LangService.Instance.TranslateMessage(ex.Message); Preview = null; }
        finally { IsBusy = false; Notify(); }
    }
    /// <summary>
    /// CSV 模板编辑内容及撤销重做历史的快照。
    /// </summary>
    /// <param name="Json">JSON 配置内容。</param>
    /// <param name="Saved">已保存的状态。</param>
    /// <param name="Undo">可撤销的编辑历史。</param>
    /// <param name="Redo">可重做的编辑历史。</param>
    /// <param name="Persisted">是否已保存到文件。</param>
    /// <param name="Message">提示或日志消息。</param>
    private sealed record Checkpoint(string Json, string Saved, string[] Undo, string[] Redo, bool Persisted, string Message);
    /// <summary>
    /// 捕获当前页面尚未保存的编辑状态。
    /// </summary>
    /// <returns>可用于恢复当前编辑状态的草稿快照。</returns>
    public object CaptureDraft() => new Checkpoint(CurrentJson, _saved, _undo.ToArray(), _redo.ToArray(), _persisted, Message);
    /// <summary>
    /// 恢复此前捕获的编辑状态。
    /// </summary>
    /// <param name="checkpoint">此前捕获的草稿快照。</param>
    public void RestoreDraft(object checkpoint)
    {
        var state = (Checkpoint)checkpoint; _definition = CsvTemplateDefinition.Parse(JObject.Parse(state.Json)); _saved = state.Saved;
        _undo.Clear(); foreach (var item in Enumerable.Reverse(state.Undo)) _undo.Push(item);
        _redo.Clear(); foreach (var item in Enumerable.Reverse(state.Redo)) _redo.Push(item);
        _persisted = state.Persisted; Message = state.Message; RefreshSources();
    }
    /// <summary>
    /// 判断当前页面实例能否复用于本次导航。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    /// <returns>当前页面实例能否复用于本次导航的判断结果。</returns>
    public bool IsNavigationTarget(NavigationContext context) => true;
    /// <summary>
    /// 接收导航参数并刷新当前页面的数据。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    public void OnNavigatedTo(NavigationContext context) { if (_initialized) RefreshSources(); }
    /// <summary>
    /// 处理离开页面时的状态保存和清理。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    public void OnNavigatedFrom(NavigationContext context) { CloseOverlay(); EndEdit(); }
}

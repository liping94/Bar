using BarChip.Flow.Metadata;
using BarChip.Flow.Operation;
using System.IO;
using BarChip.View.Models;
using FileOperation;

namespace BarChip.View.Services.Plots;

/// <summary>
/// 管理单个工位的曲线类型库及其修订号。
/// </summary>
/// <param name="storageKey">持久化文件的存储键。</param>
public sealed class PlotTypeConfigurationService(string storageKey)
{
    private const int CurrentVersion = 3;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private PlotTypeDefinition[] _types = [];
    private bool _loaded;
    private readonly string _storageKey = storageKey;
    private readonly Func<PlotTypeLibrary, Task>? _saveLibrary;

    /// <summary>
    /// 初始化 PlotTypeConfigurationService 实例。
    /// </summary>
    /// <param name="library">配置库。</param>
    /// <param name="saveLibrary">保存曲线库的异步回调。</param>
    internal PlotTypeConfigurationService(PlotTypeLibrary library, Func<PlotTypeLibrary, Task> saveLibrary) : this("")
    {
        if (ValidateLibrary(library, true) is { } error) throw new InvalidDataException(error);
        _types = library.Types.Select(type => type.Snapshot()).ToArray();
        _loaded = true;
        _saveLibrary = saveLibrary;
    }

    /// <summary>
    /// 可用 Action 目录。
    /// </summary>
    public ActionCatalog ActionCatalog { get; set; } = new(typeof(PlotTypeConfigurationService).Assembly, typeof(OperationRunData).Assembly);
    public event EventHandler<PlotTypeChangedEventArgs>? Changed;
    /// <summary>
    /// 获取全部条目。
    /// </summary>
    /// <returns>已保存的曲线类型配置集合。</returns>
    public IReadOnlyList<PlotTypeDefinition> GetAll() => _types.Select(type => type.Snapshot()).ToArray();
    /// <summary>
    /// 按稳定标识查找匹配的条目。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>匹配的曲线类型配置；未找到时为 null。</returns>
    public PlotTypeDefinition? Find(string id) => _types.FirstOrDefault(type => type.ConfigId == id)?.Snapshot();
    /// <summary>
    /// 查找与指定 Action 目录键关联的曲线类型。
    /// </summary>
    /// <param name="actionId">动作目录中的稳定标识。</param>
    /// <returns>匹配的曲线类型配置；未找到时为 null。</returns>
    public PlotTypeDefinition? FindForAction(string actionId)
        => _types.FirstOrDefault(type => type.ActionIds.Contains(actionId, StringComparer.Ordinal))?.Snapshot();
    /// <summary>
    /// 创建当前数据的快照。
    /// </summary>
    /// <returns>当前对象的副本。</returns>
    public PlotTypeLibrary Snapshot() => new() { Version = CurrentVersion, Types = GetAll().ToArray() };

    /// <summary>
    /// 异步加载配置并初始化当前对象。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task InitializeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_loaded) return;
            var document = await LocalStorage.Instance.GetAsync<Newtonsoft.Json.Linq.JObject>(_storageKey);
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pss", "Storage", _storageKey);
            if (document is null && File.Exists(path))
                throw new InvalidDataException(Language.LangService.Instance.GetValue("UiCannotReadChartConfigurationFileRepairItAndReload"));

            var version = document?["Version"]?.Type == Newtonsoft.Json.Linq.JTokenType.Integer ? (int?)document["Version"] : null;
            if (document is null)
            {
                _types = [];
            }
            else
            {
                if (version != CurrentVersion)
                    throw new InvalidDataException(Language.LangService.Instance.GetValue("UiInvalidChartLibraryVersionCheckTheFileAndTry"));
                var library = document.ToObject<PlotTypeLibrary>()!;
                if (ValidateLibrary(library, requireSavedRevision: true) is { } error)
                    throw new InvalidDataException(error);
                _types = library.Types.Select(type => type.Snapshot()).ToArray();
            }
            _loaded = true;
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// 验证曲线类型并保存到当前工位，成功后发布配置变更。
    /// </summary>
    /// <param name="draft">未保存的编辑草稿。</param>
    /// <returns>异步返回已保存的曲线类型配置。</returns>
    public async Task<PlotTypeDefinition> SaveAsync(PlotTypeDefinition draft)
    {
        if (PlotConfigurationRules.Validate(draft) is { } error) throw new ArgumentException(error);
        var snapshot = draft.Snapshot();
        await InitializeAsync();
        await _gate.WaitAsync();
        PlotTypeDefinition saved;
        try
        {
            var previous = _types.FirstOrDefault(type => string.Equals(type.ConfigId, snapshot.ConfigId, StringComparison.OrdinalIgnoreCase));
            if ((previous?.Revision ?? 0) != snapshot.Revision || (previous is not null && previous.ConfigId != snapshot.ConfigId))
                throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiThisTypeWasModifiedReloadSavedSettingsBeforeEditing"));
            if (previous is null && _types.Length >= 100) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiMaximumOf100ChartTypes"));
            saved = snapshot with { Revision = snapshot.Revision + 1 };
            var next = previous is null ? _types.Append(saved).ToArray() : _types.Select(type => type.ConfigId == saved.ConfigId ? saved : type).ToArray();
            if (PlotConfigurationRules.ValidateChartBindings(next) is { } bindingError) throw new ArgumentException(bindingError);
            await WriteAsync(next, Language.LangService.Instance.GetValue("UiSaveFailedTheActiveConfigurationIsUnchangedCheckWhether"));
            _types = next;
        }
        finally { _gate.Release(); }
        Notify(new(saved.ConfigId, saved.Revision));
        return saved.Snapshot();
    }

    /// <summary>
    /// 删除当前工位中指定修订号的曲线类型，保存成功后通知图表刷新。
    /// </summary>
    /// <param name="configId">待删除曲线类型的稳定配置标识。</param>
    /// <param name="revision">编辑器读取到的已保存修订号。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task DeleteAsync(string configId, long revision)
    {
        await InitializeAsync();
        await _gate.WaitAsync();
        try
        {
            var previous = _types.FirstOrDefault(type => string.Equals(type.ConfigId, configId, StringComparison.OrdinalIgnoreCase));
            if (previous is null || previous.Revision != revision || previous.ConfigId != configId)
                throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiThisTypeWasModifiedReloadSavedSettingsBeforeEditing"));

            // 轴、Series 和来源关联都属于类型；只移除此类型，写入失败时继续保留当前内存快照。
            var next = _types.Where(type => type.ConfigId != configId).ToArray();
            await WriteAsync(next, Language.LangService.Instance.GetValue("UiDeleteChartTypeFailed"));
            _types = next;
        }
        finally { _gate.Release(); }
        Notify(new(configId, revision, true));
    }

    /// <summary>
    /// 验证并导入曲线类型库。
    /// </summary>
    /// <param name="library">配置库。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task ImportAsync(PlotTypeLibrary library)
    {
        if (library is null || library.Version != CurrentVersion)
            throw new ArgumentException(Language.LangService.Instance.GetValue("UiOnlyVersion3ChartLibrariesCanBeImported"));
        if (ValidateLibrary(library, requireSavedRevision: true) is { } error)
            throw new ArgumentException(error);
        library = library with { Types = library.Types.Select(type => type.Snapshot()).ToArray() };
        await InitializeAsync();
        await _gate.WaitAsync();
        try
        {
            var next = _types.ToList();
            foreach (var type in library.Types)
            {
                if (next.Any(existing => existing.ConfigId.Equals(type.ConfigId, StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException(Language.LangService.Instance.Format("UiConfigurationID0AlreadyExistsImportCancelled", type.ConfigId));
                next.Add(type with { Revision = 1 });
            }
            if (next.Count > 100) throw new ArgumentException(Language.LangService.Instance.GetValue("UiMaximumOf100ChartTypes"));
            if (PlotConfigurationRules.ValidateChartBindings(next) is { } bindingError) throw new ArgumentException(bindingError);
            await WriteAsync(next.ToArray(), Language.LangService.Instance.GetValue("UiCouldNotSaveImportedSettingsTheOriginalConfigurationIs"));
            _types = next.ToArray();
        }
        finally { _gate.Release(); }
        Notify(new("", 0, true));
    }

    /// <summary>
    /// 检查曲线库版本、类型配置和来源关联。
    /// </summary>
    /// <param name="library">配置库。</param>
    /// <param name="requireSavedRevision">是否要求使用已保存的配置版本。</param>
    /// <returns>验证失败的原因；验证通过时为 null。</returns>
    internal static string? ValidateLibrary(PlotTypeLibrary library, bool requireSavedRevision)
    {
        if (library.Version != CurrentVersion) return Language.LangService.Instance.GetValue("UiInvalidChartLibraryVersion");
        if (library.Types is null || library.Types.Length > 100) return Language.LangService.Instance.GetValue("UiInvalidNumberOfChartTypes");
        if (library.Types.Any(type => type is null || PlotConfigurationRules.Validate(type) is not null
            || (requireSavedRevision ? type.Revision < 1 : type.Revision < 0))) return Language.LangService.Instance.GetValue("UiInvalidChartTypeConfiguration");
        if (library.Types.Select(type => type.ConfigId).Distinct(StringComparer.OrdinalIgnoreCase).Count() != library.Types.Length)
            return Language.LangService.Instance.GetValue("UiDuplicateConfigurationID");
        return PlotConfigurationRules.ValidateChartBindings(library.Types);
    }

    /// <summary>
    /// 向指定目标写入数据。
    /// </summary>
    /// <param name="types">类型集合。</param>
    /// <param name="failureMessage">失败提示信息。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    private async Task WriteAsync(PlotTypeDefinition[] types, string failureMessage)
    {
        var library = new PlotTypeLibrary { Version = CurrentVersion, Types = types.Select(type => type.Snapshot()).ToArray() };
        if (_saveLibrary is not null) { await _saveLibrary(library); return; }
        if (!await LocalStorage.Instance.WriteAsync(_storageKey, library)) throw new IOException(failureMessage);
    }

    /// <summary>
    /// 通知绑定目标刷新当前状态。
    /// </summary>
    /// <param name="args">事件参数。</param>
    private void Notify(PlotTypeChangedEventArgs args)
    {
        foreach (EventHandler<PlotTypeChangedEventArgs> handler in Changed?.GetInvocationList() ?? Array.Empty<Delegate>())
        {
            try { handler(this, args); }
            catch (Exception ex) { System.Diagnostics.Trace.TraceError(Language.LangService.Instance.GetValue("UiChartConfigurationNotificationFailed0"), ex); }
        }
    }
}

/// <summary>
/// 初始化 PlotTypeChangedEventArgs 实例。
/// </summary>
/// <param name="configId">曲线类型的稳定配置标识。</param>
/// <param name="revision">配置修订号。</param>
/// <param name="allTypesChanged">是否存在曲线类型变更。</param>
public sealed class PlotTypeChangedEventArgs(string configId, long revision, bool allTypesChanged = false) : EventArgs
{
    /// <summary>
    /// 曲线类型的稳定配置标识。
    /// </summary>
    public string ConfigId { get; } = configId;
    /// <summary>
    /// 配置修订号。
    /// </summary>
    public long Revision { get; } = revision;
    /// <summary>
    /// 是否存在曲线类型变更。
    /// </summary>
    public bool AllTypesChanged { get; } = allTypesChanged;
}

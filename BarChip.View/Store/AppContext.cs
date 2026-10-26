using FileOperation;
using BarChip.Language.Models;
using BarChip.View.Conditions;
using System.IO;
using BarChip.View.Services;
using Newtonsoft.Json;

namespace BarChip.View.Store;

public class AppContext
{
    private static readonly Lazy<AppContext> Lazy = new(() => new AppContext("Param", null, true));
    public static AppContext Instance => Lazy.Value;

    private Task? _initParam;
    private readonly object _initGate = new();
    private readonly string _parameterPath;
    private readonly Func<Task<ProcessCondition>>? _parameterLoader;
    private readonly List<WeakReference<IModelDraft>> _drafts = new();
    private string _savedCondition = "";

    public AppContext() : this("Param", null, false)
    {
    }

    internal AppContext(string parameterPath, Func<Task<ProcessCondition>>? parameterLoader = null,
        bool enableModels = false, TestModelStore? modelStore = null)
    {
        _parameterPath = parameterPath;
        _parameterLoader = parameterLoader;
        Models = modelStore ?? (enableModels ? new TestModelStore() : null);
        PlotTypes = new Services.PlotTypeConfigurationService(parameterPath == "Param" ? "PlotTypes" : parameterPath + "-plot-types");
        CsvDesigner = new Services.CsvDesignerStore(parameterPath == "Param" ? "CsvHeaderDesigner.json" : parameterPath + "-csv-designer");
    }

    public Services.PlotTypeConfigurationService PlotTypes { get; }
    public Services.CsvDesignerStore CsvDesigner { get; }
    public TestModelStore? Models { get; }
    public TestModelInfo? ActiveModel { get; private set; }
    public long ModelGeneration { get; private set; }

    public ProcessCondition? Condition { get; set; }

    /// <summary>
    /// 当前系统语言
    /// </summary>
    public LanguageInfo? Language { get; set; }


    /// <summary>
    /// 初始化参数
    /// </summary>
    /// <returns></returns>
    public Task InitParam
    {
        get
        {
            lock (_initGate) return _initParam ??= Task.Run(LoadParametersAsync);
        }
    }

    public Task RetryInitializationAsync()
    {
        lock (_initGate)
        {
            if (_initParam?.IsFaulted == true) _initParam = null;
            return _initParam ??= Task.Run(LoadParametersAsync);
        }
    }

    private async Task LoadParametersAsync()
    {
        // Tests that supply a private parameter key keep the existing single-file behavior.
        ProcessCondition? condition;
        if (Models is not null)
        {
            var package = await Models.InitializeAsync();
            await PlotTypes.SetScopeAsync(package.PlotPath, new PlotTypeConfigurationService(package.PlotPath), false);
            await CsvDesigner.SetScopeAsync(package.CsvPath);
            ActiveModel = package.Info;
            condition = package.Condition;
        }
        else condition = Condition ?? (_parameterLoader is not null ? await _parameterLoader() :
            await LocalStorage.Instance.GetAsync(_parameterPath, () => new ProcessCondition()));
        condition!.NormalizeStations();
        Condition = condition;
        _savedCondition = Fingerprint(condition);
        ParametersInitialized?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler<EventArgs>? ParametersInitialized;

    public event EventHandler<StationRemovedEventArgs>? StationRemoved;

    public event EventHandler<StationConfigurationChangedEventArgs>? StationConfigurationChanged;
    public event EventHandler<ActiveModelChangedEventArgs>? ActiveModelChanged;

    public bool HasUnsavedCondition => Condition is not null && Fingerprint(Condition) != _savedCondition;
    public bool HasUnsavedModelChanges => HasUnsavedCondition || LiveDrafts().Any(draft => draft.HasUnsavedChanges);

    public void RegisterModelDraft(IModelDraft draft)
    {
        lock (_drafts) _drafts.Add(new(draft));
    }

    private IModelDraft[] LiveDrafts()
    {
        lock (_drafts)
        {
            _drafts.RemoveAll(reference => !reference.TryGetTarget(out _));
            return _drafts.Select(reference => reference.TryGetTarget(out var draft) ? draft : null)
                .OfType<IModelDraft>().ToArray();
        }
    }

    public async Task SaveUnsavedModelChangesAsync()
    {
        if (HasUnsavedCondition && !await SaveAsync()) throw new IOException("保存当前型号参数失败。");
        foreach (var draft in LiveDrafts().Where(draft => draft.HasUnsavedChanges)) await draft.SavePendingAsync();
    }

    public async Task SwitchModelAsync(Guid id)
    {
        if (Models is null) throw new InvalidOperationException("当前环境没有启用测试型号库。");
        await InitParam;
        if (ActiveModel?.Id == id) return;
        var previousCondition = Condition;
        var previousGeneration = ModelGeneration;
        var previousSavedCondition = _savedCondition;
        var previous = await Models.LoadAsync(ActiveModel!.Id);
        var target = await Models.LoadAsync(id); // No live state changes before all target files validate.
        try
        {
            await PlotTypes.SetScopeAsync(target.PlotPath, new PlotTypeConfigurationService(target.PlotPath), false);
            await CsvDesigner.SetScopeAsync(target.CsvPath);
            await Models.ActivateAsync(id);
            Condition = target.Condition;
            ActiveModel = target.Info;
            _savedCondition = Fingerprint(target.Condition);
            ModelGeneration++;
            foreach (var draft in LiveDrafts()) await draft.ReloadForModelAsync();
            ActiveModelChanged?.Invoke(this, new(previous.Info, target.Info, ModelGeneration));
            PlotTypes.NotifyScopeChanged();
        }
        catch
        {
            await PlotTypes.SetScopeAsync(previous.PlotPath, new PlotTypeConfigurationService(previous.PlotPath), false);
            await CsvDesigner.SetScopeAsync(previous.CsvPath);
            await Models.ActivateAsync(previous.Info.Id);
            Condition = previousCondition;
            ActiveModel = previous.Info;
            ModelGeneration = previousGeneration;
            _savedCondition = previousSavedCondition;
            throw;
        }
    }

    private static string Fingerprint(ProcessCondition condition) => JsonConvert.SerializeObject(condition,
        new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Auto });

    public void NotifyStationConfigurationChanged(Guid stationId)
    {
        if (Condition?.StationConditions.Any(station => station.Id == stationId) == true)
            StationConfigurationChanged?.Invoke(this, new StationConfigurationChangedEventArgs(stationId));
    }

    public bool RemoveStation(StationCondition station)
    {
        if (Condition?.StationConditions.Remove(station) != true)
            return false;
        StationRemoved?.Invoke(this, new StationRemovedEventArgs(station.Id));
        return true;
    }


    /// <summary>
    /// 统一保存参数
    /// </summary>
    /// <returns></returns>
    public async Task<bool> SaveAsync()
    {
        await InitParam;
        foreach (var station in Condition!.StationConditions)
        {
            var temperatureError = (station.TemperatureCondition ??= new()).GetValidationError();
            if (temperatureError is not null)
                throw new InvalidOperationException($"{station.Info?.Description ?? "工位"}的温度条件未完成：{temperatureError}");
            var errors = Services.ClassificationService.Validate(station);
            if (errors.Count > 0)
                throw new InvalidOperationException($"{station.Info?.Description ?? "工位"}的分档配置未完成：{errors[0]}");
            var qualificationErrors = Services.QualificationService.Validate(station);
            if (qualificationErrors.Count > 0)
                throw new InvalidOperationException($"{station.Info?.Description ?? "工位"}的合格条件未完成：{qualificationErrors[0]}");
        }
        var saved = Models is not null && ActiveModel is not null
            ? await SaveModelConditionAsync() : await LocalStorage.Instance.WriteAsync(_parameterPath, Condition);
        if (saved) _savedCondition = Fingerprint(Condition);
        return saved;
    }

    private async Task<bool> SaveModelConditionAsync()
    {
        try { await Models!.SaveConditionAsync(ActiveModel!.Id, Condition!); return true; }
        catch (IOException) { return false; }
    }

    // /// <summary>
    // /// 初始化语言
    // /// </summary>
    // public async Task InitLanguage()
    // {
    //     Language = await LocalStorage.Instance.GetAsync("Language",
    //         () => LanguageConst.Instance.LanguageInfos?.FirstOrDefault());
    //     LangService.Instance.SwitchLang(Language?.Code);
    //     await SaveLanguageAsync();
    // }
    //
    // /// <summary>
    // /// 保存语言选择
    // /// </summary>
    // /// <returns></returns>
    // public async Task<bool> SaveLanguageAsync()
    // {
    //     return await LocalStorage.Instance.WriteAsync("Language", Language);
    // }
}

public interface IModelDraft
{
    bool HasUnsavedChanges { get; }
    Task SavePendingAsync();
    Task ReloadForModelAsync();
}

public sealed class ActiveModelChangedEventArgs(TestModelInfo previous, TestModelInfo current, long generation) : EventArgs
{
    public TestModelInfo Previous { get; } = previous;
    public TestModelInfo Current { get; } = current;
    public long Generation { get; } = generation;
}

public sealed class StationRemovedEventArgs(Guid stationId) : EventArgs
{
    public Guid StationId { get; } = stationId;
}

public sealed class StationConfigurationChangedEventArgs(Guid stationId) : EventArgs
{
    public Guid StationId { get; } = stationId;
}

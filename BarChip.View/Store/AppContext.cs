using FileOperation;
using BarChip.Language.Models;
using BarChip.View.Conditions;

namespace BarChip.View.Store;

public class AppContext
{
    private static readonly Lazy<AppContext> Lazy = new(() => new AppContext());
    public static AppContext Instance => Lazy.Value;

    private Task? _initParam;
    private readonly object _initGate = new();
    private readonly string _parameterPath;
    private readonly Func<Task<ProcessCondition>>? _parameterLoader;

    public AppContext() : this("Param")
    {
    }

    internal AppContext(string parameterPath, Func<Task<ProcessCondition>>? parameterLoader = null)
    {
        _parameterPath = parameterPath;
        _parameterLoader = parameterLoader;
        PlotTypes = new Services.PlotTypeConfigurationService(parameterPath == "Param" ? "PlotTypes" : parameterPath + "-plot-types");
        CsvDesigner = new Services.CsvDesignerStore(parameterPath == "Param" ? "CsvHeaderDesigner.json" : parameterPath + "-csv-designer");
    }

    public Services.PlotTypeConfigurationService PlotTypes { get; }
    public Services.CsvDesignerStore CsvDesigner { get; }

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
        // 重复进入页面时复用配置对象，避免卡片仍持有上一份配置。
        var condition = Condition ?? (_parameterLoader is not null ? await _parameterLoader() :
            await LocalStorage.Instance.GetAsync(_parameterPath, () => new ProcessCondition()));
        condition!.NormalizeStations();
        Condition = condition;
        ParametersInitialized?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler<EventArgs>? ParametersInitialized;

    public event EventHandler<StationRemovedEventArgs>? StationRemoved;

    public event EventHandler<StationConfigurationChangedEventArgs>? StationConfigurationChanged;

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
            var errors = Services.ClassificationService.Validate(station);
            if (errors.Count > 0)
                throw new InvalidOperationException($"{station.Info?.Description ?? "工位"}的分档配置未完成：{errors[0]}");
        }
        return await LocalStorage.Instance.WriteAsync(_parameterPath, Condition);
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

public sealed class StationRemovedEventArgs(Guid stationId) : EventArgs
{
    public Guid StationId { get; } = stationId;
}

public sealed class StationConfigurationChangedEventArgs(Guid stationId) : EventArgs
{
    public Guid StationId { get; } = stationId;
}

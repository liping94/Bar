using FileOperation;
using BarChip.Language.Models;
using BarChip.View.Conditions;

namespace BarChip.View.Store;

public class AppContext
{
    private static readonly Lazy<AppContext> Lazy = new(() => new AppContext());
    public static AppContext Instance => Lazy.Value;

    private readonly Lazy<Task> _initParam;
    private readonly string _parameterPath;

    public AppContext() : this("Param")
    {
    }

    internal AppContext(string parameterPath)
    {
        _parameterPath = parameterPath;
        _initParam = new Lazy<Task>(() => Task.Run(LoadParametersAsync));
    }

    public ProcessCondition? Condition { get; set; }

    /// <summary>
    /// 当前系统语言
    /// </summary>
    public LanguageInfo? Language { get; set; }


    /// <summary>
    /// 初始化参数
    /// </summary>
    /// <returns></returns>
    public Task InitParam => _initParam.Value;

    private async Task LoadParametersAsync()
    {
        // 重复进入页面时复用配置对象，避免卡片仍持有上一份配置。
        Condition ??= await LocalStorage.Instance.GetAsync(_parameterPath, () => new ProcessCondition());
        Condition!.NormalizeStations();
    }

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

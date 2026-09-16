using FileModule;
using FileOperation;
using Language;
using Language.Models;
using ViewModule.Conditions;

namespace ViewModule.Store;

public class AppContext
{
    private static readonly Lazy<AppContext> Lazy = new(() => new AppContext());
    public static AppContext Instance => Lazy.Value;

    public ProcessCondition? Condition { get; set; }

    /// <summary>
    /// 当前系统语言
    /// </summary>
    public LanguageInfo? Language { get; set; }


    /// <summary>
    /// 初始化参数
    /// </summary>
    /// <returns></returns>
    public Task InitParam => Task.Run(async () =>
    {
        Condition = await LocalStorage.Instance.GetAsync("Param", () => new ProcessCondition());
    });


    /// <summary>
    /// 统一保存参数
    /// </summary>
    /// <returns></returns>
    public async Task<bool> SaveAsync()
    {
        return await LocalStorage.Instance.WriteAsync("Param", Condition);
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
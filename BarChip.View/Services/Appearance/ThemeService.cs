using System.Diagnostics;
using System.IO;
using System.Windows;
using FileOperation;
using Prism.Mvvm;

namespace BarChip.View.Services.Appearance;

public enum ThemeMode
{
    Dark,
    Light,
    Obsidian,
    SeaGlass,
    Terracotta,
    Bronze,
    Berry,
    NightSail
}

/// <summary>
/// 管理应用主题和独立的用户偏好，不重建页面或修改业务参数。
/// </summary>
public sealed class ThemeService : BindableBase
{
    private readonly string _storageKey;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ThemeMode _currentTheme = ThemeMode.Dark;
    private bool _applied;

    /// <summary>
    /// 初始化 ThemeService 实例。
    /// </summary>
    public ThemeService() : this("Theme") { }

    // 测试可使用系统临时目录中的独立文件，避免访问真实用户偏好。
    /// <summary>
    /// 初始化 ThemeService 实例。
    /// </summary>
    /// <param name="storageKey">持久化文件的存储键。</param>
    internal ThemeService(string storageKey) => _storageKey = storageKey;

    /// <summary>
    /// 当前主题。
    /// </summary>
    public ThemeMode CurrentTheme
    {
        get => _currentTheme;
        private set
        {
            var wasDark = IsDarkTheme;
            if (SetProperty(ref _currentTheme, value) && wasDark != IsDarkTheme)
                RaisePropertyChanged(nameof(IsDarkTheme));
        }
    }

    /// <summary>供控件皮肤、工具栏与脚本编辑器统一判断明暗模式。</summary>
    public bool IsDarkTheme => UsesDarkSkin(CurrentTheme);

    private static bool UsesDarkSkin(ThemeMode theme) => theme is ThemeMode.Dark or ThemeMode.NightSail;

    /// <summary>
    /// 异步加载配置并初始化当前对象。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task InitializeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            string? saved = null;
            try
            {
                saved = await LocalStorage.Instance.GetAsync<string>(_storageKey);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Trace.TraceWarning(Language.LangService.Instance.GetValue("UiFailedToReadThemePreferenceUsingTheDefaultDark"));
            }

            // 按保存的主题名称恢复，未知或无法识别的值仍使用默认深色。
            var theme = Enum.TryParse<ThemeMode>(saved, out var parsed) && Enum.GetName(parsed) == saved
                ? parsed
                : ThemeMode.Dark;
            await Application.Current.Dispatcher.InvokeAsync(() => ApplyTheme(theme));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// 设置主题。
    /// </summary>
    /// <param name="theme">主题。</param>
    /// <returns>主题已应用时，返回偏好是否成功保存；保存失败不撤销当前视觉效果。</returns>
    public async Task<bool> SetThemeAsync(ThemeMode theme)
    {
        if (!Enum.IsDefined(theme))
            throw new ArgumentOutOfRangeException(nameof(theme));

        await _gate.WaitAsync();
        try
        {
            await Application.Current.Dispatcher.InvokeAsync(() => ApplyTheme(theme));
            try
            {
                return await LocalStorage.Instance.WriteAsync(_storageKey, theme.ToString());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// 切换资源字典中的主题配色并刷新主题通知。
    /// </summary>
    /// <param name="theme">主题。</param>
    private void ApplyTheme(ThemeMode theme)
    {
        if (_applied && CurrentTheme == theme)
            return;

        var resources = FindResources(Application.Current.Resources)
            ?? throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiTheApplicationMustLoadBarChipShareResourcesXamlFirst"));
        var dictionaries = resources.MergedDictionaries;
        var skin = dictionaries.Single(dictionary => HasSource(dictionary, "/Themes/SkinDark.xaml")
                                                     || HasSource(dictionary, "/Themes/SkinDefault.xaml"));
        var palette = dictionaries.Single(dictionary => dictionary.Source?.OriginalString
            .Contains("/BarChip.Share;component/Themes/", StringComparison.OrdinalIgnoreCase) == true);
        var settings = dictionaries.Single(dictionary => HasSource(dictionary, "/Styles/Setting.xaml"));
        var images = dictionaries.Single(dictionary => HasSource(dictionary, "/DrawingImages.xaml"));
        // 先完整加载，再在同一次 UI 调度内替换指定位置，避免半套资源或不断追加字典。
        var skinName = UsesDarkSkin(theme) ? "SkinDark" : "SkinDefault";
        var newSkin = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/HandyControl;component/Themes/{skinName}.xaml")
        };
        var newPalette = new ResourceDictionary
        {
            Source = new Uri($"/BarChip.Share;component/Themes/{theme}.xaml", UriKind.Relative)
        };
        // 应用字典内的共享 Freezable 没有唯一继承上下文，可能缓存旧颜色；一并刷新语义画刷。
        var newSettings = new ResourceDictionary
        {
            Source = new Uri("/BarChip.Share;component/Styles/Setting.xaml", UriKind.Relative)
        };
        var newImages = new ResourceDictionary
        {
            Source = new Uri("/BarChip.Share;component/DrawingImages.xaml", UriKind.Relative)
        };
        dictionaries[dictionaries.IndexOf(skin)] = newSkin;
        dictionaries[dictionaries.IndexOf(palette)] = newPalette;
        dictionaries[dictionaries.IndexOf(settings)] = newSettings;
        dictionaries[dictionaries.IndexOf(images)] = newImages;
        // 通知 Application 的顶层集合，确保嵌套 Source 字典的变化传播到已打开窗口。
        var applicationDictionaries = Application.Current.Resources.MergedDictionaries;
        for (var i = 0; i < applicationDictionaries.Count; i++)
        {
            if (ReferenceEquals(FindResources(applicationDictionaries[i]), resources))
            {
                applicationDictionaries[i] = applicationDictionaries[i];
                break;
            }
        }
        CurrentTheme = theme;
        _applied = true;
    }

    /// <summary>
    /// 判断资源字典是否引用指定资源路径。
    /// </summary>
    /// <param name="dictionary">资源字典。</param>
    /// <param name="suffix">生成名称使用的后缀。</param>
    /// <returns>资源字典是否引用指定资源路径的判断结果。</returns>
    private static bool HasSource(ResourceDictionary dictionary, string suffix) =>
        dictionary.Source?.OriginalString.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// 递归查找目标资源字典。
    /// </summary>
    /// <param name="dictionary">资源字典。</param>
    /// <returns>匹配的资源字典；未找到时为 null。</returns>
    private static ResourceDictionary? FindResources(ResourceDictionary dictionary)
    {
        if (HasSource(dictionary, "/BarChip.Share;component/Styles/Controls.xaml"))
            return dictionary;
        foreach (var child in dictionary.MergedDictionaries)
        {
            var match = FindResources(child);
            if (match is not null)
                return match;
        }
        return null;
    }
}

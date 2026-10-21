using System.Diagnostics;
using System.IO;
using System.Windows;
using FileOperation;
using Prism.Mvvm;

namespace BarChip.View.Services;

public enum ThemeMode
{
    Dark,
    Light
}

/// <summary>管理应用主题和独立的用户偏好，不重建页面或修改业务参数。</summary>
public sealed class ThemeService : BindableBase
{
    private readonly string _storageKey;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ThemeMode _currentTheme = ThemeMode.Dark;
    private bool _applied;

    public ThemeService() : this("Theme") { }

    // 测试可使用系统临时目录中的独立文件，避免访问真实用户偏好。
    internal ThemeService(string storageKey) => _storageKey = storageKey;

    public ThemeMode CurrentTheme
    {
        get => _currentTheme;
        private set => SetProperty(ref _currentTheme, value);
    }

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
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("读取主题偏好失败，使用默认深色主题。");
            }

            await Application.Current.Dispatcher.InvokeAsync(() =>
                ApplyTheme(saved == nameof(ThemeMode.Light) ? ThemeMode.Light : ThemeMode.Dark));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <returns>主题已应用时，返回偏好是否成功保存；保存失败不撤销当前视觉效果。</returns>
    public async Task<bool> SetThemeAsync(ThemeMode theme)
    {
        if (theme is not (ThemeMode.Dark or ThemeMode.Light))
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

    private void ApplyTheme(ThemeMode theme)
    {
        if (_applied && CurrentTheme == theme)
            return;

        var resources = FindResources(Application.Current.Resources)
            ?? throw new InvalidOperationException("应用必须先加载 BarChip.Share/Resources.xaml。");
        var dictionaries = resources.MergedDictionaries;
        var skin = dictionaries.Single(dictionary => HasSource(dictionary, "/Themes/SkinDark.xaml")
                                                     || HasSource(dictionary, "/Themes/SkinDefault.xaml"));
        var palette = dictionaries.Single(dictionary => HasSource(dictionary, "/Themes/Dark.xaml")
                                                        || HasSource(dictionary, "/Themes/Light.xaml"));
        var settings = dictionaries.Single(dictionary => HasSource(dictionary, "/Styles/Setting.xaml"));
        var images = dictionaries.Single(dictionary => HasSource(dictionary, "/DrawingImages.xaml"));
        // 先完整加载，再在同一次 UI 调度内替换指定位置，避免半套资源或不断追加字典。
        var newSkin = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/HandyControl;component/Themes/{(theme == ThemeMode.Dark ? "SkinDark" : "SkinDefault")}.xaml")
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

    private static bool HasSource(ResourceDictionary dictionary, string suffix) =>
        dictionary.Source?.OriginalString.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) == true;

    private static ResourceDictionary? FindResources(ResourceDictionary dictionary)
    {
        if (HasSource(dictionary, "/BarChip.Share;component/Resources.xaml"))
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

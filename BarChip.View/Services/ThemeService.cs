using CommonResources.Themes;
using FileModule;
using FileOperation;

namespace ViewModule.Services;

public static class ThemeService
{
    private const string StorageKey = "Theme";

    public static async Task<AppTheme> LoadAsync()
    {
        var savedTheme = await LocalStorage.Instance.GetAsync(StorageKey, () => AppTheme.Light.ToString());
        var theme = AppThemeManager.Normalize(savedTheme);
        AppThemeManager.Apply(theme);
        return theme;
    }

    public static async Task SaveAsync(AppTheme theme)
    {
        AppThemeManager.Apply(theme);
        await LocalStorage.Instance.WriteAsync(StorageKey, theme.ToString());
    }
}

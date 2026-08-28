using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace CommonResources.Themes;

public static class AppThemeManager
{
    private const string ThemeDictionaryPath = "pack://application:,,,/BarChip.Share;component/Themes/";

    private static readonly IReadOnlyDictionary<AppTheme, string> ThemeFiles = new Dictionary<AppTheme, string>
    {
        [AppTheme.Light] = "Light.xaml",
        [AppTheme.Dark] = "Dark.xaml"
    };

    private static readonly IReadOnlyDictionary<string, string> ColorAliases = new Dictionary<string, string>
    {
        ["TitleColor"] = "ThemeAccentColor",
        ["ThemeInfoColor"] = "ThemeAccentColor",
        ["ThemeSelectionColor"] = "ThemeAccentColor",
        ["ThemeSelectionTextColor"] = "ThemeOnAccentColor"
    };

    private static readonly IReadOnlyDictionary<string, string> BrushResources = new Dictionary<string, string>
    {
        ["AppBackgroundBrush"] = "ThemeBackgroundColor",
        ["SurfaceBrush"] = "ThemeSurfaceColor",
        ["SurfaceAltBrush"] = "ThemeSurfaceAltColor",
        ["SurfaceElevatedBrush"] = "ThemeSurfaceElevatedColor",
        ["ControlBrush"] = "ThemeControlColor",
        ["InputBrush"] = "ThemeInputColor",
        ["SidebarBrush"] = "ThemeSidebarColor",
        ["HeaderBrush"] = "ThemeHeaderColor",
        ["HeaderTextBrush"] = "ThemeHeaderTextColor",
        ["BorderBrush"] = "ThemeBorderColor",
        ["TitleBrush"] = "TitleColor",
        ["TextPrimaryBrush"] = "ThemeTextPrimaryColor",
        ["TextSecondaryBrush"] = "ThemeTextSecondaryColor",
        ["TextMutedBrush"] = "ThemeTextMutedColor",
        ["ButtonHoverBrush"] = "ThemeHoverColor",
        ["TransparentBrush"] = "ThemeTransparentColor",
        ["PopupBrush"] = "ThemePopupColor",
        ["DangerBrush"] = "ThemeDangerColor",
        ["SuccessBrush"] = "ThemeSuccessColor",
        ["WarningBrush"] = "ThemeWarningColor",
        ["InfoBrush"] = "ThemeInfoColor",
        ["SelectionBrush"] = "ThemeSelectionColor",
        ["SelectionTextBrush"] = "ThemeSelectionTextColor",
        ["OnAccentBrush"] = "ThemeOnAccentColor",
        ["AccentSoftBrush"] = "ThemeAccentSoftColor",
        ["ThemeIconBrush"] = "ThemeIconColor",
        ["PrimaryTextBrush"] = "ThemeTextPrimaryColor",
        ["SecondaryTextBrush"] = "ThemeTextSecondaryColor",
        ["ThirdlyTextBrush"] = "ThemeTextMutedColor",
        ["ReverseTextBrush"] = "ThemeOnAccentColor",
        ["TextIconBrush"] = "ThemeIconColor",
        ["BackgroundBrush"] = "ThemeBackgroundColor",
        ["RegionBrush"] = "ThemePopupColor",
        ["SecondaryRegionBrush"] = "ThemeSurfaceAltColor",
        ["ThirdlyRegionBrush"] = "ThemeSurfaceElevatedColor",
        ["AccentBrush"] = "ThemeAccentColor",
        ["PrimaryBrush"] = "ThemeAccentColor"
    };

    private static ResourceDictionary? _themeDictionary;

    public static AppTheme CurrentTheme { get; private set; } = AppTheme.Light;

    public static void Apply(AppTheme theme)
    {
        CurrentTheme = theme;

        var resources = Application.Current.Resources;
        ReplaceThemeDictionary(resources, theme);
        ApplyColorAliases(resources);
        RefreshBrushResources(resources);
        RefreshShadowEffect(resources);
    }

    public static AppTheme Normalize(string? value)
    {
        return Enum.TryParse<AppTheme>(value, ignoreCase: true, out var theme) ? theme : AppTheme.Light;
    }

    private static void ReplaceThemeDictionary(ResourceDictionary resources, AppTheme theme)
    {
        if (_themeDictionary is not null)
        {
            resources.MergedDictionaries.Remove(_themeDictionary);
        }

        _themeDictionary = new ResourceDictionary
        {
            Source = new Uri($"{ThemeDictionaryPath}{ThemeFiles[theme]}", UriKind.Absolute)
        };

        resources.MergedDictionaries.Add(_themeDictionary);
    }

    private static void ApplyColorAliases(ResourceDictionary resources)
    {
        foreach (var alias in ColorAliases)
        {
            resources[alias.Key] = FindColor(resources, alias.Value);
        }
    }

    private static void RefreshBrushResources(ResourceDictionary resources)
    {
        foreach (var brush in BrushResources)
        {
            RefreshBrush(resources, brush.Key, FindColor(resources, brush.Value));
        }
    }

    private static void RefreshBrush(ResourceDictionary resources, string brushKey, Color color)
    {
        if (resources[brushKey] is SolidColorBrush brush && !brush.IsFrozen)
        {
            brush.Color = color;
            return;
        }

        resources[brushKey] = new SolidColorBrush(color);
    }

    private static void RefreshShadowEffect(ResourceDictionary resources)
    {
        resources["ShadowEffect"] = new DropShadowEffect
        {
            Color = FindColor(resources, "ThemeShadowColor"),
            BlurRadius = 5,
            ShadowDepth = 0,
            Opacity = 0.3
        };
    }

    private static Color FindColor(ResourceDictionary resources, string key)
    {
        return resources[key] is Color color ? color : Colors.Transparent;
    }
}

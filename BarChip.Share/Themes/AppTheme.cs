namespace BarChip.Share.Themes;

public enum AppTheme
{
    Light,
    Dark
}

public sealed record ThemeOption(AppTheme Theme, string DisplayName);

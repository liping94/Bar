using System.Windows;
using System.Windows.Controls;
using HandyControl.Controls;

namespace BarChip.Share.Uc;

/// <summary>统一注册 HomePage 提示宿主，随窗口加载和卸载交接登录页与主窗口。</summary>
public static class GrowlHost
{
    public const string Token = "HomePage";

    /// <summary>当前已加载的宿主，供确认提示按实例清理。</summary>
    public static Panel? Current { get; private set; }

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(GrowlHost), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject element, DependencyPropertyChangedEventArgs args)
    {
        if (element is not Panel panel) return;
        if ((bool)args.NewValue)
        {
            panel.Loaded += OnLoaded;
            panel.Unloaded += OnUnloaded;
            if (panel.IsLoaded) Register(panel);
        }
        else
        {
            panel.Loaded -= OnLoaded;
            panel.Unloaded -= OnUnloaded;
            Unregister(panel);
        }
    }

    private static void OnLoaded(object sender, RoutedEventArgs args) => Register((Panel)sender);
    private static void OnUnloaded(object sender, RoutedEventArgs args) => Unregister((Panel)sender);

    private static void Register(Panel panel)
    {
        Growl.Register(Token, panel);
        Current = panel;
    }

    private static void Unregister(Panel panel)
    {
        // 只注销本实例，避免旧窗口卸载时清除新窗口已经注册的宿主。
        Growl.Unregister(Token, panel);
        if (ReferenceEquals(Current, panel)) Current = null;
    }
}

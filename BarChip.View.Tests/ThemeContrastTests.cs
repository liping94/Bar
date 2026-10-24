using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using BarChip.PermissionControl;
using BarChip.PermissionControl.Enums;
using BarChip.PermissionControl.Models;
using BarChip.PermissionControl.Persistence;
using BarChip.PermissionControl.Views;
using BarChip.View.Services;
using BarChip.View.Constant;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Prism.Regions;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestThemeContrast()
    {
        WithParameterFile(path =>
        {
            var database = Path.Combine(Path.GetDirectoryName(path)!, "contrast.db");
            try
            {
                using (var store = new LiteDbPermissionStore(new LiteDbPermissionOptions(database)))
                {
                    store.UpsertModule(new ModuleDefinition("root", "System", "系统设置", ModuleType.Directory));
                    store.UpsertModule(new ModuleDefinition("page", "System.Users", "用户管理", ModuleType.Page, "root"));
                    store.UpsertRole(new RoleDefinition("operator", "操作员", "日常操作权限"));
                    store.UpsertRole(new RoleDefinition("admin", "管理员", "系统配置权限"));
                    store.UpsertUser(new UserAccount { Id = "user", UserName = "theme-test", DisplayName = "主题测试用户",
                        Credential = PasswordCredential.Create("theme-test-password") });
                    PermissionControlRuntime.ConfigureStore(store);
                    try
                    {
                        var view = new PermissionManagementView();
                        using var host = ThemeHost(view);
                        var theme = new ThemeService(path);
                        var tabs = Descendants<TabControl>(view).Single();
                        foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light, ThemeMode.Dark })
                        {
                            Complete(() => theme.SetThemeAsync(mode), view);
                            foreach (var pair in new[]
                            {
                                ("TextPrimaryBrush", "ControlBrush"), ("TextPrimaryBrush", "InputBrush"),
                                ("TextPrimaryBrush", "AccentSoftBrush"), ("OnAccentBrush", "TitleBrush"),
                                ("OnAccentBrush", "AccentHoverBrush"), ("OnAccentBrush", "AccentPressedBrush"),
                                ("SelectionTextBrush", "SelectionBrush"), ("HeaderTextBrush", "HeaderBrush"),
                                ("AccentTextBrush", "AccentSoftBrush")
                            })
                                AssertContrast((Brush)view.FindResource(pair.Item1), (Brush)view.FindResource(pair.Item2), $"{mode}: {pair}");

                            for (var tab = 0; tab < tabs.Items.Count; tab++)
                            {
                                tabs.SelectedIndex = tab;
                                Layout(view);
                                foreach (var list in Descendants<ListBox>(view).Where(list => list.Items.Count > 0
                                             && list.GetType() == typeof(ListBox) && list.Name != "PART_SelectedListBox"))
                                    list.SelectedIndex = 0;
                                var treeItem = Descendants<TreeViewItem>(view).FirstOrDefault();
                                if (treeItem is not null)
                                {
                                    treeItem.IsSelected = true;
                                    treeItem.IsExpanded = true;
                                }
                                Layout(view);
                                foreach (var listItem in Descendants<ListBoxItem>(view).Where(item => item.IsSelected && item.GetType() == typeof(ListBoxItem)))
                                {
                                    foreach (var text in Descendants<TextBlock>(listItem))
                                        AssertColor(text.Foreground, mode == ThemeMode.Light ? "#204F89" : "#DEEAFB", "权限列表选中文字");
                                }
                                if (tab == 1 && mode == ThemeMode.Dark)
                                {
                                    var transfer = Descendants<HandyControl.Controls.Transfer>(view).Single();
                                    foreach (var button in Descendants<Button>(transfer))
                                        Assert(Descendants<System.Windows.Shapes.Path>(button).Any(p => p.Data is not null && p.IsVisible),
                                            "关联角色的转移按钮必须显示方向图标。");
                                }
                                AssertRenderedContrast(view, mode);
                                SaveContrastPreview(view, $"permissions-{mode.ToString().ToLowerInvariant()}-{tab}");
                                foreach (var input in Descendants<ComboBox>(view).Where(input => input.IsEnabled))
                                {
                                    input.IsDropDownOpen = true;
                                    Layout(view);
                                    var popup = (Popup)input.Template.FindName("PART_Popup", input);
                                    if (popup?.Child is FrameworkElement child)
                                    {
                                        child.UpdateLayout();
                                        AssertRenderedContrast(child, mode);
                                        SaveContrastPreview(child, $"permissions-{mode.ToString().ToLowerInvariant()}-{tab}-dropdown");
                                    }
                                    input.IsDropDownOpen = false;
                                }
                            }
                        }
                        TestActionButtonStates(theme, host);
                    }
                    finally { PermissionControlRuntime.ClearConfiguredStore(); }
                }
            }
            finally { File.Delete(database); }
        });
    }

    private static void TestActionButtonStates(ThemeService theme, ThemeWindowHost host)
    {
        var root = new StackPanel();
        host.RootVisual = root;
        foreach (var mode in new[] { ThemeMode.Light, ThemeMode.Dark })
        {
            Complete(() => theme.SetThemeAsync(mode), root);
            foreach (var style in new[] { "ButtonSecondary", "ButtonAccent" })
            {
                var button = new Button { Content = "按钮状态", Style = (Style)root.FindResource(style) };
                root.Children.Add(button);
                Layout(root);
                AssertContrast(button.Foreground, button.Background, $"{mode} {style} 默认");
                SetControlState(button, typeof(UIElement), "IsMouseOverPropertyKey", true);
                Layout(root);
                AssertContrast(button.Foreground, button.Background, $"{mode} {style} 悬停");
                SetControlState(button, typeof(ButtonBase), "IsPressedPropertyKey", true);
                Layout(root);
                AssertContrast(button.Foreground, button.Background, $"{mode} {style} 按下");
                Assert(button.Opacity == 1, "可用按钮不能通过整体透明度降低文字对比度。");
                button.IsEnabled = false;
                Assert(button.Opacity < 1, "禁用按钮应有明确的视觉状态。");
                root.Children.Clear();
            }
        }
    }

    private static void TestThemeSelectionStates()
    {
        BarChip.Language.LangService.Instance.SwitchLang("zh-CN");
        WithParameterFile(path =>
        {
            var bootstrapper = new NavigationBootstrapper(CreateContext());
            bootstrapper.Run();
            var manager = bootstrapper.Manager;
            var root = new ContentControl();
            root.SetResourceReference(Control.BackgroundProperty, "AppBackgroundBrush");
            RegionManager.SetRegionManager(root, manager);
            RegionManager.SetRegionName(root, RegionConstant.MainRegion);
            using var host = ThemeHost(root);
            var theme = new ThemeService(path);
            try
            {
                Request(manager, RegionConstant.MainRegion, nameof(TestSettingView));
                Layout(root);
                var setting = (TestSettingView)ActiveView(manager, RegionConstant.MainRegion);
                var model = (TestSettingViewModel)setting.DataContext;
                var stations = Descendants<ListBox>(setting).Single(list => ReferenceEquals(list.ItemsSource, model.Stations));
                stations.SelectedIndex = 0;
                Layout(root);
                var conditions = (ConditionBaseView)ActiveView(manager, RegionConstant.TestSettingContentRegion);
                foreach (var mode in new[] { ThemeMode.Light, ThemeMode.Dark })
                {
                    Complete(() => theme.SetThemeAsync(mode), root);
                    var selected = (ListBoxItem)stations.ItemContainerGenerator.ContainerFromIndex(0);
                    var radio = Descendants<RadioButton>(selected).Single();
                    var selectedText = mode == ThemeMode.Light ? "#204F89" : "#DEEAFB";
                    AssertColor(radio.Foreground, selectedText, "选中工位文字");
                    AssertColor(Descendants<TextBlock>(radio).Single(t => t.Name == "Title").Foreground, selectedText, "工位模板标题");
                    foreach (var icon in Descendants<Image>(radio))
                    {
                        var drawing = (DrawingGroup)((DrawingImage)icon.Source).Drawing;
                        foreach (var geometry in drawing.Children.OfType<GeometryDrawing>())
                            if (geometry.Brush is not null) AssertColor(geometry.Brush, selectedText, "选中工位操作图标");
                    }
                    var tab = Descendants<ListBoxItem>(conditions).First(item => item.IsSelected);
                    SetControlState(tab, typeof(UIElement), "IsMouseOverPropertyKey", true);
                    Layout(root);
                    AssertColor(tab.Foreground, selectedText, "选中后悬停的条件页签文字");
                    AssertColor(tab.Background, mode == ThemeMode.Dark ? "#25364C" : "#E2EDFB", "选中后悬停的条件页签底色");
                    SaveContrastPreview(root, $"stations-{mode.ToString().ToLowerInvariant()}");
                    SetControlState(tab, typeof(UIElement), "IsMouseOverPropertyKey", false);
                }
            }
            finally
            {
                host.RootVisual = null;
                Prism.Ioc.ContainerLocator.ResetContainer();
            }
        });
    }

    private static void SetControlState(DependencyObject control, Type owner, string name, bool value)
    {
        var key = (DependencyPropertyKey)owner.GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        control.SetValue(key, value);
    }

    private static void AssertRenderedContrast(FrameworkElement root, ThemeMode mode)
    {
        if (mode == ThemeMode.Dark)
        {
            foreach (var border in Descendants<Border>(root).Where(border => border.IsVisible))
                Assert(border.Background is not SolidColorBrush { Color: { A: > 240, R: > 210, G: > 210, B: > 210 } },
                    $"深色主题出现浅色控件背景：{border.TemplatedParent?.GetType().Name}/{border.Name} {border.Background}");
        }
        foreach (var text in Descendants<TextBlock>(root).Where(text => text.IsVisible && text.IsEnabled && !string.IsNullOrWhiteSpace(text.Text)))
        {
            DependencyObject? ancestor = text;
            while ((ancestor = VisualTreeHelper.GetParent(ancestor)) is not null)
            {
                var background = ancestor switch
                {
                    Border border => border.Background,
                    Panel panel => panel.Background,
                    Control control => control.Background,
                    _ => null
                };
                if (background is SolidColorBrush { Color: { A: 255 } })
                {
                    AssertContrast(text.Foreground, background, $"{mode} 实际文字“{text.Text}”");
                    break;
                }
            }
        }
    }

    private static void AssertContrast(Brush foreground, Brush background, string description)
    {
        static double Luminance(Brush brush)
        {
            var color = ((SolidColorBrush)brush).Color;
            static double Linear(byte channel) => channel / 255d <= 0.04045
                ? channel / 255d / 12.92 : Math.Pow((channel / 255d + 0.055) / 1.055, 2.4);
            return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        }
        var a = Luminance(foreground);
        var b = Luminance(background);
        var ratio = (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        Assert(ratio >= 4.5, $"{description} 文字对比度 {ratio:F2}:1 低于 4.5:1（{foreground}/{background}）。");
    }

    private static void SaveContrastPreview(FrameworkElement view, string name)
    {
        var directory = Environment.GetEnvironmentVariable("BAR_THEME_PREVIEW_DIR");
        if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        Render(view, Path.Combine(directory, name + ".png"));
    }
}

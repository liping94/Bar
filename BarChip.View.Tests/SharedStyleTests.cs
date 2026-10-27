using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using BarChip.View.Services;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestSharedStyleResources()
    {
        // Force deferred resources to resolve: compilation alone misses broken BasedOn chains.
        var styles = 0;
        var visited = new HashSet<ResourceDictionary>();
        void Check(ResourceDictionary dictionary)
        {
            if (!visited.Add(dictionary)) return;
            foreach (var child in dictionary.MergedDictionaries) Check(child);
            foreach (var key in dictionary.Keys)
            {
                try
                {
                    if (dictionary[key] is Style style)
                    {
                        style.Seal();
                        styles++;
                    }
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"资源 {key} 无法加载（{dictionary.Source}）。", ex);
                }
            }
        }
        Assert(Application.Current.TryFindResource("ButtonSecondary") is Style, "全局按钮资源未加载。");
        Assert(Application.Current.TryFindResource("StationSecondaryAction") is Style, "全局工位资源未加载。");
        Check(Application.Current.Resources);
        Assert(styles > 250, "未检查完整的全局样式目录。");
        Assert(visited.Count(dictionary => dictionary.Source?.OriginalString.EndsWith("/Styles/Controls.xaml") == true) == 1,
            "业务字典重复创建了基础控件/主题字典。");
    }

    private static void TestSharedCheckBoxStates()
    {
        WithParameterFile(path =>
        {
            var panel = new StackPanel { Margin = new Thickness(12) };
            var boxes = new string?[] { null, "CheckBoxDefault", "ClassificationCheckBoxStyle", "CurvilinearCheckBoxStyle", "IthMeteringCheckBoxStyle" }
                .Select(key =>
                {
                    var box = new CheckBox { Content = key ?? "ImplicitCheckBox", Margin = new Thickness(4) };
                    if (key is not null) box.Style = (Style)Application.Current.FindResource(key);
                    return box;
                }).ToArray();
            foreach (var box in boxes) panel.Children.Add(box);
            using var host = ThemeHost(panel);
            Assert(boxes.Select(box => box.Template).Distinct().Count() == 1, "复选框变体没有复用同一个模板。");
            var theme = new ThemeService(path);
            foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
            {
                Complete(() => theme.SetThemeAsync(mode), panel);
                foreach (var box in boxes)
                {
                    box.IsThreeState = false;
                    box.IsChecked = false;
                    SetControlState(box, typeof(UIElement), "IsMouseOverPropertyKey", false);
                    Keyboard.ClearFocus();
                    Layout(panel);
                    var glyph = (Border)box.Template.FindName("CheckBorder", box);
                    var mark = (Path)box.Template.FindName("Mark", box);
                    var normalFill = ((SolidColorBrush)glyph.Background).Color;
                    var normalText = ((SolidColorBrush)box.Foreground).Color;
                    var normalBorder = glyph.BorderThickness;
                    var toggle = (IToggleProvider)new CheckBoxAutomationPeer(box).GetPattern(PatternInterface.Toggle);
                    new CheckBoxAutomationPeer(box).SetFocus();
                    Assert(box.IsKeyboardFocused, "复选框无法获得键盘焦点。");
                    foreach (var hover in new[] { true, false })
                    {
                        SetControlState(box, typeof(UIElement), "IsMouseOverPropertyKey", hover);
                        toggle.Toggle(); Layout(panel);
                        Assert(box.IsChecked == true && mark.IsVisible, "选中状态未显示勾选标记。");
                        toggle.Toggle(); Layout(panel);
                        Assert(box.IsKeyboardFocused && box.IsChecked == false, "测试必须在取消勾选后保留焦点。");
                        Assert(((SolidColorBrush)glyph.Background).Color == normalFill && !mark.IsVisible,
                            $"{mode} {box.Content} 取消勾选后仍残留选中/焦点底色。");
                        Assert(((SolidColorBrush)box.Foreground).Color == normalText, "鼠标操作留下了焦点文字颜色。");
                        if (!hover) Assert(glyph.BorderThickness == normalBorder, "移开鼠标后残留焦点边框。");
                    }
                    Assert(box.FocusVisualStyle is not null, "必须保留 Tab 键导航的焦点提示。");
                    box.IsThreeState = true;
                    box.IsChecked = null; Layout(panel);
                    Assert(mark.IsVisible, "三态复选框未显示中间状态。");
                    box.IsChecked = false; box.IsEnabled = false; Layout(panel);
                    Assert(box.Opacity < 1 && !mark.IsVisible, "禁用的未选中状态不正确。");
                    box.IsEnabled = true;
                    Keyboard.ClearFocus();
                }
            }
            Complete(() => theme.SetThemeAsync(ThemeMode.Dark), panel);
        });
    }
}

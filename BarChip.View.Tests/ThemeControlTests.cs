using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestThemeControlStates()
    {
        WithParameterFile(path =>
        {
            var content = new StackPanel();
            var root = new Border { Padding = new Thickness(16), Child = content, Width = 760, Height = 570 };
            root.SetResourceReference(Border.BackgroundProperty, "AppBackgroundBrush");
            var save = new Button { Content = "保存全部", Width = 104, Height = 34,
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12),
                Style = (Style)Application.Current.FindResource("ButtonAccent") };
            content.Children.Add(save);
            var context = CreateContext();
            var page = new TestConditionViewModel(context);
            NavigatePage(page, context.Condition!.StationConditions[0].Id);
            var parameters = new TestConditionView { DataContext = page };
            content.Children.Add(parameters);
            var timing = (ComboBox)parameters.FindName("TimingMode");
            timing.SelectedIndex = 0;
            var generated = new ComboBox { ItemsSource = new[] { "默认配置", "备用配置", "自定义配置" },
                SelectedIndex = 0, Width = 240, HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 12, 0, 0) };
            content.Children.Add(generated);
            using var host = ThemeHost(root);
            var theme = new ThemeService(path);

            foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light, ThemeMode.Dark })
            {
                Complete(() => theme.SetThemeAsync(mode), root);
                foreach (var pair in new[] { ("TitleBrush", "默认"), ("AccentHoverBrush", "悬停"), ("AccentPressedBrush", "按下") })
                {
                    SetControlState(save, typeof(UIElement), "IsMouseOverPropertyKey", pair.Item2 != "默认");
                    SetControlState(save, typeof(ButtonBase), "IsPressedPropertyKey", pair.Item2 == "按下");
                    Layout(root);
                    AssertColor(save.Background, ((SolidColorBrush)root.FindResource(pair.Item1)).Color.ToString(), $"{mode} 主按钮{pair.Item2}");
                    AssertContrast(save.Foreground, save.Background, $"{mode} 主按钮{pair.Item2}");
                }
                SetControlState(save, typeof(ButtonBase), "IsPressedPropertyKey", false);
                SetControlState(save, typeof(UIElement), "IsMouseOverPropertyKey", false);

                foreach (var combo in new[] { timing, generated })
                {
                    combo.IsDropDownOpen = true;
                    Layout(root);
                    var selected = (ComboBoxItem)combo.ItemContainerGenerator.ContainerFromIndex(0);
                    var hovered = (ComboBoxItem)combo.ItemContainerGenerator.ContainerFromIndex(1);
                    Assert(selected is not null && hovered is not null, "实际下拉项没有生成。");
                    Assert(selected!.IsSelected, $"下拉测试应保留首项选择：{combo.Name} / {combo.SelectedIndex}。");
                    var surface = (Border)selected!.Template.FindName("OptionSurface", selected);
                    var mark = (Border)selected.Template.FindName("SelectedMark", selected);
                    AssertColor(surface.Background, ((SolidColorBrush)root.FindResource("SelectionSurfaceBrush")).Color.ToString(), $"{mode} 下拉选中填充");
                    Assert(mark.Visibility == Visibility.Visible, "下拉选中项缺少标记。");
                    AssertContrast(selected.Foreground, surface.Background, $"{mode} 下拉选中项");
                    SetControlState(selected, typeof(ComboBoxItem), "IsHighlightedPropertyKey", true);
                    AssertColor(surface.Background, ((SolidColorBrush)root.FindResource("SelectionSurfaceBrush")).Color.ToString(), "鼠标高亮不应覆盖选中底色");
                    SetControlState(hovered!, typeof(ComboBoxItem), "IsHighlightedPropertyKey", true);
                    AssertColor(hovered!.Background, ((SolidColorBrush)root.FindResource("ControlBrush")).Color.ToString(), $"{mode} 未选中项高亮");
                    AssertContrast(hovered.Foreground, hovered.Background, $"{mode} 下拉高亮项");

                    // 弹出层不在主窗口的视觉树里，必须在打开状态下检查资源更新。
                    var opposite = mode == ThemeMode.Dark ? ThemeMode.Light : ThemeMode.Dark;
                    Complete(() => theme.SetThemeAsync(opposite), root);
                    AssertColor(surface.Background, ((SolidColorBrush)root.FindResource("SelectionSurfaceBrush")).Color.ToString(), "已打开下拉项随主题更新");
                    AssertContrast(selected.Foreground, surface.Background, "切换主题后的下拉项");
                    Complete(() => theme.SetThemeAsync(mode), root);
                    var popup = Descendants<Popup>(combo).Single();
                    SaveThemePreview(root, popup, $"control-states-{(combo == timing ? "timing" : "generated")}-{mode.ToString().ToLowerInvariant()}");
                    SetControlState(selected, typeof(ComboBoxItem), "IsHighlightedPropertyKey", false);
                    SetControlState(hovered, typeof(ComboBoxItem), "IsHighlightedPropertyKey", false);
                    Assert(PressEscape(combo).Handled && !combo.IsDropDownOpen, "统一样式后下拉应保留 Esc 关闭行为。");
                }
            }
        });
    }
}

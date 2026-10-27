using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using BarChip.View.Conditions;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Newtonsoft.Json;
using AppContext = BarChip.View.Store.AppContext;
using NumericUpDown = HandyControl.Controls.NumericUpDown;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestEaConditionPersistence()
    {
        WithParameterFile(path =>
        {
            var context = new AppContext(path) { Condition = CreateContext().Condition };
            var root = new Grid();
            Complete(() => context.InitParam, root);
            var first = context.Condition!.StationConditions[0];
            var second = context.Condition.StationConditions[1];
            second.EaCondition = null; // Old configuration with no EA settings.
            var page = new EaConditionViewModel(context);
            NavigatePage(page, first.Id);
            var changes = new List<Guid>();
            context.StationConfigurationChanged += (_, args) => changes.Add(args.StationId);
            page.Parameters!.StepVoltage = -0.025;
            page.Parameters.ScanMode = EaScanMode.Pulse;
            page.Parameters.EaVm2Power = 2.5;
            page.Parameters.EaVx1Power = -3;
            page.Parameters.EaEr2LowVoltage = -1.8;
            page.Parameters.DemStartVoltage = -4;
            page.Parameters.FrontPowerRange = "自定义档位";
            Assert(changes.Count == 7 && changes.All(id => id == first.Id), "EA 修改通知缺失或重复。");
            Assert(context.HasUnsavedCondition, "EA 修改未参与统一修改标记。");
            NavigatePage(page, second.Id);
            Assert(page.Parameters!.StepVoltage == -0.05 && page.Parameters.IsContinuous, "工位间 EA 参数串扰或旧配置缺少默认值。");
            changes.Clear();
            first.EaCondition!.EaPo2Voltage = -2.2;
            Assert(changes.Count == 0, "切换工位后仍监听上一工位。");
            page.Parameters.LdCurrent = 80;
            Assert(changes.SequenceEqual(new[] { second.Id }), "新工位修改通知错误。");
            var saved = false;
            Complete(async () => saved = await context.SaveAsync(), root);
            Assert(saved && !context.HasUnsavedCondition, "EA 条件未统一保存。");
            var restored = new AppContext(path);
            Complete(() => restored.InitParam, root);
            var ea = restored.Condition!.StationConditions[0].EaCondition!;
            Assert(ea.StepVoltage == -0.025 && ea.IsPulse && ea.EaVm2Power == 2.5 &&
                   ea.EaVx1Power == -3 && ea.EaEr2LowVoltage == -1.8 && ea.DemStartVoltage == -4 &&
                   ea.EaPo2Voltage == -2.2 && ea.FrontPowerRange == "自定义档位", "EA 条件保存恢复不完整。");
            Assert(restored.Condition.StationConditions[1].EaCondition!.LdCurrent == 80, "第二工位未保存。");
            var legacy = JsonConvert.DeserializeObject<EaCondition>("{}")!;
            Assert(legacy.EndVoltage == -5 && legacy.EaPo1Voltage == -2, "旧文件缺失字段未使用默认值。");
            context.RemoveStation(second);
            Assert(page.Parameters is null && !page.HasStation, "删除当前工位后仍保留 EA 参数引用。");
        });
    }

    private static void TestEaConditionView()
    {
        WithParameterFile(path =>
        {
            var context = CreateContext();
            var page = new EaConditionViewModel(context);
            NavigatePage(page, context.Condition!.StationConditions[0].Id);
            var errors = new BindingErrors();
            var trace = PresentationTraceSources.DataBindingSource;
            var level = trace.Switch.Level;
            trace.Switch.Level = SourceLevels.Warning;
            trace.Listeners.Add(errors);
            var theme = new ThemeService(path + "-theme");
            var view = new EaConditionView { DataContext = page };
            view.SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
            using var host = ThemeHost(view);
            void Arrange(int width, int height)
            {
                var window = Window.GetWindow(view);
                window.Width = width + 32; window.Height = height + 40;
                view.Width = width; view.Height = height;
                Layout(view);
            }
            try
            {
                var step = (NumericUpDown)view.FindName("StepVoltage");
                step.SetCurrentValue(NumericUpDown.ValueProperty, -0.02);
                Assert(page.Parameters!.StepVoltage == -0.02, "实际 EA 数字输入未写回。");
                var mode = (ComboBox)view.FindName("ScanMode");
                mode.SelectedIndex = 1; Layout(view);
                Assert(page.Parameters.IsPulse && ((NumericUpDown)view.FindName("PulseWidth")).IsEnabled &&
                       !((NumericUpDown)view.FindName("ContinuousPeriod")).IsEnabled, "脉冲模式联动失败。");
                mode.SelectedIndex = 0; Layout(view);
                Assert(!((NumericUpDown)view.FindName("PulseWidth")).IsEnabled &&
                       ((NumericUpDown)view.FindName("ContinuousPeriod")).IsEnabled, "连续模式联动失败。");
                var frontRange = (ComboBox)view.FindName("FrontPowerRange");
                Assert(!frontRange.IsEditable && page.Parameters.FrontPowerRange == "10 μA", "未绑定源表时应保留旧值，不允许任意输入量程。");
                var columns = (WrapPanel)view.FindName("EaColumns");
                foreach (var modeValue in new[] { ThemeMode.Dark, ThemeMode.Light })
                {
                    Complete(() => theme.SetThemeAsync(modeValue), view);
                    foreach (var width in new[] { 1080, 740, 380 })
                    {
                        Arrange(width, 800);
                        var scroll = (ScrollViewer)view.FindName("EaScrollViewer");
                        Assert(scroll.ExtentWidth <= scroll.ViewportWidth + 1, "EA 页面出现横向溢出。");
                        var thirdColumn = (FrameworkElement)columns.Children[2];
                        var position = thirdColumn.TransformToAncestor(columns).Transform(new Point());
                        Assert(width == 1080 ? position.Y == 0 : position.Y > 0, "EA 列没有按可用宽度换行。");
                        foreach (var input in Descendants<NumericUpDown>(view))
                            Assert(input.ActualWidth >= 90 && input.ActualHeight >= 28 &&
                                   input.BorderThickness == new Thickness(0), "EA 输入被裁切或增加描边。");
                        foreach (var unit in Descendants<TextBlock>(view).Where(text => text.Style == Application.Current.FindResource("EaUnit")))
                            Assert(unit.TextWrapping == TextWrapping.NoWrap && unit.ActualHeight < 20, "EA 单位被拆行。");
                        var icons = Descendants<System.Windows.Shapes.Path>(view)
                            .Where(icon => icon.Style == Application.Current.FindResource("EaSectionIcon")).ToArray();
                        Assert(icons.Length == 8 && icons.All(icon => icon.Data is not null && icon.ActualWidth > 0 && icon.ActualHeight > 0),
                            $"EA 分组图标不完整：{icons.Length} 个，宽度 {string.Join(", ", icons.Select(icon => icon.ActualWidth))}。");
                        var directory = Environment.GetEnvironmentVariable("BAR_EA_PREVIEW_DIR");
                        if (!string.IsNullOrEmpty(directory))
                        {
                            Directory.CreateDirectory(directory);
                            Render(view, Path.Combine(directory, $"ea-{modeValue.ToString().ToLowerInvariant()}-{width}.png"));
                        }
                    }
                }
                Assert(page.Parameters.StepVoltage == -0.02, "主题切换或换行丢失输入值。");
                Assert(errors.Messages.Count == 0, "EA 页面绑定错误：" + string.Join("\n", errors.Messages.Take(8)));
            }
            finally
            {
                Complete(() => theme.SetThemeAsync(ThemeMode.Dark), view);
                trace.Listeners.Remove(errors); trace.Switch.Level = level;
                File.Delete(path + "-theme");
            }
        });
    }
}


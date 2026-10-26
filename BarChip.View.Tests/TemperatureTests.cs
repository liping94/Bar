using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using BarChip.View.Conditions;
using BarChip.View.Constant;
using BarChip.View.Services;
using BarChip.View.Store;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Newtonsoft.Json;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void WithTemperatureFiles(Action<string> action)
    {
        var temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        var directory = Path.GetFullPath(Path.Combine(temp, "BarChip-temperature-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(directory);
        try { action(Path.Combine(directory, "Param")); }
        finally
        {
            if (Path.GetDirectoryName(directory) != temp || !Path.GetFileName(directory).StartsWith("BarChip-temperature-", StringComparison.Ordinal))
                throw new InvalidOperationException("测试清理路径超出本次临时目录。");
            Directory.Delete(directory, true);
        }
    }

    private static void TestTemperatureConfiguration()
    {
        WithTemperatureFiles(path =>
        {
            var context = new AppContext(path) { Condition = CreateContext().Condition };
            context.InitParam.GetAwaiter().GetResult();
            var stations = context.Condition!.StationConditions;
            var page = new TemperatureViewModel(context); NavigatePage(page, stations[0].Id);
            var first = page.Parameters!;
            page.TargetTemperature = "70"; page.LowerTolerance = "-2"; page.UpperTolerance = "1.5";
            first.DisplayColor = "#73C8E5";
            Assert(first.TargetTemperature == 70 && page.RangeSummary == "68 ～ 71.5 ℃", "温度输入或允许范围错误。");
            NavigatePage(page, stations[1].Id); page.TargetTemperature = "25";
            page.Parameters!.Mode = TemperatureControlMode.Uncontrolled;
            page.Parameters.DisplayColor = "#FFBC66";
            NavigatePage(page, stations[0].Id);
            Assert(page.TargetTemperature == "70" && page.ColorHex == "#73C8E5", "切换工位串用了温度或颜色。");
            Assert(context.SaveAsync().GetAwaiter().GetResult(), "温度统一保存失败。");
            var before = File.ReadAllText(path);
            page.TargetTemperature = "invalid";
            Assert(page.HasError && first.TargetTemperature is null, "非法输入被当作旧的有效数字。");
            AssertThrows<InvalidOperationException>(() => context.SaveAsync().GetAwaiter().GetResult());
            Assert(File.ReadAllText(path) == before && page.TargetTemperature == "invalid", "错误覆盖了已保存参数或编辑内容。");
            first.Mode = TemperatureControlMode.Uncontrolled;
            Assert(!page.HasError && context.SaveAsync().GetAwaiter().GetResult(), "不控温没有跳过数值校验。");
            first.Mode = TemperatureControlMode.Controlled; page.TargetTemperature = "-20.5";
            page.LowerTolerance = "2"; page.UpperTolerance = "1";
            AssertThrows<InvalidOperationException>(() => context.SaveAsync().GetAwaiter().GetResult());
            page.LowerTolerance = "-2"; page.UpperTolerance = "1.5";
            Assert(!page.HasError && page.RangeSummary == "-22.5 ～ -19 ℃", "负温度或非对称误差被拒绝。");
            first.DisplayColor = "invalid";
            AssertThrows<InvalidOperationException>(() => context.SaveAsync().GetAwaiter().GetResult());
            first.DisplayColor = "#73C8E5";
            Assert(context.SaveAsync().GetAwaiter().GetResult(), "修正后的温度保存失败。");
            var restored = new AppContext(path); restored.InitParam.GetAwaiter().GetResult();
            var left = restored.Condition!.StationConditions[0].TemperatureCondition;
            var right = restored.Condition.StationConditions[1].TemperatureCondition;
            Assert(left.TargetTemperature == -20.5 && left.LowerTolerance == -2 && left.UpperTolerance == 1.5 && left.DisplayColor == "#73C8E5"
                && right.Mode == TemperatureControlMode.Uncontrolled && right.DisplayColor == "#FFBC66", "重开丢失温度或独立颜色。");
            var snapshot = FlowEditorServices.CaptureSnapshot(context.Condition);
            first.TargetTemperature = 80;
            Assert(snapshot.StationConditions[0].TemperatureCondition.TargetTemperature == -20.5, "流程快照共享了温度对象。");
            NavigatePage(page, stations[1].Id);
            var notifications = 0; context.StationConfigurationChanged += (_, _) => notifications++;
            first.TargetTemperature = 90;
            Assert(notifications == 0 && page.TargetTemperature == "25", "旧工位事件未解绑。");
            context.RemoveStation(stations[1]);
            Assert(!page.HasStation && page.Parameters is null && !page.OpenColorPickerCommand.CanExecute(null), "删除工位没有清理温度页。");
            var legacy = JsonConvert.DeserializeObject<ProcessCondition>("{\"StationConditions\":[{}, {\"TemperatureCondition\":null}]}")!;
            legacy.NormalizeStations();
            Assert(legacy.StationConditions.All(s => s.TemperatureCondition.TargetTemperature == 25
                && s.TemperatureCondition.GetValidationError() is null), "旧文件缺失或空温度条件无法恢复默认值。");
        });
    }

    private static void TestTemperatureModelCopy()
    {
        WithTemperatureFiles(path =>
        {
            var store = new TestModelStore(path + "-models", path + "-legacy");
            var source = store.InitializeAsync().GetAwaiter().GetResult();
            source.Condition.StationConditions.Add(new StationCondition { TemperatureCondition = new()
                { TargetTemperature = 85, LowerTolerance = -0.5, UpperTolerance = 2, DisplayColor = "#AABBCC" } });
            source.Condition.NormalizeStations();
            store.SaveConditionAsync(source.Info.Id, source.Condition).GetAwaiter().GetResult();
            Assert(store.AvailableModules(source).HasFlag(ModelCopyModule.Temperature), "型号复制未提供温度模块。");
            var copy = store.CreateAsync("含温度", "TEMP", source.Info.Id, ModelCopyModule.Temperature).GetAwaiter().GetResult();
            var station = copy.Condition.StationConditions.Single();
            Assert(station.Id != source.Condition.StationConditions[0].Id && station.TemperatureCondition.TargetTemperature == 85
                && station.TemperatureCondition.DisplayColor == "#AABBCC", "温度复制未带工位结构或丢失字段。");
            station.TemperatureCondition.TargetTemperature = 100;
            var reloaded = store.LoadAsync(copy.Info.Id).GetAwaiter().GetResult();
            Assert(reloaded.Condition.StationConditions[0].TemperatureCondition.TargetTemperature == 85
                && source.Condition.StationConditions[0].TemperatureCondition.TargetTemperature == 85, "复制对象或存储共享引用。");
            var blank = store.CreateAsync("仅工位", "STATIONS", source.Info.Id, ModelCopyModule.Stations).GetAwaiter().GetResult();
            Assert(blank.Condition.StationConditions[0].TemperatureCondition.TargetTemperature == 25, "未勾选温度仍复制了源温度。");
        });
    }

    private static void TestTemperatureView()
    {
        WithTemperatureFiles(path =>
        {
            var trace = PresentationTraceSources.DataBindingSource; var level = trace.Switch.Level;
            using var errors = new BindingErrors(); trace.Switch.Level = SourceLevels.Warning; trace.Listeners.Add(errors);
            try
            {
                var context = CreateContext(); var page = new TemperatureViewModel(context);
                var stations = context.Condition!.StationConditions; NavigatePage(page, stations[0].Id);
                var view = new TemperatureView { DataContext = page }; using var host = ThemeHost(view);
                var theme = new ThemeService(path + "-theme"); Complete(theme.InitializeAsync, view); PlotLayout(view, 800, 600);
                var mode = (ComboBox)view.FindName("TemperatureMode");
                var target = (TextBox)view.FindName("TargetTemperature");
                var lower = (TextBox)view.FindName("LowerTolerance"); var upper = (TextBox)view.FindName("UpperTolerance");
                var colorButton = (Button)view.FindName("TemperatureColorButton");
                Assert(mode.Items.Cast<ComboBoxItem>().Select(i => i.Content).SequenceEqual(new[] { "控温", "不控温" }), "温控模式选项错误。");
                target.SetCurrentValue(TextBox.TextProperty, "70"); lower.SetCurrentValue(TextBox.TextProperty, "-1"); upper.SetCurrentValue(TextBox.TextProperty, "1");
                Assert(page.Parameters!.TargetTemperature == 70 && page.RangeSummary == "69 ～ 71 ℃", "真实输入没有更新参数与范围。");
                mode.SetCurrentValue(Selector.SelectedValueProperty, TemperatureControlMode.Uncontrolled); PlotLayout(view);
                Assert(!target.IsEnabled && !lower.IsEnabled && !upper.IsEnabled && colorButton.IsEnabled, "不控温禁用范围错误。");
                ((IInvokeProvider)new ButtonAutomationPeer(colorButton)).Invoke(); PlotLayout(view);
                var popup = (Popup)view.FindName("TemperatureColorPopup");
                Assert(popup.IsOpen && Descendants<HandyControl.Controls.ColorPicker>(popup.Child).Single().DataContext == page, "选色弹窗未绑定工位。");
                page.ColorDraft = Brushes.CornflowerBlue;
                AssertColor(page.PreviewBrush, "#6495ED", "选色实时预览");
                page.ConfirmColorCommand.Execute(null);
                Assert(page.Parameters.DisplayColor == "#6495ED" && !popup.IsOpen, "确认颜色没有回写。");
                page.OpenColorPickerCommand.Execute(null); page.ColorDraft = Brushes.Red; page.CancelColorCommand.Execute(null);
                Assert(page.Parameters.DisplayColor == "#6495ED", "取消选色修改了参数。");
                page.OpenColorPickerCommand.Execute(null); page.ColorDraft = Brushes.Orange;
                NavigatePage(page, stations[1].Id); page.ConfirmColorCommand.Execute(null);
                Assert(page.Parameters!.DisplayColor == TemperatureCondition.DefaultDisplayColor && !page.IsColorPickerOpen, "切换工位后选色泄漏到新工位。");
                NavigatePage(page, stations[0].Id); mode.SetCurrentValue(Selector.SelectedValueProperty, TemperatureControlMode.Controlled); PlotLayout(view);
                Assert(target.IsEnabled && target.Text == "70", "恢复控温丢失原值。");
                target.SetCurrentValue(TextBox.TextProperty, "abc"); PlotLayout(view);
                Assert(((TextBlock)view.FindName("TemperatureError")).IsVisible && page.Parameters.TargetTemperature is null, "非法输入没有可见反馈。");
                target.SetCurrentValue(TextBox.TextProperty, "70");
                foreach (var themeMode in new[] { ThemeMode.Dark, ThemeMode.Light })
                {
                    Complete(() => theme.SetThemeAsync(themeMode), view); PlotLayout(view, 800, 600);
                    AssertColor(target.Foreground, themeMode == ThemeMode.Dark ? "#E8E8EA" : "#25282D", "温度输入主题色");
                    AssertColor(((TextBlock)view.FindName("TemperaturePreviewValue")).Foreground, "#6495ED", "主题切换保留所选颜色");
                    Assert(target.BorderThickness == new Thickness(0) && target.ActualWidth > 80, "输入布局或风格错误。");
                    OperationPreview(view, $"temperature-wpf-{themeMode.ToString().ToLowerInvariant()}.png");
                }
                context.RemoveStation(stations[0]); PlotLayout(view);
                Assert(!((FrameworkElement)view.FindName("TemperatureCard")).IsVisible && !popup.IsOpen, "删除工位仍显示旧温度。");
                Assert(errors.Messages.Count == 0, string.Join("\n", errors.Messages.Take(12)));
            }
            finally { trace.Listeners.Remove(errors); trace.Switch.Level = level; }
        });
    }

    private static void TestTemperatureNavigation()
    {
        WithTemperatureFiles(path =>
        {
            var context = new AppContext(path) { Condition = new ProcessCondition() };
            using var hardware = new HardwareService(path + "-hardware", new HardwareTestFactory());
            var bootstrapper = new NavigationBootstrapper(context, hardware); bootstrapper.Run();
            var manager = bootstrapper.Manager; var root = new ContentControl();
            RegionManager.SetRegionManager(root, manager); RegionManager.SetRegionName(root, RegionConstant.MainRegion);
            using var host = ThemeHost(root);
            Request(manager, RegionConstant.MainRegion, nameof(TestSettingView));
            var settingsView = (TestSettingView)ActiveView(manager, RegionConstant.MainRegion);
            var settings = (TestSettingViewModel)settingsView.DataContext; Complete(() => settings.LoadedCommand.ExecuteAsync(null), root);
            var first = settings.AddStation(new() { Description = "常温", Prefix = "N" });
            var second = settings.AddStation(new() { Description = "高温", Prefix = "H" });
            settings.CurrentStation = first; Layout(root);
            var tabs = (ConditionBaseViewModel)((ConditionBaseView)ActiveView(manager, RegionConstant.TestSettingContentRegion)).DataContext;
            tabs.CurrentPage = tabs.Items.Single(i => i.NavigateView == nameof(TemperatureView)); Layout(root);
            var view = (TemperatureView)ActiveView(manager, RegionConstant.ConditionRegion);
            var page = (TemperatureViewModel)view.DataContext;
            Complete(settings.SaveParametersAsync, root); Assert(!settings.HasStationChanges, "初次保存未清除标记。");
            ((TextBox)view.FindName("TargetTemperature")).SetCurrentValue(TextBox.TextProperty, "71");
            Assert(settings.HasStationChanges, "温度编辑没有触发未保存标记。");
            settings.CurrentStation = second; Layout(root);
            Assert(page.Parameters!.TargetTemperature == 25 && ReferenceEquals(view, ActiveView(manager, RegionConstant.ConditionRegion)), "工位切换未复用页签或串用数据。");
            page.Parameters.DisplayColor = "#FFBC66"; page.Parameters.Mode = TemperatureControlMode.Uncontrolled;
            Complete(settings.SaveParametersAsync, root);
            var restored = new AppContext(path); restored.InitParam.GetAwaiter().GetResult();
            Assert(restored.Condition!.StationConditions[0].TemperatureCondition.TargetTemperature == 71
                && restored.Condition.StationConditions[1].TemperatureCondition.DisplayColor == "#FFBC66" && !settings.HasStationChanges, "真实页签的全量保存失败。");
        });
    }
}

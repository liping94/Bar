using System.Diagnostics;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using BarChip.View.Conditions;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestStationTemperatureReadings()
    {
        WithTemperatureFiles(path =>
        {
            var context = new AppContext(path) { Condition = OperationConfiguration(2, 0) };
            using var hardware = new HardwareService(path + "-hw", new HardwareTestFactory());
            var page = new OperationViewModel(context, new OperationTestFactory(), hardware);
            var root = new Grid(); Complete(() => page.LoadedCommand.ExecuteAsync(null), root);
            var station = page.Stations[0]; var temperature = station.Temperature;
            Assert(temperature.DisplayValue == "--.-" && temperature.State == StationTemperatureState.NoReading
                && temperature.StateText == "" && !temperature.ToolTip.Contains("温度状态"),
                "没有设备数据时不应把配置目标或示例温度当作实测值。");
            foreach (var (reading, expected) in new[] { (24d, StationTemperatureState.InRange), (26d, StationTemperatureState.InRange),
                         (23.9, StationTemperatureState.BelowRange), (26.1, StationTemperatureState.AboveRange) })
            {
                page.UpdateStationTemperature(station.Id, reading);
                Assert(temperature.State == expected && temperature.ActualTemperature == reading, "允许范围边界判断错误。");
            }
            Assert(!page.Stations[1].Temperature.HasReading && station.State == OperationState.Idle, "温度串工位或改变了生产运行状态。");
            var settings = station.Model.TemperatureCondition;
            settings.Mode = TemperatureControlMode.Uncontrolled;
            Assert(temperature.State == StationTemperatureState.Uncontrolled && temperature.ReferenceText == "实时监测" && temperature.HasReading,
                "不控温时应保留实测温度且不做范围判断。");
            settings.Mode = TemperatureControlMode.Controlled; settings.TargetTemperature = -20; settings.LowerTolerance = -2; settings.UpperTolerance = 1.5;
            Complete(() => Task.Run(() => page.UpdateStationTemperature(station.Id, -21.5)), root);
            Assert(temperature.ActualTemperature == -21.5 && temperature.State == StationTemperatureState.InRange, "采集线程更新或负温度范围失败。");
            settings.TargetTemperature = null;
            Assert(temperature.State == StationTemperatureState.InvalidConfiguration, "无效配置不应显示范围内。");
            station.Model.TemperatureCondition = new() { TargetTemperature = -20, DisplayColor = "#73C8E5" };
            context.NotifyStationConfigurationChanged(station.Id);
            Assert(temperature.ColorHex == "#73C8E5" && temperature.State == StationTemperatureState.BelowRange, "替换配置没有更新卡片。");
            var changes = 0; temperature.PropertyChanged += (_, _) => changes++;
            settings.TargetTemperature = 100;
            Assert(changes == 0, "仍监听已替换的温度配置。");
            context.Condition.StationConditions.Move(0, 1);
            Assert(page.Stations[1] == station && temperature.ActualTemperature == -21.5, "重排工位丢失实测温度。");
            foreach (var value in new double?[] { null, double.NaN, double.PositiveInfinity })
            {
                page.UpdateStationTemperature(station.Id, value);
                Assert(!temperature.HasReading && temperature.State == StationTemperatureState.NoReading && temperature.StateText == "",
                    "无效读数应清除旧温度，不显示连接状态。");
            }
            context.Condition.StationConditions.Remove(station.Model); changes = 0;
            station.Model.TemperatureCondition.DisplayColor = "#FFBC66";
            temperature.UpdateReading(25);
            Assert(changes == 0 && !temperature.HasReading, "删除工位后仍处理其参数或采集回调。");
        });
    }

    private static void TestStationTemperatureCards()
    {
        WithTemperatureFiles(path =>
        {
            var context = new AppContext(path) { Condition = OperationConfiguration(6, 0) };
            using var hardware = new HardwareService(path + "-hw", new HardwareTestFactory());
            var page = new OperationViewModel(context, new OperationTestFactory(), hardware);
            var view = new OperationView { DataContext = page };
            using var host = ThemeHost(view);
            using var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            var theme = new ThemeService(path + "-theme");
            try
            {
                Complete(() => page.LoadedCommand.ExecuteAsync(null), view);
                double?[] readings = [25, 82.4, 25.2, 86.8, 24.6, null];
                for (var i = 0; i < page.Stations.Count; i++)
                {
                    var station = page.Stations[i];
                    station.Model.Info!.Description = i is 1 or 3 or 5 ? "高温" : "常温";
                    station.Model.TemperatureCondition.TargetTemperature = i is 1 or 3 or 5 ? 85 : 25;
                    station.Model.TemperatureCondition.DisplayColor = i is 1 or 3 or 5 ? "#93BFFF" : "#65D9AC";
                    station.Synchronize(); page.UpdateStationTemperature(station.Id, readings[i]);
                }
                page.Stations[4].Model.TemperatureCondition.Mode = TemperatureControlMode.Uncontrolled;
                page.Stations[2].State = OperationState.Running; page.Stations[2].BarText = "Bar 024";
                page.Stations[2].ChipCount = 120; page.Stations[2].ChipNumber = 18;
                var list = (ListBox)view.FindName("StationList");
                foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
                {
                    Complete(() => theme.SetThemeAsync(mode), view);
                    foreach (var width in new[] { 1920, 1366, 960 })
                    {
                        PlotLayout(view, width, width == 1920 ? 1080 : 768);
                        var containers = Descendants<ListBoxItem>(list).ToArray();
                        Assert(containers.Length == 6 && containers.All(item => item.ActualHeight == 92 && item.ActualWidth == 188), "卡片尺寸不符合设计。");
                        foreach (var item in containers)
                        {
                            var value = Descendants<TextBlock>(item).Single(text => text.Name == "TemperatureValue");
                            var state = Descendants<TextBlock>(item).Single(text => text.Name == "TemperatureStateText");
                            var temperature = ((OperationStationViewModel)item.DataContext).Temperature;
                            Assert(value.IsVisible && state.IsVisible == temperature.HasReading,
                                "有效读数应显示温度判断，无读数时应隐藏状态文字和图标。");
                            AssertContrast(value.Foreground, item.Background, $"{mode} 工位温度");
                            var progress = Descendants<ProgressBar>(item).Single();
                            Assert(progress.TranslatePoint(new Point(0, progress.ActualHeight), item).Y <= item.ActualHeight, "进度条溢出卡片。");
                        }
                        OperationPreview(view, $"station-temperature-{mode.ToString().ToLowerInvariant()}-{width}.png");
                        if (width == 1920) OperationPreview((Border)view.FindName("StationStrip"), $"station-temperature-cards-{mode.ToString().ToLowerInvariant()}.png");
                    }
                }
                var selected = page.SelectedStation;
                var compare = Descendants<Button>(list).First(button => button.DataContext == page.Stations[1]);
                ((IInvokeProvider)new ButtonAutomationPeer(compare)).Invoke(); PlotLayout(view);
                Assert(page.Stations[1].IsPinned && Equals(compare.Content, "✓") && page.SelectedStation == selected, "对比按钮未工作或误切换工位。");
                page.SelectedStation = page.Stations[1]; PlotLayout(view);
                Assert(list.SelectedItem == page.Stations[1], "工位选择不同步。");
                var parameters = new TemperatureViewModel(context); NavigatePage(parameters, page.Stations[1].Id);
                parameters.TargetTemperature = "82";
                Assert(page.Stations[1].Temperature.State == StationTemperatureState.InRange, "温度设置页修改未联动到首页。");
                Assert(errors.Messages.Count == 0, "温度卡片绑定错误：" + string.Join("\n", errors.Messages));
            }
            finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); }
        });
    }
}

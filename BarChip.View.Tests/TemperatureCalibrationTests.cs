using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using BarChip.Hardware.Abstractions;
using BarChip.Language;
using BarChip.View.Conditions;
using BarChip.View.Services;
using BarChip.View.Store;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Newtonsoft.Json;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestTemperatureCalibrationPersistence()
    {
        WithCalibrationFiles(path =>
        {
            var context = CalibrationContext(path, 2); var page = new CalibrationViewModel(context);
            page.InitializeAsync().GetAwaiter().GetResult(); var vm = page.TemperatureCalibration; var first = vm.SelectedStation!;
            Assert(first.CurrentText == "—" && !vm.CanQuery && !vm.CanToggle, "Unavailable device was simulated.");
            first.Working.Text = "70"; first.Offset.Text = "4.8";
            vm.SelectedStation = vm.Stations[1]; vm.SelectedStation.Offset.Text = "-2.5"; vm.SelectedStation = first;
            Assert(first.Offset.Value == 4.8 && first.Saved.Offset == 0, "Draft isolation failed.");
            Complete(vm.SavePendingAsync, new Border());
            Assert(!vm.HasUnsavedChanges && first.Saved.ControllerSetpoint == 74.8 && vm.Stations[1].Saved.Offset == -2.5, "Independent saved values are incorrect.");
            var restored = new AppContext(path); restored.InitParam.GetAwaiter().GetResult();
            Assert(restored.Condition!.StationConditions[0].TemperatureCalibration.Offset == 4.8, "Temperature calibration did not persist.");
            first.Offset.Text = "6.5";
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Complete(() => vm.SaveCommand.ExecuteAsync(null), new Border());
            Assert(first.IsDirty && first.Saved.Offset == 4.8 && vm.MessageKey == "TcSaveFailed", "Failed save did not roll back.");
            Complete(() => vm.SaveCommand.ExecuteAsync(null), new Border());
            Assert(first.Saved.Offset == 6.5 && vm.MessageKey == "TcSavedOffline", "Offline save falsely claimed to set hardware.");
            first.Working.Text = "NaN"; Assert(!vm.CanSave && vm.ValidationKey == "TcInvalid", "NaN accepted.");
            first.Working.Text = "-273"; first.Offset.Text = "-1"; Assert(!vm.CanSave, "Below absolute zero accepted.");
            first.Working.Text = "1e308"; first.Offset.Text = "1e308"; Assert(!vm.CanSave, "Overflow accepted.");
            var culture = CultureInfo.CurrentCulture;
            try { CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE"); first.Working.Text = "70,5"; first.Offset.Text = "-0,5"; Assert(vm.CanSave && first.Snapshot()!.ControllerSetpoint == 70, "Localized decimals failed."); }
            finally { CultureInfo.CurrentCulture = culture; }
            context.RemoveStation(first.Station); Assert(vm.Stations.Count == 1 && vm.SelectedStation != first, "Removed station retained.");
            context.Condition!.StationConditions.Clear(); Assert(!vm.HasStations && !vm.CanSave && !vm.CanToggle, "Empty stations retained actions.");
            var legacy = JsonConvert.DeserializeObject<ProcessCondition>("{\"StationConditions\":[{}, {\"TemperatureCalibration\":null}]}")!; legacy.NormalizeStations();
            Assert(legacy.StationConditions.All(s => s.TemperatureCalibration.WorkingTemperature == 25 && s.TemperatureCalibration.Offset == 0), "Legacy defaults failed.");
        });
        WithCalibrationFiles(path =>
        {
            var store = new TestModelStore(path + "-models", path + "-legacy"); var source = store.InitializeAsync().GetAwaiter().GetResult();
            source.Condition.StationConditions.Add(new() { TemperatureCalibration = new() { WorkingTemperature = 70, Offset = 4.8 } }); source.Condition.NormalizeStations();
            store.SaveConditionAsync(source.Info.Id, source.Condition).GetAwaiter().GetResult();
            var copy = store.CreateAsync("温度副本", "TC", source.Info.Id, ModelCopyModule.Temperature).GetAwaiter().GetResult();
            Assert(copy.Condition.StationConditions[0].TemperatureCalibration.Offset == 4.8, "Temperature module copy lost calibration.");
            var blank = store.CreateAsync("仅工位", "ST", source.Info.Id, ModelCopyModule.Stations).GetAwaiter().GetResult();
            Assert(blank.Condition.StationConditions[0].TemperatureCalibration.Offset == 0, "Unselected temperature module copied calibration.");
        });
    }

    private sealed class CalibrationTemperatureDevice : ITemperatureCalibrationController
    {
        public bool IsConnected { get; set; } = true;
        public double MinimumSetpoint => -40;
        public double MaximumSetpoint => 150;
        public double SetpointResolution => .1;
        public double Setpoint = 25;
        public bool Output, FailRead, IgnoreOutput;
        public int Sets, Starts, Stops;
        public Task<TemperatureControllerReading> ReadAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); if (FailRead) throw new IOException("Read failed");
            return Task.FromResult(new TemperatureControllerReading(24.7, Setpoint, Output));
        }
        public Task SetSetpointAsync(double value, CancellationToken token) { token.ThrowIfCancellationRequested(); Sets++; Setpoint = value; return Task.CompletedTask; }
        public Task SetOutputAsync(bool enabled, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); if (enabled) Starts++; else Stops++; if (!IgnoreOutput) Output = enabled; return Task.CompletedTask;
        }
    }
    private static void TestTemperatureCalibrationDevices()
    {
        WithCalibrationFiles(path =>
        {
            var context = CalibrationContext(path, 2); var service = new TemperatureCalibrationService(); var device = new CalibrationTemperatureDevice();
            var page = new CalibrationViewModel(context, service); page.InitializeAsync().GetAwaiter().GetResult(); var vm = page.TemperatureCalibration; var first = vm.SelectedStation!;
            service.Bind(first.Id, device); Assert(first.Reading is null && vm.CanQuery && vm.CanToggle, "Unknown output must remain stoppable.");
            AssertThrows<InvalidOperationException>(() => service.Bind(vm.Stations[1].Id, device));
            first.Working.Text = "70"; first.Offset.Text = "4.8";
            Complete(() => vm.QueryCommand.ExecuteAsync(null), new Border());
            Assert(first.Working.Text == "70" && first.Reading!.Temperature == 24.7 && !vm.CanToggle, "Query overwrote draft or allowed unsaved start.");
            Complete(() => vm.SaveCommand.ExecuteAsync(null), new Border());
            Assert(device.Setpoint == 74.8 && device.Sets == 1 && device.Starts == 0 && !device.Output, "Set operation started output or misapplied offset.");
            Complete(() => vm.TogglePowerCommand.ExecuteAsync(null), new Border()); Assert(device.Output && first.Reading!.OutputEnabled, "Start failed.");
            first.Offset.Text = "invalid"; Assert(vm.CanToggle, "Invalid input prevented stopping.");
            Complete(() => vm.TogglePowerCommand.ExecuteAsync(null), new Border()); Assert(!device.Output, "Stop failed.");
            first.Offset.Text = "4.8"; device.Setpoint = 50;
            Complete(() => vm.TogglePowerCommand.ExecuteAsync(null), new Border()); Assert(!device.Output && vm.MessageKey == "TcPowerFailed", "Changed device setpoint permitted output.");
            Complete(() => vm.SaveCommand.ExecuteAsync(null), new Border()); device.IgnoreOutput = true;
            Complete(() => vm.TogglePowerCommand.ExecuteAsync(null), new Border()); Assert(vm.MessageKey == "TcPowerFailed", "Unconfirmed output reported success.");
            device.IgnoreOutput = false; device.FailRead = true; first.Offset.Text = "5";
            Complete(() => vm.SaveCommand.ExecuteAsync(null), new Border());
            Assert(first.Saved.Offset == 5 && first.Reading is null && vm.MessageKey == "TcApplyFailed", "Partial hardware failure misreported saved state.");
            device.FailRead = false; Complete(() => vm.QueryCommand.ExecuteAsync(null), new Border());
            first.Working.Text = "149"; first.Offset.Text = "2"; Assert(!vm.CanSave && vm.ValidationKey == "TcOutsideRange", "Device limit was ignored.");
            vm.SelectedStation = vm.Stations[1]; Assert(vm.SelectedStation.CurrentText == "—", "Another station inherited readings.");
            service.Unbind(first.Id); Assert(first.Reading is null && first.StatusKey == "TcUnavailable", "Unbind retained stale readings.");
        });
    }

    private static void TestTemperatureCalibrationView()
    {
        WithCalibrationFiles(path =>
        {
            var trace = PresentationTraceSources.DataBindingSource; var level = trace.Switch.Level;
            using var errors = new BindingErrors(); trace.Switch.Level = SourceLevels.Warning; trace.Listeners.Add(errors);
            try
            {
                LangService.Instance.SwitchLang("zh-CN");
                var context = CalibrationContext(path, 2); context.Condition!.StationConditions[0].Info!.Description = "左测试台"; context.Condition.StationConditions[1].Info!.Description = "右测试台";
                var page = new CalibrationViewModel(context); page.InitializeAsync().GetAwaiter().GetResult();
                var view = new CalibrationView { DataContext = page }; using var host = ThemeHost(view); PlotLayout(view, 1366, 768);
                ((RadioButton)view.FindName("TemperatureCalibrationTab")).IsChecked = true; PlotLayout(view, 1366, 768);
                var temp = (TemperatureCalibrationView)view.FindName("TemperaturePage");
                Assert(page.IsTemperatureCalibration && temp.IsVisible && !((Grid)view.FindName("ResultCalibrationPanel")).IsVisible, "Temperature page switching failed.");
                var working = (TextBox)temp.FindName("WorkingTemperatureInput"); var offset = (TextBox)temp.FindName("TemperatureOffsetInput");
                working.SetCurrentValue(TextBox.TextProperty, "70"); offset.SetCurrentValue(TextBox.TextProperty, "4.8"); PlotLayout(view, 1366, 768);
                Assert(page.TemperatureCalibration.SelectedStation!.Snapshot()!.ControllerSetpoint == 74.8, "Real WPF inputs did not bind.");
                Assert(Descendants<Button>(temp).Count() == 3, "Extra temperature buttons remain.");
                Assert(((TextBlock)temp.FindName("TemperatureReading")).Text == "—" && !((Button)temp.FindName("TemperaturePowerButton")).IsEnabled, "Unavailable hardware fabricated a reading or enabled output.");
                Complete(() => page.SaveCurrentCommand.ExecuteAsync(null), view);
                var theme = new ThemeService(path + "-theme"); Complete(theme.InitializeAsync, view);
                foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
                {
                    Complete(() => theme.SetThemeAsync(mode), view); PlotLayout(view, 1366, 768);
                    AssertColor(working.Background, mode == ThemeMode.Dark ? "#303030" : "#E9ECF0", "Temperature input theme");
                    OperationPreview(view, "temperature-calibration-" + mode.ToString().ToLowerInvariant() + ".png");
                }
                LangService.Instance.SwitchLang("en-US"); PlotLayout(view, 1366, 768);
                Assert(((Button)temp.FindName("QueryTemperatureButton")).Content?.ToString() == "Query", "Temperature language did not switch.");
                Assert(((TextBlock)temp.FindName("TemperatureConnectionState")).Text == "Temperature controller unavailable", "Status language is stale.");
                LangService.Instance.SwitchLang("zh-CN"); Complete(() => theme.SetThemeAsync(ThemeMode.Dark), view); PlotLayout(view, 800, 720);
                Assert(Grid.GetRow((Border)temp.FindName("TemperatureStatusPanel")) == 2, "Narrow status did not stack.");
                OperationPreview(view, "temperature-calibration-800.png");
                ((RadioButton)view.FindName("ResultCalibrationTab")).IsChecked = true; PlotLayout(view, 1200, 720);
                Assert(!page.IsTemperatureCalibration && ((DataGrid)view.FindName("StationGrid")).Items.Count == 2, "Result calibration page changed.");
                Assert(errors.Messages.Count == 0, string.Join("\n", errors.Messages.Take(20)));
            }
            finally { trace.Listeners.Remove(errors); trace.Switch.Level = level; LangService.Instance.SwitchLang("zh-CN"); }
        });
    }
}

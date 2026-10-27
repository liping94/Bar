using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using AutoMapper;
using BarChip.Flow;
using BarChip.Flow.Actions;
using BarChip.Hardware.Abstractions;
using BarChip.View.Conditions;
using BarChip.View.Constant;
using BarChip.View.Models;
using BarChip.View.Profiles;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Prism.Ioc;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestStationKeysMigration()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var legacy = JsonConvert.DeserializeObject<StationInfo>($"{{\"SourceMeterId\":\"{a}\",\"SpectrometerId\":\"{b}\"}}")!;
        Assert(legacy.DeviceBindings.Count == 2 && legacy.DeviceBindings[0].Key == "smu1", "旧单设备没有迁移为固定 Key");
        var stored = JObject.FromObject(legacy);
        Assert(stored["SourceMeterId"] is null && stored["DeviceBindings"] is JArray { Count: 2 }, "新文件仍保存旧单值字段");
        foreach (var text in new[] { $"{{\"SourceMeterId\":\"{a}\",\"DeviceBindings\":[]}}", $"{{\"DeviceBindings\":[],\"SourceMeterId\":\"{a}\"}}" })
            Assert(JsonConvert.DeserializeObject<StationInfo>(text)!.DeviceBindings.Count == 0, "显式清空被旧字段重新填回");
        Assert(JsonConvert.DeserializeObject<StationInfo>("{}")!.DeviceBindings.Count == 0, "空旧配置被自动选择设备");
        var mapper = new MapperConfiguration(c => c.AddProfile<MappingProfile>(), NullLoggerFactory.Instance).CreateMapper();
        var draft = mapper.Map<StationInfoBase>(legacy);
        Assert(!ReferenceEquals(draft.DeviceBindings, legacy.DeviceBindings), "编辑集合与已保存配置共享");
        draft.DeviceBindings.Add(new(Guid.NewGuid(), "smu2", "第二台", StationDeviceKinds.SourceMeter, Guid.NewGuid()));
        Assert(legacy.DeviceBindings.Count == 2, "添加草稿设备污染原工位");
        var snapshot = FlowEditorServices.CaptureSnapshot(draft);
        draft.DeviceBindings[0] = draft.DeviceBindings[0] with { DeviceId = Guid.NewGuid() };
        Assert(snapshot.DeviceBindings[0].DeviceId == a, "修改设备污染执行快照");
        var node = new ActionCatalog(typeof(LivScanAction).Assembly).Find("example.dual-source")!.CreateNode(0, 0);
        Assert(node.Parameters.Count == 0 && StationDeviceUsage.Find(node).Count == 0, "内置 Action 不应增加设备参数或依赖额外 Key 声明");
        node.Mode = FlowExecutionMode.Script;
        node.Script = "// devices.GetSourceMeter(\"ignore\");\nvar meter = devices.GetSourceMeter(\"custom\");";
        Assert(StationDeviceUsage.Find(node).Single().Key == "custom", "脚本识别未跳过注释或不支持自定义 Key");
    }

    private static void TestStationKeyEditor()
    {
        WithParameterFile(path =>
        {
            using var hardware = new HardwareService(path, new HardwareTestFactory());
            var source = ValidHardware("主源表"); var second = ValidHardware("第二台源表"); var spare = ValidHardware("备用源表");
            var osa = ValidHardware("光谱仪"); osa.Kind = HardwareKind.Spectrometer;
            var view = new StationInfoView(); using var host = ThemeHost(view);
            Complete(async () => { foreach (var d in new[] { source, second, spare, osa }) Assert(await hardware.SaveAsync(d), "目录准备失败"); await hardware.ConnectAsync(source.Id); }, view);
            var original = new StationInfo { Description = "工位1", Prefix = "A", SourceMeterId = source.Id };
            using var vm = (StationInfoViewModel)view.DataContext;
            var trace = PresentationTraceSources.DataBindingSource; var level = trace.Switch.Level;
            using var errors = new BindingErrors(); trace.Switch.Level = SourceLevels.Warning; trace.Listeners.Add(errors);
            try
            {
                var script = new FlowNode { Mode = FlowExecutionMode.Script, Name = "脚本节点", Script = "var meter = devices.GetSourceMeter(\"smu1\");" };
                vm.Initialize(original, hardware, key => StationDeviceUsage.Find(script).Any(r => r.Key == key) ? new[] { script.Name } : Array.Empty<string>()); Layout(view);
                var group = vm.Groups.Single(g => g.Kind == HardwareKind.SourceMeter);
                Assert(group.Choices.Count == 3 && vm.Groups.Single(g => g.Kind == HardwareKind.Spectrometer).Choices.Count == 1, "候选未按类型过滤");
                var expander = Descendants<Expander>(view).Single(e => ReferenceEquals(e.DataContext, group)); expander.IsExpanded = true; Layout(view);
                var choice = group.Choices.Single(c => c.Device.Id == second.Id);
                var checkbox = Descendants<CheckBox>(view).Single(c => ReferenceEquals(c.DataContext, choice));
                checkbox.SetCurrentValue(ToggleButton.IsCheckedProperty, true); Layout(view);
                Assert(group.Bindings.Count == 2 && group.Bindings.Last().Key == "smu2", "复选框未添加第二台源表");
                var first = group.Bindings[0];
                var input = Descendants<TextBox>(view).Single(t => ReferenceEquals(t.DataContext, first) && BindingOperations.GetBinding(t, TextBox.TextProperty)?.Path.Path == "Key");
                input.SetCurrentValue(TextBox.TextProperty, " "); vm.SureCommand.Execute(null); Layout(view);
                Assert(vm.ErrorMessage.Contains("Key") && ((TextBlock)view.FindName("StationError")).IsVisible, "空 Key 未拒绝或错误提示隐藏在滚动内容外");
                input.SetCurrentValue(TextBox.TextProperty, "smu2"); vm.SureCommand.Execute(null); Assert(vm.ErrorMessage.Contains("重复"), "重复 Key 未拒绝");
                input.SetCurrentValue(TextBox.TextProperty, "changed"); vm.SureCommand.Execute(null); Assert(vm.ErrorMessage.Contains("脚本节点"), "脚本文本引用中的 Key 被改名");
                input.SetCurrentValue(TextBox.TextProperty, "smu1"); first.RemoveCommand.Execute(null); Assert(group.Bindings.Contains(first) && vm.ErrorMessage.Contains("脚本节点"), "脚本文本引用设备被移除");
                first.Alias = " "; vm.SureCommand.Execute(null); Assert(vm.ErrorMessage.Contains("别名"), "空别名未拒绝");
                first.Alias = group.Bindings[1].Alias; vm.SureCommand.Execute(null); Assert(vm.ErrorMessage.Contains("别名"), "重复别名未拒绝");
                first.Alias = "驱动"; first.ReplaceCommand.Execute(null); Layout(view);
                var replacement = Descendants<ComboBox>(view).Single(c => ReferenceEquals(c.DataContext, first));
                replacement.IsDropDownOpen = true; Layout(view);
                Assert(PressEscape(replacement).Handled && !replacement.IsDropDownOpen && vm.Result is not null, "替换下拉 Esc 没有只关闭列表");
                first.Picker.Selected = first.Picker.Choices.Single(c => c.Id == second.Id);
                Assert(first.DeviceId == source.Id && vm.ErrorMessage.Contains("重复"), "允许重复绑定实际设备");
                first.Picker.Selected = first.Picker.Choices.Single(c => c.Id == spare.Id);
                Assert(first.Key == "smu1" && first.DeviceId == spare.Id && first.Id == original.DeviceBindings[0].Id, "替换设备改变了 Key 或记录 ID");
                Assert(original.DeviceBindings.Count == 1 && original.SourceMeterId == source.Id, "编辑草稿污染原工位");
                vm.CloseCommand.Execute(null); Assert(vm.Result is null && original.SourceMeterId == source.Id, "取消未丢弃草稿");
                vm.Initialize(original, hardware); group = vm.Groups.Single(g => g.Kind == HardwareKind.SourceMeter);
                group.Choices.Single(c => c.Device.Id == second.Id).IsSelected = true;
                var key = group.Bindings.Last(); key.Key = " Custom.Key "; key.Alias = "第二台";
                vm.SureCommand.Execute(null); Assert(vm.Result!.DeviceBindings.Count == 2 && vm.Result.DeviceBindings[1].Key == "Custom.Key", "确认未保存自定义 Key");
                vm.Initialize(vm.Result, hardware); Layout(view);
                StationSnapshot(view, "station-keys-dark"); CheckStationAppearance(view, ThemeMode.Dark);
                var theme = new ThemeService(path + ".theme");
                try { Complete(() => theme.SetThemeAsync(ThemeMode.Light), view); Layout(view); StationSnapshot(view, "station-keys-light"); CheckStationAppearance(view, ThemeMode.Light); }
                finally { Complete(() => theme.SetThemeAsync(ThemeMode.Dark), view); File.Delete(path + ".theme"); }
                Complete(() => hardware.DisconnectAsync(source.Id), view);
                source.Name = "目录改名"; Complete(async () => Assert(await hardware.SaveAsync(source), "目录更新失败"), view);
                Assert(vm.AllBindings.First().Picker.Selected.Name == source.Name, "目录改名未更新");
                Complete(async () => Assert(await hardware.DeleteAsync(source.Id), "删除设备失败"), view);
                vm.SureCommand.Execute(null); Assert(vm.ErrorMessage.Contains("已移除"), "失效引用未保留提示");
                Assert(errors.Messages.Count == 0, string.Join("\n", errors.Messages.Take(10)));
            }
            finally { trace.Listeners.Remove(errors); trace.Switch.Level = level; }
        });
    }

    private static void TestStationKeySummary()
    {
        BarChip.Language.LangService.Instance.SwitchLang("zh-CN");
        WithParameterFile(path => WithParameterFile(hardwarePath =>
        {
            using var hardware = new HardwareService(hardwarePath, new HardwareTestFactory());
            var context = new AppContext(path); context.InitParam.GetAwaiter().GetResult();
            var bootstrapper = new NavigationBootstrapper(context, hardware); bootstrapper.Run();
            var manager = bootstrapper.Manager; var root = new ContentControl { Width = 1366, Height = 768 };
            RegionManager.SetRegionManager(root, manager); RegionManager.SetRegionName(root, RegionConstant.MainRegion);
            using var host = ThemeHost(root); var notifications = new StackPanel(); HandyControl.Controls.Growl.SetToken(notifications, "HomePage");
            var trace = PresentationTraceSources.DataBindingSource; var level = trace.Switch.Level;
            using var errors = new BindingErrors(); trace.Switch.Level = SourceLevels.Warning; trace.Listeners.Add(errors);
            try
            {
                var source = ValidHardware("源表一"); var second = PssHardware("源表二");
                Complete(async () => { await hardware.SaveAsync(source); await hardware.SaveAsync(second); await hardware.ConnectAsync(source.Id); }, root);
                Request(manager, RegionConstant.MainRegion, nameof(TestSettingView)); Layout(root);
                var view = (TestSettingView)ActiveView(manager, RegionConstant.MainRegion); var vm = (TestSettingViewModel)view.DataContext;
                Complete(() => vm.LoadedCommand.ExecuteAsync(null), root);
                var station = vm.AddStation(new() { Description = "多表工位", DeviceBindings = new()
                {
                    new(Guid.NewGuid(), "smu1", "驱动", StationDeviceKinds.SourceMeter, source.Id),
                    new(Guid.NewGuid(), "smu2", "偏置", StationDeviceKinds.SourceMeter, second.Id)
                }});
                var other = vm.AddStation(new() { Description = "另一个工位", SourceMeterId = source.Id }); vm.CurrentStation = station; Layout(root);
                var summary = (Border)view.FindName("StationSummary");
                Assert(vm.DeviceSummaries.Count == 2 && Descendants<TextBlock>(summary).Any(t => t.Text == "smu2 · 偏置"), "摘要未显示全部源表及 Key");
                Assert(Descendants<TextBlock>(summary).Any(t => t.Text == "已连接"), "摘要没有实时状态");
                foreach (var width in new[] { 1920, 1366, 1000 })
                {
                    MotionSnapshot(root, $"station-keys-summary-{width}", width, 768);
                    var group = (ScrollViewer)view.FindName("StationHardwareGroup");
                    Assert(group.TranslatePoint(new Point(group.ActualWidth, 0), view).X <= view.ActualWidth, "硬件状态超出工作区");
                }
                var id = station.Id; var info = station.Info; var conditions = station.LivCondition;
                var changed = new StationInfoBase { Description = station.Info!.Description, DeviceBindings = station.Info.DeviceBindings.Select(b => b.Key == "smu2" ? b with { Alias = "新别名" } : b).ToList() };
                vm.UpdateStation(station, changed); Layout(root);
                Assert(ReferenceEquals(station.Info, info) && ReferenceEquals(station.LivCondition, conditions) && station.Id == id, "更新硬件替换工位身份或测试条件");
                Assert(vm.DeviceSummaries[1].Binding.Alias == "新别名" && vm.HasStationChanges, "多设备变更未刷新摘要和保存状态");
                var originalBindings = changed.DeviceBindings.ToList();
                changed.DeviceBindings = originalBindings.Select(b => b.Key == "smu1" ? b with { DeviceId = second.Id } : b).ToList();
                vm.UpdateStation(station, changed); Layout(root);
                Assert(station.LivCondition!.CurrentRange?.ModelId == second.ModelId
                    && station.EaCondition!.CurrentRangeSelection?.ModelId == second.ModelId,
                    "工位编辑替换源表后，LIV 或 EA 仍引用旧源表档位。");
                Assert(other.LivCondition!.CurrentRange?.ModelId != second.ModelId, "编辑工位替换源表影响了其它工位。");
                changed.DeviceBindings = originalBindings;
                vm.UpdateStation(station, changed); Layout(root);
                Complete(vm.SaveParametersAsync, root); var restored = new AppContext(path); restored.InitParam.GetAwaiter().GetResult();
                Assert(restored.Condition!.StationConditions[0].Info!.DeviceBindings.SequenceEqual(station.Info.DeviceBindings), "设备 Key 保存恢复失真");
                station.Info.Prefix = "未保存";
                using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) Complete(vm.SaveParametersAsync, root);
                Assert(vm.HasStationChanges && station.Info.Prefix == "未保存", "保存失败丢失修改");
                vm.CurrentStation = other; Layout(root); Assert(vm.DeviceSummaries.Count == 1 && vm.DeviceSummaries[0].Binding.DeviceId == source.Id, "工位切换串用 Key");
                other.Info!.DeviceBindings = new(); Layout(root); Assert(vm.DeviceSummaries.Count == 0, "清空集合后遗留旧设备");
                vm.CurrentStation = station; Complete(() => hardware.DisconnectAsync(source.Id), root); Complete(async () => await hardware.DeleteAsync(source.Id), root); Layout(root);
                Assert(vm.DeviceSummaries[0].Picker.Selected.IsMissing && station.Info.DeviceBindings[0].DeviceId == source.Id, "目录删除后引用丢失");
                vm.CurrentStation = null; Layout(root); Assert(summary.Visibility == Visibility.Collapsed, "公共页未隐藏工位摘要");
                Assert(errors.Messages.Count == 0, string.Join("\n", errors.Messages.Take(10)));
            }
            finally { trace.Listeners.Remove(errors); trace.Switch.Level = level; HandyControl.Controls.Growl.SetToken(notifications, null); host.RootVisual = null; RegionManager.SetRegionManager(root, null); ContainerLocator.ResetContainer(); }
        }));
    }
}

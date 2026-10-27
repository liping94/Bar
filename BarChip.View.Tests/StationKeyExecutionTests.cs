using System.Diagnostics;
using System.Windows.Controls;
using System.Windows.Data;
using BarChip.Flow;
using BarChip.Flow.Actions;
using BarChip.Hardware.Abstractions;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using FlowEngine;
using Instrument.Interfaces;
using Prism.DryIoc;
using Prism.Ioc;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestStationKeyExecution()
    {
        WithParameterFile(path =>
        {
            using var hardware = new HardwareService(path, new HardwareTestFactory());
            var container = new DryIocContainerExtension();
            container.RegisterInstance(hardware);
            container.RegisterSingleton<IStationHardware, StationHardwareService>();
            FlowEditorServices.Register(container, typeof(LivScanAction).Assembly, typeof(KeyVisitAction).Assembly);
            var services = container.Resolve<FlowEditorServices>();
            var source = ValidHardware("驱动源表"); var bias = ValidHardware("偏置源表"); var spare = ValidHardware("备用源表");
            source.Lan.IpAddress = "192.168.1.101"; bias.Lan.IpAddress = "192.168.1.102"; spare.Lan.IpAddress = "192.168.1.103";
            var root = new Grid();
            Complete(async () =>
            {
                foreach (var device in new[] { source, bias, spare }) { await hardware.SaveAsync(device); await hardware.ConnectAsync(device.Id); }
            }, root);
            StationCondition Station(string name, Guid first, Guid second)
            {
                var graph = FlowConfiguration.CreateEmpty();
                var node = services.Catalog.Find("test.key.visit")!.CreateNode(0, 0); graph.Nodes.Add(node);
                graph.Connections.Add(new() { SourceId = graph.Nodes[0].Id, TargetId = node.Id });
                graph.Connections.Add(new() { SourceId = node.Id, TargetId = graph.Nodes[1].Id });
                return new() { Id = Guid.NewGuid(), Info = new() { Description = name, DeviceBindings = new()
                {
                    new(Guid.NewGuid(), "smu1", "驱动", StationDeviceKinds.SourceMeter, first),
                    new(Guid.NewGuid(), "smu2", "偏置", StationDeviceKinds.SourceMeter, second)
                } }, FlowConfiguration = graph };
            }
            StationDefinition Build(StationCondition station) => services.BuildStation(station, services.CreateAction);
            var a = Station("工位 A", source.Id, bias.Id); var b = Station("工位 B", bias.Id, source.Id);
            var definition = new ProcessDefinition("Key 快照").Add(Build(a)).Add(Build(b));
            a.Info!.DeviceBindings = a.Info.DeviceBindings.Select(d => d.Key == "smu1" ? d with { DeviceId = spare.Id, Alias = "新别名" } : d).ToList();
            Complete(async () =>
            {
                var log = new KeyTestLogger();
                var result = await Task.Run(() => new ProcessRunner<KeyVisits>(definition, log).RunAsync(new()));
                Assert(result.State == FlowExecutionState.Completed, result.Error?.ToString() ?? "多表流程失败");
                var visits = result.Data.Items;
                Assert(visits.Count == 2 && !ReferenceEquals(visits[0].First, visits[0].Second)
                    && ReferenceEquals(visits[0].First, visits[1].Second) && ReferenceEquals(visits[0].Second, visits[1].First), "同类多表实例或跨工位 Key 解析错误");
                Assert(log.Items.Any(l => l.Message.Contains("smu1") && l.Message.Contains(source.Name) && l.Message.Contains(source.Endpoint)), "日志没有具体 Key、设备名和地址");
                var replaced = await Task.Run(() => new ProcessRunner<KeyVisits>(new ProcessDefinition("替换").Add(Build(a))).RunAsync(new()));
                Assert(replaced.State == FlowExecutionState.Completed && !ReferenceEquals(replaced.Data.Items.Single().First, visits[0].First)
                    && ReferenceEquals(replaced.Data.Items.Single().Second, visits[0].Second), "替换未解析到新设备或旧快照被修改");

                var script = Station("脚本工位", source.Id, bias.Id);
                script.Info!.DeviceBindings[0] = script.Info.DeviceBindings[0] with { Key = "custom.key" };
                var node = script.FlowConfiguration!.Nodes.Last(); node.Mode = FlowExecutionMode.Script;
                node.Script = "using (var devices = await Hardware.AcquireAsync(Context, new[] { "
                    + "new StationDeviceRequest(StationDeviceKinds.SourceMeter, \"custom.key\"), new StationDeviceRequest(StationDeviceKinds.SourceMeter, \"smu2\") }, CancellationToken)) { "
                    + "if (object.ReferenceEquals(devices.GetSourceMeter(\"custom.key\"), devices.GetSourceMeter(\"smu2\"))) throw new System.Exception(\"实例重复\"); }";
                var scriptResult = await Task.Run(() => new ProcessRunner<object>(new ProcessDefinition("脚本").Add(Build(script))).RunAsync(new()));
                Assert(scriptResult.State == FlowExecutionState.Completed, scriptResult.Error?.ToString() ?? "Key API 脚本编译或执行失败");
                var provider = container.Resolve<IStationHardware>(); var context = visits[0].Context;
                async Task Reject(IReadOnlyCollection<StationDeviceRequest> requests, string expected)
                {
                    try { using var lease = await provider.AcquireAsync(context, requests); }
                    catch (InvalidOperationException ex) { Assert(ex.Message.Contains(expected) && ex.Message.Contains("工位 A"), ex.Message); return; }
                    throw new InvalidOperationException("未拒绝：" + expected);
                }
                await Reject(new[] { new StationDeviceRequest(StationDeviceKinds.SourceMeter, "missing") }, "未配置");
                await Reject(new[] { new StationDeviceRequest(StationDeviceKinds.Spectrometer, "smu1") }, "不是光谱仪");
                await Reject(new[] { new StationDeviceRequest(StationDeviceKinds.SourceMeter, " ") }, "Key");
                await Reject(new[] { new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu1"), new StationDeviceRequest(StationDeviceKinds.SourceMeter, " smu1 ") }, "重复申请");
                var pendingRange = SourceRangeSelections.Choice(SourceRangeSelections.Effective(source)
                    .First(r => r.Role == Instrument.Models.SourceRangeRole.Current), source, "smu1");
                await Reject(new[] { new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu1")
                {
                    Ranges = new[] { pendingRange.ToRequest(Instrument.Models.SourceRangeRole.Current) }
                } }, "待驱动协议验证");
                try { using var lease = await provider.AcquireAsync(context, StationDeviceKinds.SourceMeter); throw new Exception("旧接口静默选第一台"); }
                catch (InvalidOperationException ex) { Assert(ex.Message.Contains("按 Key"), ex.Message); }
                await hardware.DisconnectAsync(source.Id);
                await Reject(new[] { new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu1") }, "尚未连接");
                await hardware.DeleteAsync(source.Id);
                await Reject(new[] { new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu1") }, "已删除或不存在");
            }, root);
        });
    }

    private static void TestStationKeyFlowView()
    {
        WithParameterFile(path =>
        {
            using var hardware = new HardwareService(path, new HardwareTestFactory());
            var source = ValidHardware("实际源表 01"); var bias = ValidHardware("实际源表 02"); var spare = ValidHardware("替换源表 03");
            var context = CreateContext(); var station = context.Condition!.StationConditions[0];
            var services = new FlowEditorServices(new ActionCatalog(typeof(DualSourceAccessAction).Assembly), new CSharpScriptService());
            var page = new FlowConfigurationViewModel(context, services, hardware: hardware);
            NavigatePage(page, station.Id);
            var node = page.AddAction(services.Catalog.Find("example.dual-source")!, new(180, 80))!;
            station.Info!.DeviceBindings = new()
            {
                new(Guid.NewGuid(), "smu1", "驱动", StationDeviceKinds.SourceMeter, source.Id),
                new(Guid.NewGuid(), "smu2", "偏置", StationDeviceKinds.SourceMeter, bias.Id)
            };
            var view = new FlowConfigurationView { DataContext = page }; using var host = ThemeHost(view);
            var trace = PresentationTraceSources.DataBindingSource; var level = trace.Switch.Level;
            using var errors = new BindingErrors(); trace.Switch.Level = SourceLevels.Warning; trace.Listeners.Add(errors);
            try
            {
                Complete(async () => { foreach (var d in new[] { source, bias, spare }) await hardware.SaveAsync(d); }, view); Layout(view);
                Assert(!page.HasDeviceUses && node.Parameters.Count == 0, "内置 Action 不应要求设备声明或节点绑定");
                node.Mode = FlowExecutionMode.Script;
                node.Script = "var meter1 = devices.GetSourceMeter(\"smu1\"); var meter2 = devices.GetSourceMeter(\"smu2\");"; Layout(view);
                Assert(page.DeviceUses.Count == 2, "脚本字面量 Key 没有自动识别");
                Assert(Descendants<TextBlock>(view).Any(t => t.IsVisible && t.Text == source.Name)
                    && Descendants<TextBlock>(view).Any(t => t.IsVisible && t.Text == bias.Name), "属性面板没有真实绑定 Key 对应设备");
                station.Info.DeviceBindings = station.Info.DeviceBindings.Select(d => d.Key == "smu1" ? d with { DeviceId = spare.Id, Alias = "改名" } : d).ToList(); Layout(view);
                Assert(page.DeviceUses.First().Alias == "改名" && Descendants<TextBlock>(view).Any(t => t.Text == spare.Name), "工位替换后流程只读结果未刷新");
                StationSnapshot(view, "station-key-flow-devices");
                station.Info.DeviceBindings = station.Info.DeviceBindings.Take(1).ToList(); Layout(view);
                Assert(page.DeviceUses.Last().Error.Contains("未配置"), "缺少 Key 未提示");
                node.Mode = FlowExecutionMode.Script; node.Script = "// devices.GetSourceMeter(\"ignored\");\nvar x = devices.GetSourceMeter(\"custom.key\");"; Layout(view);
                Assert(page.DeviceUses.Count == 1 && page.DeviceUses[0].Key == "custom.key", "脚本编辑后引用展示未更新");
                StationSnapshot(view, "station-key-flow-readonly");
                node.Mode = FlowExecutionMode.BuiltIn; Layout(view);
                Assert(!page.HasDeviceUses, "切回内置 Action 后仍展示已停用的脚本引用");
                Assert(errors.Messages.Count == 0, string.Join("\n", errors.Messages.Take(10)));
            }
            finally { trace.Listeners.Remove(errors); trace.Switch.Level = level; }
        });
    }

    private sealed class KeyTestLogger : IFlowLogger
    {
        public List<FlowLogEntry> Items { get; } = new();
        public void Log(FlowLogEntry entry) => Items.Add(entry);
    }
}

[FlowAction("test.key.visit", "多表 Key 访问测试", SupportsScript = true)]
public sealed class KeyVisitAction(IStationHardware hardware) : IFlowAction
{
    public string Name => "Key 访问";
    public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        using var lease = await hardware.AcquireAsync(context, new[]
        {
            new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu1"),
            new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu2")
        }, cancellationToken);
        context.GetData<KeyVisits>().Items.Add(new(context, lease.GetSourceMeter("smu1"), lease.GetSourceMeter("smu2")));
    }
}
public sealed record KeyVisit(IProcessContext Context, ISourceMeter First, ISourceMeter Second);
public sealed class KeyVisits { public List<KeyVisit> Items { get; } = new(); }

using System.Windows.Controls;
using BarChip.Common.Models;
using BarChip.Flow;
using BarChip.Flow.Actions;
using BarChip.Hardware;
using BarChip.Hardware.Abstractions;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using FlowEngine;
using Instrument.Interfaces;
using Newtonsoft.Json.Linq;
using Prism.DryIoc;
using Prism.Ioc;
using Spectrometer.Interfaces;
using Spectrometer.Models;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestStationDeviceAccess()
    {
        WithParameterFile(path =>
        {
            var root = new Grid();
            var registry = HardwareDriverRegistry.CreateBuiltIn();
            var spectra = new Dictionary<Guid, AccessTestSpectrometer>();
            registry.RegisterSpectrometer("TestSpectrum", (context, _) =>
            {
                var driver = new AccessTestSpectrometer(); spectra.Add(context.Device.Id, driver);
                return new ValueTask<ISpectrometer>(driver);
            });
            var runtime = new HardwareRuntimeService(registry);
            using var hardware = new HardwareService(path, new HardwareTestFactory(), runtime);
            var container = new DryIocContainerExtension();
            container.RegisterInstance(hardware);
            container.RegisterSingleton<IStationHardware, StationHardwareService>();
            FlowEditorServices.Register(container, typeof(LivScanAction).Assembly, typeof(DeviceVisitAction).Assembly);
            var services = container.Resolve<FlowEditorServices>();
            var provider = container.Resolve<IStationHardware>();
            Assert(ReferenceEquals(provider, container.Resolve<IStationHardware>()), "设备适配服务不是单例");
            Assert(!ReferenceEquals(container.Resolve<LivScanAction>(), container.Resolve<LivScanAction>()), "Action 应为瞬态");
            var configs = new[] { ValidHardware("源表 A"), ValidHardware("源表 B"),
                ValidHardware("光谱仪 A"), ValidHardware("光谱仪 B") };
            configs[2].Kind = configs[3].Kind = HardwareKind.Spectrometer;
            configs[2].Model = configs[3].Model = "TestSpectrum";
            Complete(async () =>
            {
                foreach (var config in configs) { Assert(await hardware.SaveAsync(config), "设备保存失败"); await hardware.ConnectAsync(config.Id); }
            }, root);
            StationCondition Config(string name, Guid? sourceId, Guid? spectrumId, string actionId = "test.device.visit")
            {
                var graph = FlowConfiguration.CreateEmpty();
                var node = services.Catalog.Find(actionId)!.CreateNode(0, 0);
                graph.Nodes.Add(node);
                graph.Connections.Add(new() { SourceId = graph.Nodes[0].Id, TargetId = node.Id });
                graph.Connections.Add(new() { SourceId = node.Id, TargetId = graph.Nodes[1].Id });
                return new StationCondition { Id = Guid.NewGuid(), Info = new StationInfo
                    { Description = name, SourceMeterId = sourceId, SpectrometerId = spectrumId }, FlowConfiguration = graph };
            }
            StationDefinition Build(StationCondition station) => services.BuildStation(station, type => (IFlowAction)container.Resolve(type));
            var a = Config("工位 A", configs[0].Id, configs[2].Id);
            var b = Config("工位 B", configs[1].Id, configs[3].Id);
            var serialized = JObject.FromObject(a);
            Assert(serialized["SourceMeterId"] is null && serialized["StationId"] is null, "接口属性改变了保存格式");
            var definition = new ProcessDefinition("设备测试").Add(Build(a)).Add(Build(b));
            Assert(spectra.Count == 0, "扫描/构建流程创建了驱动");
            a.Info!.SourceMeterId = configs[1].Id; a.Info.SpectrometerId = configs[3].Id;
            Complete(async () =>
            {
                var result = await Task.Run(() => new ProcessRunner<DeviceVisits>(definition).RunAsync(new DeviceVisits()));
                Assert(result.State == FlowExecutionState.Completed, result.Error?.ToString() ?? "执行失败");
                var visits = result.Data.Items;
                Assert(visits.Count == 2 && visits[0].SourceId == configs[0].Id && visits[1].SourceId == configs[1].Id,
                    "界面修改污染了执行快照");
                Assert(!ReferenceEquals(visits[0].Source, visits[1].Source)
                    && ReferenceEquals(visits[0].Spectrum, spectra[configs[2].Id])
                    && ReferenceEquals(visits[1].Spectrum, spectra[configs[3].Id]), "两个工位取错设备实例");

                var page = new HardwareViewModel(hardware);
                await page.LoadedCommand.ExecuteAsync(null);
                page.CurrentDevice = page.Devices.Single(item => item.Id == configs[0].Id);
                using (var lease = await provider.AcquireAsync(visits[0].Context, StationDeviceKinds.SourceMeter))
                {
                    Assert(ReferenceEquals(lease.SourceMeter, visits[0].Source), "同一连接未复用驱动");
                    // 回到 UI 消息队列，等待后台占用通知发布。
                    await System.Windows.Threading.Dispatcher.Yield();
                    Assert(page.CurrentDevice.Runtime.IsInUse && page.CurrentDevice.StatusText == "流程使用中", "占用状态没有更新到 UI");
                    Assert(!page.ToggleConnectionCommand.CanExecute(null), "占用期间断开按钮仍可用");
                    var rejected = false;
                    try { await hardware.DisconnectAsync(configs[0].Id); } catch (InvalidOperationException) { rejected = true; }
                    Assert(rejected, "占用中允许断开");
                    rejected = false;
                    try { await hardware.SaveAsync(configs[0]); } catch (InvalidOperationException) { rejected = true; }
                    Assert(rejected, "占用中允许保存");
                    rejected = false;
                    try { await hardware.DeleteAsync(configs[0].Id); } catch (InvalidOperationException) { rejected = true; }
                    Assert(rejected, "占用中允许删除");
                }
                await System.Windows.Threading.Dispatcher.Yield();
                Assert(!page.CurrentDevice.Runtime.IsInUse && page.ToggleConnectionCommand.CanExecute(null), "释放后页面状态未恢复");

                var scriptStation = Config("脚本工位", configs[0].Id, configs[2].Id);
                var scriptNode = scriptStation.FlowConfiguration!.Nodes.Single(n => n.Kind == FlowNodeKind.Action);
                scriptNode.Mode = FlowExecutionMode.Script;
                scriptNode.Script = "using (var devices = await Hardware.AcquireAsync(Context, StationDeviceKinds.SourceMeter | StationDeviceKinds.Spectrometer, CancellationToken)) { "
                    + "Context.Log(devices.SourceMeter.Channels.Count.ToString()); var osa = devices.Spectrometer; }";
                var scriptDefinition = new ProcessDefinition("脚本").Add(Build(scriptStation));
                var scriptResult = await Task.Run(() => new ProcessRunner<object>(scriptDefinition).RunAsync(new object()));
                Assert(scriptResult.State == FlowExecutionState.Completed, scriptResult.Error?.ToString() ?? "脚本设备注入失败");

                async Task CheckFailure(StationCondition station, string message)
                {
                    var definition = new ProcessDefinition("错误检查").Add(Build(station));
                    var result = await Task.Run(() => new ProcessRunner<DeviceVisits>(definition).RunAsync(new DeviceVisits()));
                    Assert(result.State == FlowExecutionState.Failed && result.Error!.ToString().Contains(message)
                        && result.Error.ToString().Contains(station.Info!.Description!), $"错误缺少工位及原因：{result.Error}");
                }
                await CheckFailure(Config("缺少绑定", null, configs[2].Id), "未配置源表");
                await CheckFailure(Config("设备不存在", Guid.NewGuid(), configs[2].Id), "已删除或不存在");
                await CheckFailure(Config("类型错误", configs[2].Id, configs[3].Id), "不是源表");
                await hardware.DisconnectAsync(configs[0].Id);
                await CheckFailure(Config("尚未连接", configs[0].Id, configs[2].Id), "尚未连接");
                configs[0].Model = "Unknown"; await hardware.SaveAsync(configs[0]); await hardware.ConnectAsync(configs[0].Id);
                Assert(hardware.GetRuntime(configs[0].Id).DriverMessage.Contains("尚未注册"), "页面没有区分驱动与通信状态");
                await CheckFailure(Config("未知型号", configs[0].Id, configs[2].Id), "尚未注册测量驱动");
            }, root);
        });
    }
}

[FlowAction("test.device.visit", "测试设备访问", SupportsScript = true)]
public sealed class DeviceVisitAction(IStationHardware hardware) : IFlowAction
{
    public string Name => "设备访问";
    public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        using var lease = await hardware.AcquireAsync(context,
            StationDeviceKinds.SourceMeter | StationDeviceKinds.Spectrometer, cancellationToken);
        context.GetData<DeviceVisits>().Items.Add(new DeviceVisit(context,
            context.GetStationSettings<IStationHardwareBindings>().SourceMeterId!.Value, lease.SourceMeter, lease.Spectrometer));
    }
}
public sealed record DeviceVisit(IProcessContext Context, Guid SourceId, ISourceMeter Source, ISpectrometer Spectrum);
public sealed class DeviceVisits { public List<DeviceVisit> Items { get; } = new(); }
internal sealed class AccessTestSpectrometer : ISpectrometer
{
    public Task<bool> InitAsync(SpectrometerOptions options) => throw new NotSupportedException();
    public Task<bool> GetOsaSourceData(uint dataLength, double[] osaWave, double[] osaPoData, ref string error) => throw new NotSupportedException();
    public IAsyncEnumerable<OsaPoint> CalcOsaData(IEnumerable<SimpleConditionItem> conditions) => throw new NotSupportedException();
    public void Disconnect() { }
}

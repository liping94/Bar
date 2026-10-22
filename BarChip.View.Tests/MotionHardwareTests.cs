using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AutoMapper;
using BarChip.Flow;
using BarChip.Hardware.Abstractions;
using BarChip.TestSupport;
using BarChip.View.Conditions;
using BarChip.View.Constant;
using BarChip.View.Models;
using BarChip.View.Profiles;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using FlowEngine;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json;
using Prism.Regions;
using TcpCommunication;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static async Task AwaitMotion(Func<bool> check)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!check()) await Task.Delay(10, timeout.Token);
    }

    private static void TestMotionHardwareIntegration()
    {
        WithParameterFile(path => Complete(async () =>
        {
            await using var serverA = new LoopbackMotionServer();
            await using var serverB = new LoopbackMotionServer();
            using var hardware = new HardwareService(path, new HardwareTestFactory(), motionFactory: new MotionTestFactory());
            var page = new HardwareViewModel(hardware);
            await page.LoadedCommand.ExecuteAsync(null);
            var a = page.AddDevice(HardwareKind.MotionController, "运控 A");
            Assert(a.Draft.Lan.IpAddress == "127.0.0.1" && a.Draft.Lan.Port == "5000" && a.Draft.Timeout == "3000"
                && a.Draft.Model == "TCP 运动控制" && !a.Draft.AutoConnect && a.Modes.Count == 1, "运控默认配置错误");
            a.Draft.ConnectionMode = HardwareConnectionMode.Serial;
            Assert(a.Draft.Validate().Contains("不支持"), "运控允许使用串口");
            a.Draft.ConnectionMode = HardwareConnectionMode.Lan;
            a.Draft.Lan.Port = serverA.Port.ToString();
            Assert(await page.SaveDeviceAsync(a), "运控配置保存失败");
            var b = page.AddDevice(HardwareKind.MotionController, "运控 B");
            b.Draft.Lan.Port = serverB.Port.ToString(); b.Draft.AutoConnect = true;
            Assert(await page.SaveDeviceAsync(b), "第二台运控保存失败");
            a.Draft.Name = "未保存修改"; page.CurrentDevice = a; page.RevertCommand.Execute(null);
            Assert(a.Draft.Name == "运控 A", "运控撤销失败");
            await hardware.ConnectAsync(a.Id); await hardware.ConnectOnStartupAsync();
            await hardware.ConnectAsync(a.Id);
            await AwaitMotion(() => serverA.Connections == 1 && serverB.Connections == 1);
            Assert(a.Runtime.Status == HardwareConnectionStatus.Connected && b.Runtime.Status == HardwareConnectionStatus.Connected
                && serverA.Requests.IsEmpty && serverB.Requests.IsEmpty, "配置页连接发送了命令或未连接");
            var provider = new StationHardwareService(hardware);
            var catalog = new ActionCatalog(typeof(MotionVisitAction).Assembly);
            var scripts = new CSharpScriptService(provider);
            var services = new FlowEditorServices(catalog, scripts);
            StationCondition Station(string name, Guid? id, bool script = false)
            {
                var graph = FlowConfiguration.CreateEmpty();
                var node = catalog.Find("test.motion.visit")!.CreateNode(0, 0);
                if (script)
                {
                    node.Mode = FlowExecutionMode.Script;
                    node.Script = "using (var lease = await Hardware.AcquireAsync(Context, StationDeviceKinds.MotionController, CancellationToken)) { "
                        + "ITcpCommunicationClient client = lease.Monitor; await client.SendAndWaitAsync<int,int>(42, cancellationToken: CancellationToken); }";
                }
                graph.Nodes.Add(node);
                graph.Connections.Add(new() { SourceId = graph.Nodes[0].Id, TargetId = node.Id });
                graph.Connections.Add(new() { SourceId = node.Id, TargetId = graph.Nodes[1].Id });
                return new() { Id = Guid.NewGuid(), Info = new() { Description = name, MotionControllerId = id }, FlowConfiguration = graph };
            }
            StationDefinition Build(StationCondition station) => services.BuildStation(station,
                type => type == typeof(MotionVisitAction) ? new MotionVisitAction(provider) : (IFlowAction)Activator.CreateInstance(type)!);
            var stationA = Station("工位 A", a.Id); var stationB = Station("工位 B", b.Id);
            var definition = new ProcessDefinition("运控绑定").Add(Build(stationA)).Add(Build(stationB));
            stationA.Info!.MotionControllerId = b.Id;
            var result = await Task.Run(() => new ProcessRunner<MotionVisits>(definition).RunAsync(new()));
            Assert(result.State == FlowExecutionState.Completed, result.Error?.ToString() ?? "运控 Action 失败");
            var visits = result.Data.Items.ToArray();
            Assert(visits.Length == 2 && visits.Any(v => v.Id == a.Id) && visits.Any(v => v.Id == b.Id), "执行快照串用了工位运控绑定");
            var context = visits.Single(v => v.Id == a.Id).Context;
            using (var lease = await provider.AcquireAsync(context, StationDeviceKinds.MotionController))
            {
                Assert(a.Runtime.IsInUse && !page.ToggleConnectionCommand.CanExecute(null), "运控占用状态未同步");
                AssertThrows<InvalidOperationException>(() => hardware.DisconnectAsync(a.Id).GetAwaiter().GetResult());
            }
            var scripted = new ProcessDefinition("脚本").Add(Build(Station("脚本工位", a.Id, true)));
            var scriptResult = await Task.Run(() => new ProcessRunner<MotionVisits>(scripted).RunAsync(new()));
            Assert(scriptResult.State == FlowExecutionState.Completed && serverA.Connections == 1, scriptResult.Error?.ToString() ?? "脚本新建了连接");
            async Task Failure(Guid? id, string expected)
            {
                var bad = new ProcessDefinition("错误").Add(Build(Station("错误工位", id)));
                var failed = await Task.Run(() => new ProcessRunner<MotionVisits>(bad).RunAsync(new()));
                Assert(failed.State == FlowExecutionState.Failed && failed.Error!.ToString().Contains(expected)
                    && failed.Error.ToString().Contains("错误工位"), "错误缺少工位或原因：" + failed.Error);
            }
            await Failure(null, "未配置运动控制"); await Failure(Guid.NewGuid(), "已删除或不存在");
            var source = ValidHardware(); await hardware.SaveAsync(source);
            await Failure(source.Id, "不是运动控制");
            serverA.StopAccepting(); serverA.Reply = (_, _) => Task.FromResult<string?>(null);
            using (var lease = await provider.AcquireAsync(context, StationDeviceKinds.MotionController))
            {
                try { await lease.MotionController.SendAndWaitAsync<int, int>(3); throw new Exception("服务器断开应失败"); }
                catch (TcpConnectionClosedException) { }
                await AwaitMotion(() => a.Runtime.Status == HardwareConnectionStatus.Failed);
                Assert(a.Runtime.IsInUse && !a.CanEdit, "通信失败时仍占用的设备被解锁");
            }
            await AwaitMotion(() => !a.Runtime.IsInUse);
            Assert(a.CanEdit && a.Runtime.Log.Any(line => line.Contains("重连")), "失败状态或重连日志未同步");
            await Failure(a.Id, "尚未连接");
            await hardware.DisconnectAsync(b.Id);
            using var restored = new HardwareService(path, new HardwareTestFactory()); await restored.InitializeAsync();
            Assert(restored.Devices.Single(d => d.Id == b.Id).Kind == HardwareKind.MotionController, "重启丢失运控类型或 ID");
            Assert(await hardware.DeleteAsync(a.Id), "失败连接残留导致无法删除");
        }, new Grid()));
    }

    private static void TestMotionHardwareView()
    {
        WithParameterFile(path => WithParameterFile(parameterPath =>
        {
            using var hardware = new HardwareService(path, new HardwareTestFactory());
            var context = new AppContext(parameterPath); context.InitParam.GetAwaiter().GetResult();
            var bootstrapper = new NavigationBootstrapper(context, hardware); bootstrapper.Run();
            var root = new ContentControl();
            RegionManager.SetRegionManager(root, bootstrapper.Manager); RegionManager.SetRegionName(root, RegionConstant.MainRegion);
            using var host = ThemeHost(root);
            Request(bootstrapper.Manager, RegionConstant.MainRegion, nameof(SystemSettingView)); Layout(root);
            var view = (HardwareView)ActiveView(bootstrapper.Manager, RegionConstant.SystemSetting);
            var page = (HardwareViewModel)view.DataContext;
            Complete(() => page.LoadedCommand.ExecuteAsync(null), root);
            var trace = PresentationTraceSources.DataBindingSource; var previous = trace.Switch.Level;
            using var errors = new BindingErrors(); trace.Switch.Level = SourceLevels.Warning; trace.Listeners.Add(errors);
            var theme = new ThemeService(parameterPath + ".theme");
            try
            {
                MotionSnapshot(root, "system-empty-dark", 1366, 768);
                var source = page.AddDevice(HardwareKind.SourceMeter, "左台源表");
                source.Draft.Model = "Keithley 2602B"; source.Draft.Lan.IpAddress = "192.168.0.1"; source.Draft.Lan.Port = "5002";
                var spectrum = page.AddDevice(HardwareKind.Spectrometer, "光谱分析仪"); spectrum.Draft.Model = "AQ6360";
                var motion = page.AddDevice(HardwareKind.MotionController, "运动控制服务器");
                Complete(async () =>
                {
                    Assert(await page.SaveDeviceAsync(source) && await page.SaveDeviceAsync(spectrum) && await page.SaveDeviceAsync(motion), "界面配置保存失败");
                }, root);
                Layout(root);
                Assert(((ListBox)view.FindName("ConnectionModes")).Items.Count == 1
                    && Descendants<TextBox>(view).Single(t => t.Name == "LanPort").Text == "5000", "运控通信表单不正确");
                foreach (var (width, height, scale) in new[] { (1920, 1080, 1d), (1366, 768, 1d), (1366, 768, 1.5d) })
                {
                    MotionSnapshot(root, $"system-motion-dark-{width}-{scale:0.0}", width, height, scale);
                    var footer = (Border)view.FindName("HardwareFooter");
                    var bounds = footer.TransformToAncestor(root).TransformBounds(new Rect(footer.RenderSize));
                    Assert(bounds.Bottom <= root.ActualHeight + 1 && bounds.Right <= root.ActualWidth + 1 && footer.ActualWidth > 280, "保存操作被裁切");
                }
                motion.Runtime.Status = HardwareConnectionStatus.Failed; motion.Runtime.Message = "无法连接运动控制服务器，请检查 IP 与端口。";
                MotionSnapshot(root, "system-motion-error", 1366, 768);
                motion.Runtime.Status = HardwareConnectionStatus.Connected; motion.Runtime.Message = "";
                MotionSnapshot(root, "system-motion-connected", 1366, 768);
                motion.Runtime.Status = HardwareConnectionStatus.Disconnected;
                Complete(() => theme.SetThemeAsync(ThemeMode.Light), root);
                MotionSnapshot(root, "system-motion-light", 1366, 768); AssertRenderedContrast(view, ThemeMode.Light);
                Complete(() => theme.SetThemeAsync(ThemeMode.Dark), root);
                var mapper = new MapperConfiguration(c => c.AddProfile<MappingProfile>(), NullLoggerFactory.Instance).CreateMapper();
                var original = new StationInfo { Description = "工位 01", SourceMeterId = source.Id, SpectrometerId = spectrum.Id, MotionControllerId = motion.Id };
                using (var editor = new StationInfoViewModel())
                {
                    editor.Initialize(mapper.Map<StationInfoBase>(original), hardware);
                    Assert(editor.MotionController!.Choices.Count == 2 && editor.MotionController.Selected.Id == motion.Id, "工位运控未按类型筛选或反显");
                    editor.MotionController.Selected = editor.MotionController.Choices.Single(c => c.Id is null); editor.CloseCommand.Execute(null);
                    Assert(original.MotionControllerId == motion.Id && editor.Result is null, "取消污染了工位运控选择");
                }
                var dialog = new StationInfoView();
                using (var dialogHost = ThemeHost(dialog))
                using (var editor = (StationInfoViewModel)dialog.DataContext)
                {
                    editor.Initialize(mapper.Map<StationInfoBase>(original), hardware); Layout(dialog);
                    MotionSnapshot(dialog, "station-motion-picker", 540, 700);
                    Assert(((ComboBox)dialog.FindName("StationMotionController")).SelectedItem == editor.MotionController!.Selected, "运控选择框未绑定");
                    editor.SureCommand.Execute(null); Assert(editor.Result!.MotionControllerId == motion.Id, "运控选择未返回");
                }
                var add = new HardwareInfoView();
                ((HardwareInfoViewModel)add.DataContext).Result = new() { Name = "运动控制服务器", Kind = HardwareKind.MotionController };
                using (var addHost = ThemeHost(add)) MotionSnapshot(add, "motion-add-dialog", 420, 380);
                Request(bootstrapper.Manager, RegionConstant.MainRegion, nameof(TestSettingView)); Layout(root);
                var settings = (TestSettingView)ActiveView(bootstrapper.Manager, RegionConstant.MainRegion);
                var stations = (TestSettingViewModel)settings.DataContext;
                Complete(() => stations.LoadedCommand.ExecuteAsync(null), root);
                var first = stations.AddStation(mapper.Map<StationInfoBase>(original));
                var second = stations.AddStation(new() { Description = "工位 02", Index = 1, MotionControllerId = motion.Id });
                stations.CurrentStation = first; Layout(root);
                Assert(stations.MotionController.Selected.Id == motion.Id && ((ContentControl)settings.FindName("StationMotionCard")).Visibility == Visibility.Visible, "工位摘要缺少运控");
                MotionSnapshot(root, "station-motion-summary", 1366, 768);
                Complete(stations.SaveParametersAsync, root);
                stations.UpdateStation(first, new() { Description = original.Description, SourceMeterId = source.Id, SpectrometerId = spectrum.Id });
                Assert(stations.HasStationChanges && first.Info!.MotionControllerId is null, "仅修改运控绑定未标记配置变更");
                stations.CurrentStation = first; Layout(root);
                Assert(((ContentControl)settings.FindName("StationMotionCard")).Visibility == Visibility.Collapsed, "未绑定运控仍显示占位");
                var restored = new AppContext(parameterPath); restored.InitParam.GetAwaiter().GetResult();
                Assert(restored.Condition!.StationConditions.All(s => s.Info!.MotionControllerId == motion.Id), "工位保存恢复丢失共享运控 ID");
                Assert(JsonConvert.DeserializeObject<StationInfo>("{\"Description\":\"旧工位\"}")!.MotionControllerId is null, "旧配置默认绑定了运控");
                stations.CurrentStation = second;
                Complete(async () => Assert(await hardware.DeleteAsync(motion.Id), "移除运控失败"), root);
                Assert(stations.MotionController.Selected.IsMissing && second.Info!.MotionControllerId == motion.Id, "设备删除未保留失效引用");
                Assert(errors.Messages.Count == 0, "运控页面绑定错误：" + string.Join("\n", errors.Messages.Take(8)));
            }
            finally
            {
                trace.Listeners.Remove(errors); trace.Switch.Level = previous;
                Complete(() => theme.SetThemeAsync(ThemeMode.Dark), root); File.Delete(parameterPath + ".theme");
            }
        }));
    }

    private static void MotionSnapshot(FrameworkElement view, string name, int width, int height, double scale = 1)
    {
        view.Width = width / scale; view.Height = height / scale;
        view.HorizontalAlignment = HorizontalAlignment.Left; view.VerticalAlignment = VerticalAlignment.Top;
        if (Window.GetWindow(view) is { } window)
        {
            window.SizeToContent = SizeToContent.WidthAndHeight;
            window.UpdateLayout();
        }
        view.Measure(new Size(view.Width, view.Height)); view.Arrange(new Rect(0, 0, view.Width, view.Height)); view.UpdateLayout();
        var frame = new System.Windows.Threading.DispatcherFrame();
        view.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
        System.Windows.Threading.Dispatcher.PushFrame(frame); view.UpdateLayout();
        var folder = Environment.GetEnvironmentVariable("BAR_HARDWARE_PREVIEW_DIR");
        if (string.IsNullOrEmpty(folder)) return;
        Directory.CreateDirectory(folder);
        var drawing = new DrawingVisual();
        using (var dc = drawing.RenderOpen())
            dc.DrawRectangle(new VisualBrush(view) { Stretch = Stretch.Fill }, null, new Rect(0, 0, view.ActualWidth, view.ActualHeight));
        var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32); bitmap.Render(drawing);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(Path.Combine(folder, name + ".png")); encoder.Save(output);
    }
    private sealed class MotionTestFactory : IMotionConnectionFactory
    {
        public ITcpCommunicationClient Create(HardwareInfo configuration) => new TcpCommunicationClient(configuration.Lan.IpAddress,
            int.Parse(configuration.Lan.Port), new() { DefaultTimeout = TimeSpan.FromMilliseconds(400), ReconnectDelay = TimeSpan.FromMilliseconds(15) });
    }
}

public sealed class MotionVisits
{
    public ConcurrentQueue<(Guid Id, IProcessContext Context)> Items { get; } = new();
}

[FlowAction("test.motion.visit", "运控测试", SupportsScript = true)]
public sealed class MotionVisitAction(IStationHardware hardware) : IFlowAction
{
    public string Name => "运控测试";
    public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        using var lease = await hardware.AcquireAsync(context, StationDeviceKinds.MotionController, cancellationToken);
        var value = await lease.MotionController.SendAndWaitAsync<int, int>(17, cancellationToken: cancellationToken);
        if (value != 17) throw new InvalidOperationException("模拟响应错误。");
        context.GetData<MotionVisits>().Items.Enqueue((context.GetStationSettings<IStationHardwareBindings>().MotionControllerId!.Value, context));
    }
}

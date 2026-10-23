using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using BarChip.Flow;
using BarChip.Flow.Actions;
using BarChip.Hardware;
using BarChip.Hardware.Abstractions;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using FlowEngine;
using Nodify;
using Prism.DryIoc;
using Prism.Ioc;
using Spectrometer.Interfaces;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static FlowNodeViewModel[] TrialGraph(FlowConfigurationViewModel page, params string[] actions)
    {
        var nodes = actions.Select((id, index) => page.AddAction(page.Services.Catalog.Find(id)!, new(640 - index * 210, 90))!).ToArray();
        var previous = page.Nodes.Single(n => n.Model.Kind == FlowNodeKind.Start);
        foreach (var node in nodes) { Assert(page.Connect(previous.Output, node.Input), "测试图连接失败"); previous = node; }
        Assert(page.Connect(previous.Output, page.Nodes.Single(n => n.Model.Kind == FlowNodeKind.End).Input), "测试结束连接失败");
        page.IsPropertiesOpen = false; page.IsLibraryOpen = false;
        return nodes;
    }
    private static async Task AwaitTrial(Func<bool> condition, int timeoutSeconds = 8)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (!condition() && DateTime.UtcNow < deadline) await Task.Delay(15);
        Assert(condition(), "等待试运行状态超时");
    }
    private static void TrialTask(FrameworkElement view, Func<Task> action)
        => PumpFlowTask(view.Dispatcher.InvokeAsync(action).Task.Unwrap(), view, 45);

    private static void TestFlowRunView()
    {
        FlowResources();
        var context = CreateContext();
        var calls = 0;
        var services = new FlowEditorServices(new ActionCatalog(typeof(DelayAction).Assembly),
            new CSharpScriptService(typeof(StationCondition).Assembly), type => { calls++; return (IFlowAction)Activator.CreateInstance(type)!; });
        var themePath = Path.Combine(Path.GetTempPath(), $"BarChip-trial-theme-{Guid.NewGuid():N}");
        var page = new FlowConfigurationViewModel(context, services, new ThemeService(themePath));
        var station = context.Condition!.StationConditions[0]; station.Info!.Description = "试运行工位";
        NavigatePage(page, station.Id);
        var nodes = TrialGraph(page, "builtin.delay", "builtin.log", "builtin.log");
        nodes[0].Parameters.Single().Value = "450";
        nodes[1].Name = nodes[2].Name = "同名步骤";
        nodes[1].Parameters.First().Value = "快照中的消息";
        nodes[2].Mode = FlowExecutionMode.Script;
        nodes[2].Script = "Context.GetData<BarChip.Flow.FlowDebugData>()[\"ok\"] = true; "
            + "Context.Log(\"脚本工位：\" + Context.GetStationSettings<BarChip.View.Conditions.StationCondition>().Info.Description); "
            + "Context.Log(\"公共工位数：\" + Context.GetCommonSettings<BarChip.View.Conditions.ProcessCondition>().StationConditions.Count);";
        var view = new FlowConfigurationView { DataContext = page };
        var window = new Window { Content = view, Width = 1100, Height = 750, Left = -32000, Top = -32000,
            WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
        try
        {
            window.Show(); PumpFlowTask(Task.Delay(250), view);
            var runButton = (Button)view.FindName("RunFlowButton");
            var stopButton = (Button)view.FindName("StopFlowButton");
            var panel = (Border)view.FindName("RunPanel");
            var editor = (NodifyEditor)view.FindName("Editor");
            var toolbar = (Border)view.FindName("CanvasToolbar");
            Rect Bounds(FrameworkElement item) => new(item.TranslatePoint(new Point(), view), item.RenderSize);
            var canvasBefore = Bounds(editor); var toolbarBefore = Bounds(toolbar);
            var viewportBefore = editor.ViewportLocation; var zoomBefore = editor.ViewportZoom;
            Assert(ReferenceEquals(runButton.Command, page.RunCommand) && runButton.ToolTip.ToString()!.Contains("真实设备"), "试运行按钮未绑定或未说明真实设备");
            TrialTask(view, async () =>
            {
                ((IInvokeProvider)new ButtonAutomationPeer(runButton)).Invoke();
                await AwaitTrial(() => nodes[0].RunState == FlowNodeRunState.Running);
                Assert(page.IsRunning && !runButton.IsEnabled && stopButton.IsEnabled, "重复启动或停止按钮状态错误");
                nodes[1].Parameters.First().Value = "运行中编辑的新消息";
                station.Info.Description = "新工位名称";
                await page.RunCommand.ExecutionTask!;
            });
            Layout(window);
            var expectedOrder = nodes.Select(n => n.Model.Id).Prepend(page.Nodes.Single(n => n.Model.Kind == FlowNodeKind.Start).Model.Id)
                .Append(page.Nodes.Single(n => n.Model.Kind == FlowNodeKind.End).Model.Id);
            Assert(page.RunSummary.Contains("完成") && page.RunSteps.Select(s => s.NodeId).SequenceEqual(expectedOrder)
                && page.RunSteps.All(s => s.State == FlowNodeRunState.Completed), "运行未按连线顺序完成或同名节点混淆");
            Assert(calls == 4 && page.RunLogs.Any(l => l.Message == "快照中的消息") && !page.RunLogs.Any(l => l.Message == "运行中编辑的新消息")
                && page.RunLogs.Any(l => l.Message == "脚本工位：试运行工位") && page.RunLogs.Any(l => l.Message == "公共工位数：2"), "快照、脚本互斥或运行上下文错误");
            Assert(panel.IsVisible && Bounds(editor).Width == canvasBefore.Width && Bounds(editor).Height < canvasBefore.Height
                && Bounds(panel).Top > Bounds(editor).Bottom && !Bounds(panel).IntersectsWith(Bounds(toolbar))
                && Bounds(editor).Contains(Bounds(toolbar)) && editor.ViewportLocation == viewportBefore && editor.ViewportZoom == zoomBefore,
                $"运行面板应独立停靠在画布下方且保留视角：画布 {canvasBefore} → {Bounds(editor)}，工具栏 {Bounds(toolbar)}，面板 {Bounds(panel)}");
            Assert(view.DropAction("builtin.log", panel.TranslatePoint(new Point(20, 20), editor)) is null, "运行面板落点误创建节点");
            var changes = 0; context.StationConfigurationChanged += (_, _) => changes++;
            page.CloseRunPanelCommand.Execute(null); Layout(window);
            Assert(!panel.IsVisible && Bounds(editor) == canvasBefore && Bounds(toolbar) == toolbarBefore
                && editor.ViewportLocation == viewportBefore && editor.ViewportZoom == zoomBefore, "收起运行面板未归还画布空间或改变了视角");
            TrialTask(view, async () => { page.IsRunPanelOpen = true; await page.RunAsync(); });
            Assert(changes == 0 && calls == 8 && page.RunLogs.Any(l => l.Message == "运行中编辑的新消息"), "试运行标记未保存或未创建新快照和实例");
            page.IsLibraryOpen = true; page.SelectedNode = nodes[1]; page.IsPropertiesOpen = true;
            PumpFlowTask(Task.Delay(300), view);
            Assert(!Bounds(panel).IntersectsWith(Bounds((FrameworkElement)view.FindName("LibraryPanel")))
                && !Bounds(panel).IntersectsWith(Bounds((FrameworkElement)view.FindName("PropertiesPanel"))), "运行面板遮挡了 Action 库或属性栏");
            SaveFlowPreview(view, "flow-trial-dark.png");
            TrialTask(view, () => page.Theme.SetThemeAsync(ThemeMode.Light));
            SaveFlowPreview(view, "flow-trial-light.png");
            TrialTask(view, () => page.Theme.SetThemeAsync(ThemeMode.Dark));
        }
        finally { window.Close(); if (File.Exists(themePath)) File.Delete(themePath); }
    }

    private static void TestFlowRunLifecycle()
    {
        FlowResources();
        var context = CreateContext(); var constructions = 0;
        var services = new FlowEditorServices(new ActionCatalog(typeof(DelayAction).Assembly), new CSharpScriptService(),
            type => { constructions++; return (IFlowAction)Activator.CreateInstance(type)!; });
        var page = new FlowConfigurationViewModel(context, services);
        var station = context.Condition!.StationConditions[0]; NavigatePage(page, station.Id);
        var nodes = TrialGraph(page, "builtin.log", "builtin.log");
        nodes[0].Mode = FlowExecutionMode.Script; nodes[0].Script = "missingSymbol();";
        var view = new FlowConfigurationView { DataContext = page };
        TrialTask(view, async () =>
        {
            await page.RunAsync();
            Assert(constructions == 0 && page.Issues.Any(i => i.NodeId == nodes[0].Model.Id), "编译错误没有定位或提前创建 Action");
            nodes[0].Script = "throw new InvalidOperationException(\"脚本故障\");";
            await page.RunAsync();
            Assert(page.RunSummary.Contains("脚本故障") && nodes[0].RunState == FlowNodeRunState.Failed
                && nodes[1].RunState == FlowNodeRunState.NotExecuted && page.RunLogs.Any(l => l.Detail?.Contains("脚本故障") == true), "异常状态或详细日志丢失");
            nodes[0].Script = "await Task.Delay(30000, CancellationToken);";
            async Task StartAndCancel(Action cancel)
            {
                var run = page.RunAsync();
                await AwaitTrial(() => nodes[0].RunState == FlowNodeRunState.Running);
                cancel();
                Assert(page.IsRunning && page.IsStopping && !page.RunCommand.CanExecute(null), "尚未退出便允许重新运行");
                await run;
                Assert(!page.IsRunning && page.RunSummary.Contains("停止"), "取消后没有退出");
            }
            await StartAndCancel(page.StopRun);
            Assert(nodes[0].RunState == FlowNodeRunState.Cancelled && nodes[1].RunState == FlowNodeRunState.NotExecuted, "停止节点状态错误");
            await StartAndCancel(() => NavigatePage(page, context.Condition.StationConditions[1].Id));
            Assert(page.Nodes.All(n => n.RunState == FlowNodeRunState.None) && page.Issues.Count == 0, "过期回调污染新工位");
            NavigatePage(page, station.Id); nodes = page.Nodes.Where(n => n.IsAction).ToArray();
            await StartAndCancel(() => view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent)));
            await StartAndCancel(() => view.DataContext = null);
            view.DataContext = page;
            await StartAndCancel(() => context.RemoveStation(station));
            Assert(!page.HasStation && page.Nodes.Count == 0 && !page.RunCommand.CanExecute(null), "删除工位未清理运行引用");
        });
    }

    private static void TestFlowRunHardware()
    {
        WithParameterFile(path =>
        {
            var registry = HardwareDriverRegistry.CreateBuiltIn();
            registry.RegisterSpectrometer("TrialSpectrum", (_, _) => new ValueTask<ISpectrometer>(new AccessTestSpectrometer()));
            using var hardware = new HardwareService(path, new HardwareTestFactory(), new HardwareRuntimeService(registry));
            var container = new DryIocContainerExtension();
            var dataFactory = new TrialDataFactory();
            container.RegisterInstance(hardware); container.RegisterInstance<IFlowRunDataFactory>(dataFactory);
            container.RegisterSingleton<IStationHardware, StationHardwareService>();
            FlowEditorServices.Register(container, typeof(LivScanAction).Assembly, typeof(DeviceVisitAction).Assembly);
            var services = container.Resolve<FlowEditorServices>();
            var context = CreateContext(); var station = context.Condition!.StationConditions[0];
            var source = ValidHardware("试运行源表"); var spectrum = ValidHardware("试运行光谱仪");
            spectrum.Kind = HardwareKind.Spectrometer; spectrum.Model = "TrialSpectrum";
            station.Info!.SourceMeterId = source.Id; station.Info.SpectrometerId = spectrum.Id;
            var page = new FlowConfigurationViewModel(context, services); NavigatePage(page, station.Id);
            var nodes = TrialGraph(page, "test.device.visit", "builtin.log");
            nodes[1].Mode = FlowExecutionMode.Script;
            nodes[1].Script = "using (var devices = await Hardware.AcquireAsync(Context, StationDeviceKinds.SourceMeter | StationDeviceKinds.Spectrometer, CancellationToken)) { "
                + "Context.Log(\"脚本设备通道：\" + devices.SourceMeter.Channels.Count); var osa = devices.Spectrometer; }";
            var root = new Grid();
            TrialTask(root, async () =>
            {
                await hardware.SaveAsync(source); await hardware.SaveAsync(spectrum);
                await page.RunAsync();
                Assert(page.RunSummary.Contains("尚未连接") && dataFactory.Created.Single().Items.Count == 0,
                    "设备未连接时没有明确报错或自动连接了设备");
                await hardware.ConnectAsync(source.Id); await hardware.ConnectAsync(spectrum.Id);
                await page.RunAsync();
                Assert(page.RunSummary.Contains("完成") && dataFactory.Created.Count == 2
                    && dataFactory.Created[1].Items.Single().SourceId == source.Id
                    && page.RunLogs.Any(l => l.Message.StartsWith("脚本设备通道：")), "容器工厂、工位设备或脚本未沿同一真实服务执行");
                await System.Windows.Threading.Dispatcher.Yield();
                Assert(!hardware.GetRuntime(source.Id).IsInUse && !hardware.GetRuntime(spectrum.Id).IsInUse, "试运行结束未释放设备使用权");
            });
        });
    }
    private static void TestFlowRunStopWait()
    {
        var context = CreateContext(); var gate = new TrialBlockingGate(); var factoryError = false;
        var services = new FlowEditorServices(new ActionCatalog(typeof(TrialBlockedAction).Assembly), new CSharpScriptService(),
            type => type == typeof(TrialBlockedAction)
                ? factoryError ? throw new InvalidOperationException("缺少构造依赖") : new TrialBlockedAction(gate)
                : (IFlowAction)Activator.CreateInstance(type)!);
        var page = new FlowConfigurationViewModel(context, services);
        NavigatePage(page, context.Condition!.StationConditions[0].Id);
        var node = TrialGraph(page, "test.trial.block").Single();
        var root = new Grid();
        TrialTask(root, async () =>
        {
            var run = page.RunAsync();
            await AwaitTrial(() => node.RunState == FlowNodeRunState.Running);
            page.StopRun(); await Task.Delay(150);
            Assert(page.IsRunning && page.IsStopping && !run.IsCompleted && !page.RunCommand.CanExecute(null),
                "不响应取消的 Action 仍在执行时错误地显示已结束");
            gate.Release.TrySetResult(true); await run;
            Assert(node.RunState == FlowNodeRunState.Cancelled && !page.IsRunning, "实际退出后未完成停止");
            gate.Fail = true;
            await page.RunAsync();
            Assert(node.RunState == FlowNodeRunState.Failed && page.RunSummary.Contains("原生 Action 故障"), "原生 Action 异常未定位到节点");
            factoryError = true;
            await page.RunAsync();
            Assert(page.Issues.Single().NodeId == node.Model.Id && page.RunLogs.Any(l => l.Message.Contains("缺少构造依赖")),
                "构造函数依赖解析失败未显示原因和节点");
        });
    }
    private sealed class TrialDataFactory : IFlowRunDataFactory
    {
        public List<DeviceVisits> Created { get; } = new();
        public object CreateData() { var data = new DeviceVisits(); Created.Add(data); return data; }
    }
}

public sealed class TrialBlockingGate
{
    public TaskCompletionSource<bool> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool Fail { get; set; }
}

[FlowAction("test.trial.block", "测试不可中断操作")]
public sealed class TrialBlockedAction(TrialBlockingGate gate) : IFlowAction
{
    public string Name => "测试不可中断操作";
    public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        await gate.Release.Task;
        if (gate.Fail) throw new InvalidOperationException("原生 Action 故障");
    }
}

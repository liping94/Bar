using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BarChip.Flow;
using BarChip.Common.Models;
using BarChip.Flow.Actions;
using BarChip.View.Conditions;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Nodify;
using FlowEngine;
using HandyControl.Tools.Extension;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static FlowEditorServices FlowServices()
    {
        var catalog = new ActionCatalog(typeof(DelayAction).Assembly);
        return new(catalog, new CSharpScriptService());
    }
    private static void FlowResources()
    {
        if (!Application.Current.Resources.MergedDictionaries.Any(d => d.Source?.OriginalString.Contains("DesignTimeResources") == true))
            Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary
            { Source = new Uri("/BarChip.View;component/Properties/DesignTimeResources.xaml", UriKind.Relative) });
    }
    private static void TestFlowPersistence()
    {
        WithParameterFile(path =>
        {
            var context = new AppContext(path) { Condition = CreateContext().Condition };
            var a = context.Condition!.StationConditions[0]; var b = context.Condition.StationConditions[1];
            Assert(a.FlowConfiguration is null, "旧工位应允许没有流程配置。");
            var page = new FlowConfigurationViewModel(context, FlowServices());
            var changes = 0;
            context.StationConfigurationChanged += (_, _) => changes++;
            NavigatePage(page, a.Id);
            var start = page.Nodes.Single(n => n.Model.Kind == FlowNodeKind.Start);
            var end = page.Nodes.Single(n => n.Model.Kind == FlowNodeKind.End);
            var log = page.AddAction(page.Services.Catalog.Find("builtin.log")!, new Point(220, 80))!;
            page.Connect(start.Output, log.Input); page.Connect(log.Output, end.Input);
            log.Parameters.Single(p => p.Descriptor.Key == "Message").Value = "第一工位";
            log.Mode = FlowExecutionMode.Script;
            log.Width = 260; log.Height = 120;
            Assert(page.ApplyScript(a.Id, log.Model.Id, "Context.Log((string)Parameters[\"Message\"]!);"), "脚本未写入当前节点。");
            page.ViewportLocation = new(-140, -90); page.Zoom = 0.7;
            NavigatePage(page, b.Id);
            Assert(page.Nodes.Count == 2 && page.Connections.Count == 0, "工位流程混用。");
            Assert(!page.ApplyScript(a.Id, log.Model.Id, "错误回调"), "过期脚本编辑回调修改了另一个工位。");
            page.AddAction(page.Services.Catalog.Find("builtin.delay")!, new Point(-80, 300));
            NavigatePage(page, a.Id);
            Assert(page.Nodes.Count == 3 && page.Connections.Count == 2 && page.ViewportLocation == new Point(-140, -90)
                   && page.Zoom == 0.7 && changes > 0, "工位切换未恢复流程或未通知未保存状态。");
            Assert(context.SaveAsync().GetAwaiter().GetResult(), "流程保存失败。");
            var restored = new AppContext(path); restored.InitParam.GetAwaiter().GetResult();
            var reopened = new FlowConfigurationViewModel(restored, FlowServices()); NavigatePage(reopened, a.Id);
            var savedLog = reopened.Nodes.Single(n => n.IsAction);
            Assert(savedLog.Mode == FlowExecutionMode.Script && savedLog.Script.Contains("Context.Log")
                && savedLog.Model.Parameters["Message"] == "第一工位" && savedLog.Location == new Point(220, 80)
                && savedLog.Width == 260 && savedLog.Height == 120, "流程参数、模式、脚本、尺寸或布局未恢复。");
            Assert(restored.Condition!.StationConditions[1].FlowConfiguration!.Connections.Count == 0, "未完成草稿应允许保存。");
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                savedLog.Name = "未保存名称";
                Assert(!restored.SaveAsync().GetAwaiter().GetResult() && savedLog.Name == "未保存名称", "保存失败不应丢弃编辑。");
            }
            savedLog.Model.ActionId = "missing.action";
            NavigatePage(reopened, a.Id);
            Assert(reopened.Nodes.Single(n => n.IsAction).IsMissing
                && reopened.Services.Validator.Validate(restored.Condition.StationConditions[0].FlowConfiguration!).Any(i => i.Message.Contains("missing.action")),
                "缺失 Action 未保留或未阻止执行。");
            context.RemoveStation(b);
            Assert(page.Station == a && page.Nodes.Count == 3, "删除其它工位清空了当前流程。");
            context.RemoveStation(a);
            Assert(page.Nodes.Count == 0 && page.SelectedNode is null && !page.HasStation, "删除工位未清理画布。");
        });
    }
    private static void TestFlowRuntimeSnapshot()
    {
        var context = CreateContext();
        var station = context.Condition!.StationConditions[0];
        station.Info!.Description = "运行工位";
        station.SpectralCondition!.ConditionItems.Add(new SingleConditionWithIth { Value = 12.5, IthEnable = true });
        var services = new FlowEditorServices(new ActionCatalog(typeof(DelayAction).Assembly),
            new CSharpScriptService(typeof(StationCondition).Assembly));
        var page = new FlowConfigurationViewModel(context, services);
        NavigatePage(page, station.Id);
        var log = page.AddAction(services.Catalog.Find("builtin.log")!, new Point(200, 120))!;
        log.Mode = FlowExecutionMode.Script;
        log.Script = "Context.GetData<System.Collections.Generic.List<BarChip.View.Conditions.StationCondition>>()"
            + ".Add(Context.GetStationSettings<BarChip.View.Conditions.StationCondition>());";
        page.Connect(page.Nodes.Single(n => n.Model.Kind == FlowNodeKind.Start).Output, log.Input);
        page.Connect(log.Output, page.Nodes.Single(n => n.Model.Kind == FlowNodeKind.End).Input);
        IFlowAction Factory(Type type) => type == typeof(StartAction) || type == typeof(EndAction)
            ? (IFlowAction)Activator.CreateInstance(type)! : throw new InvalidOperationException("脚本模式不应创建内置 Action。");
        var first = services.BuildStation(station, Factory);
        var second = services.BuildStation(station, Factory);
        station.Info.Description = "编辑中的工位";
        ((SingleConditionWithIth)station.SpectralCondition.ConditionItems[0]).Value = 99;
        log.Script = "throw new Exception();";

        StationCondition Execute(StationDefinition definition)
        {
            var runner = new ProcessRunner<List<StationCondition>>(new ProcessDefinition("快照验证").Add(definition));
            var result = runner.RunAsync(new List<StationCondition>()).GetAwaiter().GetResult();
            Assert(result.State == FlowExecutionState.Completed, $"工位快照脚本执行失败：{result.Error}");
            return result.Data.Single();
        }
        var capturedA = Execute(first);
        Assert(first.Name == "运行工位" && capturedA.Id == station.Id && capturedA.Info!.Description == "运行工位"
            && capturedA.SpectralCondition!.ConditionItems.Count == 1
            && capturedA.SpectralCondition.ConditionItems[0] is SingleConditionWithIth { Value: 12.5, IthEnable: true },
            "工位快照没有保留派生参数或受后续界面编辑影响。");
        capturedA.Info!.Description = "仅修改第一次执行";
        ((SingleConditionWithIth)capturedA.SpectralCondition!.ConditionItems[0]).Value = 1;
        var capturedB = Execute(second);
        Assert(!ReferenceEquals(capturedA, capturedB) && !ReferenceEquals(capturedB, station)
            && !ReferenceEquals(capturedA.FlowConfiguration, capturedB.FlowConfiguration)
            && capturedB.Info!.Description == "运行工位"
            && capturedB.SpectralCondition!.ConditionItems[0] is SingleConditionWithIth { Value: 12.5 },
            "多次执行共享了可变工位参数。");
    }
    private static void TestFlowView()
    {
        FlowResources();
        using var listener = new BindingErrors();
        var trace = PresentationTraceSources.DataBindingSource;
        var oldLevel = trace.Switch.Level; trace.Switch.Level = SourceLevels.Warning; trace.Listeners.Add(listener);
        try
        {
            var context = CreateContext();
            var page = new FlowConfigurationViewModel(context, FlowServices());
            NavigatePage(page, context.Condition!.StationConditions[0].Id);
            var view = new FlowConfigurationView { DataContext = page };
            using var host = new HwndSource(new HwndSourceParameters("FlowViewTests")
            { Width = 1400, Height = 800, PositionX = -32000, PositionY = -32000, WindowStyle = unchecked((int)0x80000000) });
            host.RootVisual = view; Layout(view);
            var editor = (NodifyEditor)view.FindName("Editor");
            Assert(Descendants<Connector>(view).Count() == 4, "开始和结束节点未生成端口控件。");
            var search = (TextBox)view.FindName("ActionSearch");
            search.SetCurrentValue(TextBox.TextProperty, "写日志"); Layout(view);
            Assert(page.Actions.Count == 1, "Action 搜索未绑定。");
            var library = Descendants<Button>(view).Single(b => b.CommandParameter is FlowActionLibraryItem);
            library.Command.Execute(library.CommandParameter);
            Assert(page.SelectedAction?.Display.Contains("Context.Log") == true, "点击 Action 未显示用法。");
            Assert(library.ActualWidth > 100, "Action 按钮被公共图标按钮的固定宽度裁切。");
            library.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent });
            Assert(view.TakeLibraryDrag(library, new Point(100000, 100000)) is not null
                && view.TakeLibraryDrag(library, new Point(100001, 100001)) is null && !library.IsMouseCaptured,
                "库拖放结束后仍可重复触发复制或保留鼠标捕获。");
            editor.ViewportLocation = new(-100, -50); editor.ViewportZoom = 0.75;
            var log = view.DropAction("builtin.log", new Point(240, 150))!;
            Assert(log.Location == new Point(220, 150), "拖放未按画布平移与缩放转换坐标。");
            Layout(view);
            var container = (ItemContainer)editor.ItemContainerGenerator.ContainerFromItem(log);
            editor.BeginDragging(new[] { container });
            Assert(editor.Cursor == Cursors.SizeAll, "移动节点时未显示移动光标。");
            editor.UpdateDragging(new Vector(40, 20)); editor.EndDragging(); Layout(view);
            Assert(log.Location == new Point(260, 170) && page.Nodes.Count == 3, "拖动画布节点应移动原节点，不能复制。");
            editor.SetCurrentValue(Selector.SelectedItemProperty, log); Layout(view);
            Assert(Descendants<Thumb>(container).All(t => t.IsVisible), "选中节点未显示调整大小热点。");
            var resize = Descendants<Thumb>(container).Single(t => Equals(t.Tag, "SE"));
            resize.RaiseEvent(new DragDeltaEventArgs(48, 24) { RoutedEvent = Thumb.DragDeltaEvent }); Layout(view);
            Assert(log.Width == 240 && log.Height == 100 && resize.Cursor == Cursors.SizeNWSE, "调整节点尺寸或光标失败。");
            var panel = (FrameworkElement)view.FindName("PropertiesPanel");
            var toolbar = (Border)view.FindName("CanvasToolbar");
            Rect ToolbarBounds() => new(toolbar.TranslatePoint(new Point(), editor), toolbar.RenderSize);
            var toolbarBounds = ToolbarBounds();
            var expandedWidth = editor.ActualWidth;
            var expandedHeight = editor.ActualHeight;
            var viewport = editor.ViewportLocation; var zoom = editor.ViewportZoom;
            page.ClosePropertiesCommand.Execute(null); PumpFlowTask(Task.Delay(260), view);
            Assert(!panel.IsHitTestVisible && ((TranslateTransform)panel.RenderTransform).X >= panel.ActualWidth
                && editor.ActualWidth == expandedWidth && editor.ActualHeight == expandedHeight
                && editor.ViewportLocation == viewport && editor.ViewportZoom == zoom,
                "抽屉收起应滑出且不改变画布尺寸或视角。");
            Assert(ToolbarBounds() == toolbarBounds, "抽屉收起时改变了底部操作栏的位置或尺寸。");
            SaveFlowPreview(view, "flow-drawer-closed.png");
            page.TogglePropertiesCommand.Execute(null); PumpFlowTask(Task.Delay(300), view);
            Assert(panel.IsHitTestVisible && Math.Abs(((TranslateTransform)panel.RenderTransform).X) < 0.1
                && editor.ActualWidth == expandedWidth && editor.ActualHeight == expandedHeight
                && editor.ViewportLocation == viewport && editor.ViewportZoom == zoom,
                "抽屉展开应覆盖画布，不能压缩画布。");
            Assert(ToolbarBounds() == toolbarBounds, "抽屉展开时挤压或移动了底部操作栏。");
            Assert(toolbar.TranslatePoint(new Point(), editor).Y > editor.ActualHeight / 2, "工具栏没有悬浮在画布底部。");
            var panelBounds = new Rect(panel.TranslatePoint(new Point(), editor), panel.RenderSize);
            Assert(!toolbarBounds.IntersectsWith(panelBounds), "抽屉遮挡了底部工具栏。");
            Assert(Math.Abs(toolbarBounds.Left + toolbarBounds.Width / 2 - editor.ActualWidth / 2) < 1,
                "底部操作栏未保持在画布正中。");
            SaveFlowPreview(view, "flow-drawer-open.png");
            var name = Descendants<TextBox>(view).Single(t => ReferenceEquals(t.DataContext, log)
                && BindingOperations.GetBinding(t, TextBox.TextProperty)?.Path.Path == "Name");
            name.SetCurrentValue(TextBox.TextProperty, "记录测量结果");
            Assert(log.Name == "记录测量结果", "属性栏名称未写回。");
            name.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, host, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Assert(!page.IsPropertiesOpen && page.SelectedNode == log, "在属性编辑框中按 Esc 应收起抽屉并保留节点选择。");
            page.TogglePropertiesCommand.Execute(null); PumpFlowTask(Task.Delay(300), view);
            var parameter = log.Parameters.Single(p => p.Descriptor.Key == "Message");
            var input = Descendants<TextBox>(view).Single(t => ReferenceEquals(t.DataContext, parameter)
                && BindingOperations.GetBinding(t, TextBox.TextProperty)?.Path.Path == "Value");
            input.SetCurrentValue(TextBox.TextProperty, "界面编辑消息");
            Assert(log.Model.Parameters["Message"] == "界面编辑消息", "参数编辑未写回。");
            var start = page.Nodes.Single(n => n.Model.Kind == FlowNodeKind.Start);
            var end = page.Nodes.Single(n => n.Model.Kind == FlowNodeKind.End);
            editor.ConnectionCompletedCommand.Execute(((object)start.Output, (object)log.Input));
            editor.ConnectionCompletedCommand.Execute(((object)log.Output, (object)end.Input)); Layout(view);
            Assert(page.Connections.Count == 2 && Descendants<Connection>(editor).Count() == 2, "实际连接命令或连线模板无效。");
            var otherContainer = (ItemContainer)editor.ItemContainerGenerator.ContainerFromItem(start);
            Assert(Descendants<Thumb>(otherContainer).All(t => !t.IsVisible)
                && Descendants<Connector>(otherContainer).All(c => c.Opacity == 0), "未选中节点仍显示热点。");
            editor.BeginPanning(new Point());
            Assert(editor.Cursor == Cursors.ScrollAll, "平移时未显示平移光标。");
            editor.EndPanning();
            var center = new Point(150, 120);
            var before = new Point(editor.ViewportLocation.X + center.X / editor.ViewportZoom,
                editor.ViewportLocation.Y + center.Y / editor.ViewportZoom);
            editor.ZoomAtPosition(1.2, before); Layout(view);
            Assert(double.IsFinite(editor.ViewportZoom) && editor.ViewportZoom > 0, "画布缩放无效。");
            editor.FitToScreen(); Layout(view);
            PumpFlowTask(view.Dispatcher.InvokeAsync(page.ValidateAsync).Task.Unwrap(), view);
            Assert(page.Issues.Count == 0, "完整流程校验未通过。");
            SaveFlowPreview(view, "flow-editor.png");
            var connection = Descendants<Connection>(editor).First();
            Assert(BaseConnection.GetIsSelectable(connection), "连线未开启真实的鼠标选择。");
            connection.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
            connection.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent }); Layout(view);
            Assert(page.SelectedConnection is not null && BaseConnection.GetIsSelected(connection) && connection.StrokeThickness == 4
                && !panel.IsHitTestVisible, "点击连线未选中、高亮或收起节点属性。");
            page.DeleteCommand.Execute(null); Layout(view);
            Assert(page.Connections.Count == 1, "选中连线后未能删除。");
            page.SelectedConnection = null; page.SelectedNode = log;
            page.DeleteCommand.Execute(null); Layout(view);
            Assert(page.Nodes.Count == 2 && page.Connections.Count == 0, "删除节点未清理连线。");
            page.SelectedNode = start; Layout(view);
            editor.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent }); Layout(view);
            Assert(page.SelectedNode is null && !panel.IsHitTestVisible, "点击画布空白处未取消选择并收起属性栏。");
            Assert(listener.Messages.Count == 0, string.Join(Environment.NewLine, listener.Messages));
        }
        finally { trace.Listeners.Remove(listener); trace.Switch.Level = oldLevel; }
    }
    private static void TestFlowReconnect()
    {
        FlowResources();
        WithParameterFile(path =>
        {
            var context = new AppContext(path) { Condition = CreateContext().Condition };
            var station = context.Condition!.StationConditions[0];
            var page = new FlowConfigurationViewModel(context, FlowServices()); NavigatePage(page, station.Id);
            page.IsLibraryOpen = false;
            var view = new FlowConfigurationView { DataContext = page };
            using var host = new HwndSource(new HwndSourceParameters("FlowReconnectTests")
            { Width = 1000, Height = 700, PositionX = -32000, PositionY = -32000, WindowStyle = unchecked((int)0x80000000) });
            host.RootVisual = view; Layout(view);
            var editor = (NodifyEditor)view.FindName("Editor");
            var start = page.Nodes.Single(n => n.Model.Kind == FlowNodeKind.Start); start.Location = new(20, 100);
            var end = page.Nodes.Single(n => n.Model.Kind == FlowNodeKind.End); end.Location = new(800, 100);
            FlowNodeViewModel Add(double x, double y) => page.AddAction(page.Services.Catalog.Find("builtin.log")!, new Point(x, y))!;
            var a = Add(280, 100); var b = Add(540, 100); var c = Add(280, 320); var d = Add(540, 320);
            a.Name = "步骤 A"; b.Name = "步骤 B"; c.Name = "步骤 C"; d.Name = "步骤 D";
            page.Connect(start.Output, a.Input); page.Connect(a.Output, b.Input); page.Connect(b.Output, end.Input);
            var edge = page.Connections[1]; page.SelectedConnection = edge;
            editor.ViewportLocation = new(-40, -30); editor.ViewportZoom = 0.65;
            PumpFlowTask(Task.Delay(260), view);
            var sourceHandle = (Thumb)view.FindName("ConnectionSourceHandle");
            var targetHandle = (Thumb)view.FindName("ConnectionTargetHandle");
            Assert(sourceHandle.IsVisible && targetHandle.IsVisible && Canvas.GetLeft(sourceHandle) == edge.SourceAnchor.X
                && Canvas.GetTop(targetHandle) == edge.TargetAnchor.Y, "选中连线应显示跟随两端位置的热点。");
            Point Screen(FlowPortViewModel port) => new((port.Anchor.X - editor.ViewportLocation.X) * editor.ViewportZoom,
                (port.Anchor.Y - editor.ViewportLocation.Y) * editor.ViewportZoom);
            void Start(Thumb thumb) => thumb.RaiseEvent(new DragStartedEventArgs(0, 0) { RoutedEvent = Thumb.DragStartedEvent });
            var changes = 0; context.StationConfigurationChanged += (_, _) => changes++;
            Start(targetHandle);
            targetHandle.RaiseEvent(new DragDeltaEventArgs(0, 80) { RoutedEvent = Thumb.DragDeltaEvent }); Layout(view);
            Assert(view.IsConnecting && edge.TargetAnchor != b.Input.Anchor && edge.Model.TargetId == b.Model.Id && changes == 0,
                "拖动预览不应提前改变原连接或未保存状态。");
            Assert(view.CompleteConnectionDrag(Screen(c.Input)), "缩放平移后拖动终点未接到新节点。"); Layout(view);
            Assert(edge.Target == c.Input && edge.Model.TargetId == c.Model.Id && !b.Input.IsConnected && c.Input.IsConnected
                && page.Connections.Count == 3 && page.SelectedConnection == edge && changes > 0, "终点改接没有原位更新模型、端口及未保存状态。");
            Start(sourceHandle);
            Assert(view.CompleteConnectionDrag(Screen(d.Output)), $"起点改接失败：{page.Status}，端口 {d.Output.Anchor}，视口 {editor.ViewportLocation}，缩放 {editor.ViewportZoom}"); Layout(view);
            Assert(edge.Source == d.Output && !a.Output.IsConnected && d.Output.IsConnected, "起点改接后端口状态错误。");
            var previousSourceAnchor = edge.SourceAnchor; var previousTargetAnchor = edge.TargetAnchor;
            d.Location = new Point(540, 280); d.Width = 220; c.Location = new Point(280, 430); Layout(view);
            Assert(edge.SourceAnchor == d.Output.Anchor && edge.TargetAnchor == c.Input.Anchor
                && edge.SourceAnchor != previousSourceAnchor && edge.TargetAnchor != previousTargetAnchor
                && Canvas.GetLeft(sourceHandle) == edge.SourceAnchor.X && Canvas.GetTop(targetHandle) == edge.TargetAnchor.Y,
                "改接后移动或缩放节点未同步连线与两端热点。");
            var persistedSource = edge.Model.SourceId; var persistedTarget = edge.Model.TargetId;
            Assert(!page.Reconnect(edge, true, c.Output) && !page.Reconnect(edge, true, b.Output)
                && !page.Reconnect(edge, false, start.Input) && !page.Reconnect(edge, true, end.Input),
                "改接允许自连、占用端口、边界反向或输入输出错误。");
            page.RemoveConnection(page.Connections.Single(e => e.Source == start.Output));
            page.Connect(a.Output, d.Input);
            Assert(!page.Reconnect(edge, false, a.Input) && page.Status.Contains("循环"), "改接未检查排除原连线后的环。");
            Assert(edge.Model.SourceId == persistedSource && edge.Model.TargetId == persistedTarget, "改接失败丢失原连接。");
            Start(targetHandle);
            Assert(!view.CompleteConnectionDrag(new Point(-10, -10)) && edge.TargetAnchor == c.Input.Anchor, "落在空白处没有恢复原连接。");
            Start(sourceHandle);
            sourceHandle.RaiseEvent(new DragDeltaEventArgs(20, 40) { RoutedEvent = Thumb.DragDeltaEvent });
            view.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, host, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Assert(!view.IsConnecting && edge.SourceAnchor == d.Output.Anchor, "Esc 未取消改接预览。");
            SaveFlowPreview(view, "flow-connection-handles.png");
            Start(targetHandle);
            NavigatePage(page, context.Condition.StationConditions[1].Id); Layout(view);
            Assert(!view.IsConnecting && !view.CompleteConnectionDrag(new Point(200, 200)) && page.Connections.Count == 0,
                "切换工位后旧改接事件仍影响当前工位。");
            NavigatePage(page, station.Id);
            Assert(context.SaveAsync().GetAwaiter().GetResult(), "改接流程保存失败。");
            var restored = new AppContext(path); restored.InitParam.GetAwaiter().GetResult();
            Assert(restored.Condition!.StationConditions[0].FlowConfiguration!.Connections.Any(e => e.SourceId == persistedSource && e.TargetId == persistedTarget),
                "保存重启后改接结果未恢复。");
        });
    }
    private static void PumpFlowTask(Task task, FrameworkElement view, int seconds = 30)
    {
        view = Window.GetWindow(view) ?? view;
        var timer = Stopwatch.StartNew();
        while (!task.IsCompleted && timer.Elapsed < TimeSpan.FromSeconds(seconds))
        { Layout(view); Thread.Sleep(10); }
        Assert(task.IsCompleted, "流程异步操作超时。");
        task.GetAwaiter().GetResult();
    }
    private static void SaveFlowPreview(FrameworkElement view, string name)
    {
        var directory = Environment.GetEnvironmentVariable("BAR_FLOW_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(directory)) return;
        Directory.CreateDirectory(directory);
        var bitmap = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(view);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(Path.Combine(directory, name)); encoder.Save(output);
    }
    private static void TestFlowMonaco()
    {
        FlowResources();
        // 独立 WebView 用户目录，不使用正式程序的浏览器配置。
        var profile = Path.Combine(Path.GetTempPath(), $"BarChip-flow-webview-{Guid.NewGuid():N}");
        var theme = new ThemeService(Path.Combine(profile, "Theme"));
        var scripts = new CSharpScriptService();
        using var window = new FlowScriptEditorView(scripts, theme, "Context.Log(\"初始脚本\");", "测试用法", userDataFolder: profile);
        var hostWindow = new Window { Width = 1200, Height = 900, Content = new HandyControl.Controls.DialogContainer { Child = new Grid() },
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, ShowInTaskbar = false };
        var token = $"flow-script-test-{Guid.NewGuid():N}";
        HandyControl.Controls.Dialog.SetToken(hostWindow, token);
        HandyControl.Controls.Dialog? dialog = null;
        try
        {
            hostWindow.Show();
            dialog = HandyControl.Controls.Dialog.Show(window, token);
            var result = dialog.GetResultAsync<string?>();
            PumpFlowTask(window.EditorReady, window, 45);
            Assert(window.EditorReady.Result, "Monaco 离线初始化失败。");
            Assert(window.IsLoaded && window.Parent is not Window && Window.GetWindow(window) == hostWindow,
                "脚本编辑器应显示在 HandyControl Dialog 内。");
            var oldWidth = window.ActualWidth;
            ((Thumb)window.FindName("ResizeGrip")).RaiseEvent(new DragDeltaEventArgs(-120, -60) { RoutedEvent = Thumb.DragDeltaEvent }); Layout(hostWindow);
            Assert(window.ActualWidth < oldWidth, "脚本 Dialog 无法调整大小。");
            var browser = (Microsoft.Web.WebView2.Wpf.WebView2)window.FindName("Browser");
            var rendered = browser.ExecuteScriptAsync("!!document.querySelector('.monaco-editor')");
            PumpFlowTask(rendered, window);
            Assert(rendered.Result == "true", "未创建真实 Monaco 编辑器。");
            browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "initialize", text = "Context.Log(\"编辑结果\");", dark = true }));
            PumpFlowTask(window.Dispatcher.InvokeAsync(window.CaptureAsync).Task.Unwrap(), window);
            Assert(window.SourceText == "Context.Log(\"编辑结果\");", "应用未读取 Monaco 最新内容。");
            var valid = window.Dispatcher.InvokeAsync(window.CheckAsync).Task.Unwrap(); PumpFlowTask(valid, window);
            Assert(!valid.Result.Any(d => d.IsError), "有效 C# 脚本检查失败。");
            PumpFlowTask(browser.ExecuteScriptAsync("window.testCspViolations = []; document.addEventListener('securitypolicyviolation', e => window.testCspViolations.push(e.violatedDirective));"), window);
            browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "initialize", text = "missingSymbol();", dark = true }));
            var invalid = window.Dispatcher.InvokeAsync(window.CheckAsync).Task.Unwrap(); PumpFlowTask(invalid, window);
            Assert(invalid.Result.Any(d => d.IsError && d.StartLine == 1), "编译错误未传回编辑器。");
            Assert(window.SourceText == "Context.Log(\"编辑结果\");", "未应用的草稿覆盖了已捕获内容。");
            PumpFlowTask(window.Dispatcher.InvokeAsync(() => theme.SetThemeAsync(ThemeMode.Light)).Task.Unwrap(), window);
            var light = browser.ExecuteScriptAsync("document.querySelector('.monaco-editor').classList.contains('vs')");
            PumpFlowTask(light, window);
            Assert(light.Result == "true", "Monaco 未随应用切换浅色主题。");
            var markers = browser.ExecuteScriptAsync("document.querySelectorAll('.squiggly-error').length");
            PumpFlowTask(markers, window);
            Assert(int.Parse(markers.Result) > 0, "编译错误未在 Monaco 文本处标记。");
            var csp = browser.ExecuteScriptAsync("window.testCspViolations");
            PumpFlowTask(csp, window);
            Assert(csp.Result == "[]", $"编辑器资源被内容安全策略阻止：{csp.Result}");
            PumpFlowTask(window.Dispatcher.InvokeAsync(() => theme.SetThemeAsync(ThemeMode.Dark)).Task.Unwrap(), window);
            var preview = Environment.GetEnvironmentVariable("BAR_FLOW_PREVIEW_DIR");
            if (!string.IsNullOrEmpty(preview))
            {
                Directory.CreateDirectory(preview);
                using var file = File.Create(Path.Combine(preview, "flow-script.png"));
                PumpFlowTask(browser.CoreWebView2.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, file), window);
                SaveFlowPreview(window, "flow-script-dialog.png");
            }
            window.DialogModel.CancelCommand.Execute(null); PumpFlowTask(result, hostWindow);
            Assert(result.Result is null, "取消 Dialog 不应提交草稿。");

            using var applyView = new FlowScriptEditorView(scripts, theme, "初始", "应用测试", userDataFolder: profile);
            dialog = HandyControl.Controls.Dialog.Show(applyView, token);
            var applied = dialog.GetResultAsync<string?>();
            PumpFlowTask(applyView.EditorReady, hostWindow, 45);
            var applyBrowser = (Microsoft.Web.WebView2.Wpf.WebView2)applyView.FindName("Browser");
            applyBrowser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "initialize", text = "Context.Log(\"已应用\");", dark = true }));
            PumpFlowTask(applyView.Dispatcher.InvokeAsync(() => ((Button)applyView.FindName("ApplyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent))).Task, hostWindow);
            PumpFlowTask(applied, hostWindow);
            Assert(applied.Result == "Context.Log(\"已应用\");", "实际 Dialog 应用按钮未返回编辑内容。");
        }
        finally { dialog?.Close(); HandyControl.Controls.Dialog.SetToken(hostWindow, null); hostWindow.Close(); }
        // WebView2 子进程异步退出，目录交由临时文件清理，避免强杀共享浏览器进程。
    }
}

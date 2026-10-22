using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using BarChip.Flow;
using BarChip.Flow.Actions;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Nodify;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestFlowTools()
    {
        FlowResources();
        var context = CreateContext();
        var page = new FlowConfigurationViewModel(context, FlowServices());
        NavigatePage(page, context.Condition!.StationConditions[0].Id);
        var view = new FlowConfigurationView { DataContext = page };
        var window = new Window { Content = view, Width = 1000, Height = 700, Left = -32000, Top = -32000,
            WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
        try
        {
            window.Show(); Layout(view);
            var editor = (NodifyEditor)view.FindName("Editor");
            var toolbar = (Border)view.FindName("CanvasToolbar");
            var library = (FrameworkElement)view.FindName("LibraryPanel");
            var properties = (FrameworkElement)view.FindName("PropertiesPanel");
            var panSurface = (Border)view.FindName("PanSurface");
            var panButton = (ToggleButton)view.FindName("PanToolButton");
            void TogglePanButton() => ((IToggleProvider)new ToggleButtonAutomationPeer(panButton)).Toggle();
            var log = page.AddAction(page.Services.Catalog.Find("builtin.log")!, new Point(350, 150))!;
            page.Connect(page.Nodes[0].Output, log.Input);
            page.Connect(log.Output, page.Nodes[1].Input);
            PumpFlowTask(Task.Delay(300), view);
            Rect Bounds(FrameworkElement element) => new(element.TranslatePoint(new Point(), view), element.RenderSize);
            var editorBounds = Bounds(editor); var barBounds = Bounds(toolbar);
            var viewpoint = editor.ViewportLocation; var zoom = editor.ViewportZoom;
            var changes = 0; context.StationConfigurationChanged += (_, _) => changes++;
            Assert(editor.ActualWidth > view.ActualWidth - 5, "Action 库仍占用画布布局列。");
            foreach (var state in new[] { (true, true), (false, true), (true, false), (false, false), (true, true) })
            {
                page.IsLibraryOpen = state.Item1; page.IsPropertiesOpen = state.Item2;
                PumpFlowTask(Task.Delay(300), view);
                Assert(Bounds(editor) == editorBounds && Bounds(toolbar) == barBounds
                    && editor.ViewportLocation == viewpoint && editor.ViewportZoom == zoom && changes == 0,
                    "浮层开关改变画布／工具栏几何、视角或标记未保存。");
                Assert(library.IsHitTestVisible == state.Item1 && properties.IsHitTestVisible == state.Item2, "浮层开关未独立控制命中。");
                if (state.Item1) Assert(!Bounds(library).IntersectsWith(barBounds), "库浮层遮住工具栏。");
                if (state.Item2) Assert(!Bounds(properties).IntersectsWith(barBounds), "属性浮层遮住工具栏。");
                SaveFlowPreview(view, $"flow-overlays-{state.Item1}-{state.Item2}.png");
            }
            foreach (var button in Descendants<ButtonBase>(toolbar))
                Assert(button.ToolTip is string && !string.IsNullOrWhiteSpace(AutomationProperties.GetName(button)), "图标工具缺少功能提示或无障碍名称。");
            Assert(view.DropAction("builtin.log", new Point(30, 120)) is null
                && view.DropAction("builtin.log", new Point(editor.ActualWidth - 30, 120)) is null
                && view.DropAction("builtin.log", toolbar.TranslatePoint(new Point(20, 20), editor)) is null,
                "落在浮层或工具栏上创建了节点。");
            page.IsLibraryOpen = false; page.IsPropertiesOpen = false; PumpFlowTask(Task.Delay(250), view);
            Assert(view.BeginConnectionDrag(page.Connections[0], false), "无法开始改接测试。");
            TogglePanButton(); Layout(view);
            Assert(page.IsPanTool && page.SelectedNode is null && page.SelectedConnection is null && !page.IsPropertiesOpen
                && !view.IsConnecting && panSurface.IsVisible && !page.DeleteCommand.CanExecute(null), "手形模式未清理选择、连线预览或编辑命令。");
            Assert(view.DropAction("builtin.log", new Point(350, 300)) is null && !view.BeginConnectionDrag(page.Connections[0], false), "手形模式允许编辑画布。");
            Assert(changes == 0, "切换手形模式修改了流程数据。");
            editor.ViewportZoom = 0.7; Layout(view);
            Point Screen(Point p) => new((p.X - editor.ViewportLocation.X) * editor.ViewportZoom, (p.Y - editor.ViewportLocation.Y) * editor.ViewportZoom);
            var originalNodes = page.Nodes.Select(n => (n.Location, n.Width, n.Height)).ToArray();
            var originalEdges = page.Connections.Select(e => (e.Model.SourceId, e.Model.TargetId)).ToArray();
            // 命中真实的遮罩，包括节点、端口、连线和空白坐标；遮罩阻断底层选择事件。
            foreach (var point in new[] { Screen(log.Location + new Vector(70, 30)), Screen(log.Input.Anchor),
                         Screen((Point)(((Vector)page.Connections[1].SourceAnchor + (Vector)page.Connections[1].TargetAnchor) / 2)), new Point(600, 420) })
            {
                Assert(ReferenceEquals(view.InputHitTest(editor.TranslatePoint(point, view)), panSurface), "手形模式命中了底层节点或连线。");
                var before = editor.ViewportLocation;
                Assert(view.BeginHandPan(point) && panSurface.IsMouseCaptured, "左键平移未捕获鼠标。");
                view.MoveHandPan(point + new Vector(28, 14));
                view.EndHandPan(); Layout(view);
                Assert((editor.ViewportLocation - (before - new Vector(40, 20))).Length < 0.01
                    && !editor.IsPanning && !panSurface.IsMouseCaptured, $"平移距离未按缩放换算或未结束捕获：{before} → {editor.ViewportLocation}，平移 {editor.IsPanning}，捕获 {panSurface.IsMouseCaptured}");
            }
            Assert(originalNodes.SequenceEqual(page.Nodes.Select(n => (n.Location, n.Width, n.Height)))
                && originalEdges.SequenceEqual(page.Connections.Select(e => (e.Model.SourceId, e.Model.TargetId)))
                && page.SelectedNode is null, "手形平移修改了节点或连接。");
            var center = new Point(400, 250);
            var beforeWorld = new Point(editor.ViewportLocation.X + center.X / editor.ViewportZoom, editor.ViewportLocation.Y + center.Y / editor.ViewportZoom);
            view.ZoomHandTool(center, 120); Layout(view);
            var afterWorld = new Point(editor.ViewportLocation.X + center.X / editor.ViewportZoom, editor.ViewportLocation.Y + center.Y / editor.ViewportZoom);
            Assert((afterWorld - beforeWorld).Length < 0.01, "手形模式滚轮未围绕鼠标缩放。");
            Assert(view.BeginHandPan(center), "无法开始 Escape 测试。");
            view.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(view), 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Assert(page.IsPanTool && !editor.IsPanning && !panSurface.IsMouseCaptured, "Esc 应结束拖动并保留手形模式。");
            view.BeginHandPan(center); Mouse.Capture(null); Layout(view);
            Assert(!editor.IsPanning, "丢失鼠标捕获后仍在平移。");
            view.BeginHandPan(center); NavigatePage(page, context.Condition.StationConditions[1].Id); Layout(view);
            Assert(!editor.IsPanning && !panSurface.IsMouseCaptured && page.Connections.Count == 0, "工位切换遗留平移状态。");
            TogglePanButton(); Layout(view);
            Assert(page.IsSelectTool && !panSurface.IsVisible, "再次点击手形未恢复指针。");
            var added = view.DropAction("builtin.log", new Point(300, 240)); Layout(view);
            Assert(added is not null && page.SelectedNode == added && page.IsPropertiesOpen, "指针模式未恢复创建和选择。");
            page.TogglePanCommand.Execute(null);
            var pointerPeer = (IInvokeProvider)new ButtonAutomationPeer((Button)view.FindName("SelectToolButton"));
            pointerPeer.Invoke(); Layout(view);
            Assert(page.IsSelectTool && !panButton.IsChecked.GetValueOrDefault(), "指针按钮未恢复选择模式。");
            pointerPeer.Invoke(); Layout(view);
            Assert(page.IsSelectTool && !panButton.IsChecked.GetValueOrDefault(), "重复点击指针丢失选中状态。");
            page.Tool = FlowEditorTool.Pan; view.BeginHandPan(center); window.Content = null; Layout(view);
            Assert(!editor.IsPanning && !panSurface.IsMouseCaptured, "离开页面未结束平移。");
        }
        finally { window.Close(); }
    }

    private static void TestFlowIcons()
    {
        FlowResources();
        var catalog = new ActionCatalog(typeof(VectorIconAction).Assembly, typeof(DelayAction).Assembly);
        Assert(catalog.Diagnostics.Count == 0, "图标问题影响了 Action 目录发现。");
        var vector = FlowActionIcon.For(catalog.Find("icons.vector"));
        var picture = FlowActionIcon.For(catalog.Find("icons.image"));
        Assert(vector.Geometry is { IsFrozen: true } && vector.Warning is null && !vector.HasImage, "路径优先级或解析错误。");
        Assert(picture.Image is { IsFrozen: true } && picture.HasImage && picture.Warning is null, "嵌入 PNG 加载失败。");
        foreach (var id in new[] { "icons.badpath", "icons.missing", "icons.invalidimage" })
            Assert(FlowActionIcon.For(catalog.Find(id)) is { Geometry: not null, Warning: not null }, "无效图标未回退或缺少提示。");
        foreach (var id in new[] { "builtin.delay", "builtin.log" })
            Assert(FlowActionIcon.For(catalog.Find(id)) is { Geometry: not null, Warning: null }, "旧图标名称不兼容。");
        var context = CreateContext();
        var themePath = Path.Combine(Path.GetTempPath(), "BarChip-FlowIcon-" + Guid.NewGuid().ToString("N"));
        var theme = new ThemeService(themePath);
        var page = new FlowConfigurationViewModel(context, new FlowEditorServices(catalog, new CSharpScriptService()), theme);
        NavigatePage(page, context.Condition!.StationConditions[0].Id);
        var node = page.AddAction(catalog.Find("icons.vector")!, new Point(300, 180))!;
        page.AddAction(catalog.Find("icons.image")!, new Point(540, 300));
        var view = new FlowConfigurationView { DataContext = page };
        using var host = ThemeHost(view);
        Assert(ReferenceEquals(node.Icon, page.Actions.Single(a => a.Descriptor.Id == "icons.vector").Icon), "库与节点未复用图标。");
        Assert(page.Actions.Single(a => a.Descriptor.Id == "icons.vector").ToolTip.Contains("自定义用法")
            && page.Actions.Single(a => a.Descriptor.Id == "icons.missing").ToolTip.Contains("图标加载失败"), "自定义描述或图标诊断没有显示在提示中。");
        try
        {
            Color IconColor() => ((SolidColorBrush)Descendants<System.Windows.Shapes.Path>(view)
                .First(p => ReferenceEquals(p.Data, vector.Geometry)).Stroke).Color;
            PumpFlowTask(theme.SetThemeAsync(ThemeMode.Dark), view); PumpFlowTask(Task.Delay(300), view); var dark = IconColor();
            SaveFlowPreview(view, "flow-icons-dark.png");
            PumpFlowTask(theme.SetThemeAsync(ThemeMode.Light), view); PumpFlowTask(Task.Delay(300), view); var light = IconColor();
            SaveFlowPreview(view, "flow-icons-light.png");
            Assert(dark != light && Descendants<Image>(view).Any(i => ReferenceEquals(i.Source, picture.Image)), $"图标未跟随主题或图片未展示：{dark} → {light}，图片 {Descendants<Image>(view).Count(i => ReferenceEquals(i.Source, picture.Image))}");
            var title = Descendants<TextBlock>(view).First(t => ReferenceEquals(t.DataContext, node) && t.Text == node.Name);
            AssertColor(title.Foreground, "#202634", "浅色流程节点标题");
        }
        finally { PumpFlowTask(theme.SetThemeAsync(ThemeMode.Dark), view); if (File.Exists(themePath)) File.Delete(themePath); }
    }
}

using BarChip.Flow.Configuration;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using BarChip.View.ViewModels;
using BarChip.View.ViewModels.Flow;
using HandyControl.Tools.Extension;
using Nodify;
using Nodify.Events;

namespace BarChip.View.Views;

public partial class FlowConfigurationView : UserControl
{
    private Point _dragStart;
    private FrameworkElement? _dragSource;
    private FlowConnectionViewModel? _rewiring;
    private Thumb? _connectionThumb;
    private bool _rewiringSource;
    private Guid? _rewiringStation;
    private Point _rewiringPoint;
    private bool _handPanning;
    private Point _panPoint;
    private const string ActionDataFormat = "BarChip.Flow.ActionId";
    public static readonly DependencyProperty IsConnectingProperty = DependencyProperty.Register(
        nameof(IsConnecting), typeof(bool), typeof(FlowConfigurationView), new PropertyMetadata(false));
    /// <summary>
    /// 设备是否正在连接。
    /// </summary>
    public bool IsConnecting { get => (bool)GetValue(IsConnectingProperty); private set => SetValue(IsConnectingProperty, value); }
    /// <summary>
    /// 初始化 FlowConfigurationView 实例。
    /// </summary>
    public FlowConfigurationView()
    {
        InitializeComponent();
        Editor.AddHandler(Connector.PendingConnectionStartedEvent, new PendingConnectionEventHandler((_, e) => IsConnecting = !e.Canceled), true);
        Editor.AddHandler(Connector.PendingConnectionCompletedEvent, new PendingConnectionEventHandler((_, _) => IsConnecting = false), true);
        DataContextChanged += (_, e) =>
        {
            CancelEditorInteraction();
            if (e.OldValue is FlowConfigurationViewModel oldModel)
            { oldModel.StopRun(); PropertyChangedEventManager.RemoveHandler(oldModel, ModelChanged, ""); }
            if (e.NewValue is FlowConfigurationViewModel newModel) PropertyChangedEventManager.AddHandler(newModel, ModelChanged, "");
        };
        Unloaded += (_, _) => { CancelEditorInteraction(); Model?.StopRun(); };
    }
    /// <summary>
    /// 型号或编辑模型。
    /// </summary>
    private FlowConfigurationViewModel? Model => DataContext as FlowConfigurationViewModel;
    /// <summary>
    /// 在型号或编辑模型变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FlowConfigurationViewModel.Tool) or nameof(FlowConfigurationViewModel.Station))
            CancelEditorInteraction();
        if (_rewiring is not null && (Model?.Station?.Id != _rewiringStation || Model.SelectedConnection != _rewiring))
            CancelConnectionDrag();
    }
    /// <summary>
    /// 取消画布中尚未完成的拖动或连线交互。
    /// </summary>
    private void CancelEditorInteraction()
    {
        EndHandPan(); CancelConnectionDrag(); _dragSource = null;
        foreach (var connector in VisualChildren<Connector>(Editor)) connector.CancelConnecting();
        Editor.CancelDragging(); Editor.CancelSelecting();
        IsConnecting = false;
    }
    /// <summary>
    /// 枚举指定控件的可视子元素。
    /// </summary>
    /// <param name="parent">父级对象。</param>
    /// <returns>读取或遍历得到的目标对象集合。</returns>
    private static IEnumerable<T> VisualChildren<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var item in VisualChildren<T>(child)) yield return item;
        }
    }
    /// <summary>
    /// 处理画布平移工具的鼠标按下事件。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void PanMouseDown(object sender, MouseButtonEventArgs e)
    { e.Handled = BeginHandPan(e.GetPosition(Editor)); }
    /// <summary>
    /// 开始使用手形工具平移画布。
    /// </summary>
    /// <param name="position">坐标轴位置。</param>
    /// <returns>开始使用手形工具平移画布是否成功。</returns>
    internal bool BeginHandPan(Point position)
    {
        if (Model is not { IsPanTool: true, HasStation: true } || !IsCanvasPointExposed(position)) return false;
        EndHandPan();
        PanSurface.Focus();
        if (!PanSurface.CaptureMouse()) return false;
        _panPoint = position; _handPanning = true;
        Editor.BeginPanning();
        return true;
    }
    /// <summary>
    /// 处理画布平移过程中的鼠标移动。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void PanMouseMove(object sender, MouseEventArgs e)
    {
        if (!_handPanning) return;
        if (e.LeftButton != MouseButtonState.Pressed) EndHandPan();
        else MoveHandPan(e.GetPosition(Editor));
        e.Handled = true;
    }
    /// <summary>
    /// 根据鼠标位置移动画布视口。
    /// </summary>
    /// <param name="position">坐标轴位置。</param>
    internal void MoveHandPan(Point position)
    {
        if (!_handPanning) return;
        Editor.UpdatePanning((position - _panPoint) / Editor.ViewportZoom);
        _panPoint = position;
    }
    /// <summary>
    /// 结束画布平移操作。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void PanMouseUp(object sender, MouseButtonEventArgs e) { EndHandPan(); e.Handled = true; }
    /// <summary>
    /// 在鼠标捕获丢失后结束画布平移。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void PanLostCapture(object sender, MouseEventArgs e) => EndHandPan();
    /// <summary>
    /// 结束手形平移并释放鼠标捕获。
    /// </summary>
    internal void EndHandPan()
    {
        if (!_handPanning) return;
        _handPanning = false; Editor.EndPanning();
        PanSurface.ReleaseMouseCapture();
    }
    /// <summary>
    /// 处理画布上的滚轮缩放。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void PanMouseWheel(object sender, MouseWheelEventArgs e)
    { ZoomHandTool(e.GetPosition(Editor), e.Delta); e.Handled = true; }
    /// <summary>
    /// 围绕鼠标位置缩放画布。
    /// </summary>
    /// <param name="position">坐标轴位置。</param>
    /// <param name="delta">滚轮或移动的增量。</param>
    internal void ZoomHandTool(Point position, int delta)
    {
        if (Model?.IsPanTool != true) return;
        Editor.ZoomAtPosition(Math.Pow(1.2, delta / 120.0), new Point(
            Editor.ViewportLocation.X + position.X / Editor.ViewportZoom,
            Editor.ViewportLocation.Y + position.Y / Editor.ViewportZoom));
        if (_handPanning) _panPoint = position;
    }
    /// <summary>
    /// 判断指定位置是否位于可交互的画布区域。
    /// </summary>
    /// <param name="position">坐标轴位置。</param>
    /// <returns>指定位置是否位于可交互的画布区域的判断结果。</returns>
    private bool IsCanvasPointExposed(Point position)
    {
        if (!new Rect(Editor.RenderSize).Contains(position)) return false;
        foreach (var overlay in new FrameworkElement[] { LibraryPanel, PropertiesPanel, CanvasToolbar })
            if (overlay.IsHitTestVisible && new Rect(overlay.TranslatePoint(new Point(), Editor), overlay.RenderSize).Contains(position)) return false;
        return true;
    }
    /// <summary>
    /// 开始拖动连线端点。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ConnectionHandleStarted(object sender, DragStartedEventArgs e)
    {
        if (sender is Thumb { DataContext: FlowConnectionViewModel connection, Tag: string end } thumb
            && BeginConnectionDrag(connection, end == "Source"))
        { _connectionThumb = thumb; thumb.Focus(); }
        e.Handled = true;
    }
    /// <summary>
    /// 开始拖动流程连接。
    /// </summary>
    /// <param name="connection">通信连接。</param>
    /// <param name="sourceEnd">是否操作连线起点。</param>
    /// <returns>开始拖动流程连接是否成功。</returns>
    internal bool BeginConnectionDrag(FlowConnectionViewModel connection, bool sourceEnd)
    {
        CancelConnectionDrag();
        if (Model is not { Station: { } station, IsSelectTool: true } model || !model.Connections.Contains(connection)) return false;
        model.SelectedConnection = connection;
        _rewiring = connection; _rewiringSource = sourceEnd; _rewiringStation = station.Id;
        _rewiringPoint = sourceEnd ? connection.SourceAnchor : connection.TargetAnchor;
        IsConnecting = true;
        Editor.UpdateLayout();
        RefreshConnectionAnchors(Editor);
        return true;
    }
    /// <summary>
    /// 刷新流程连线端点位置。
    /// </summary>
    /// <param name="parent">父级对象。</param>
    private static void RefreshConnectionAnchors(DependencyObject parent)
    {
        // Nodify 不主动更新尚未连接的端口；改接时必须使用所有候选端口的当前位置。
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is Connector { IsVisible: true } connector) connector.UpdateAnchor();
            else RefreshConnectionAnchors(child);
        }
    }
    /// <summary>
    /// 更新拖动中的连线端点。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ConnectionHandleMoved(object sender, DragDeltaEventArgs e)
    {
        if (_rewiring is not null)
        {
            _rewiringPoint += new Vector(e.HorizontalChange, e.VerticalChange);
            _rewiring.PreviewEndpoint(_rewiringSource, _rewiringPoint);
        }
        e.Handled = true;
    }
    /// <summary>
    /// 提交拖动后的连线端点。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ConnectionHandleCompleted(object sender, DragCompletedEventArgs e)
    { CompleteConnectionDrag(Mouse.GetPosition(Editor), e.Canceled); e.Handled = true; }
    /// <summary>
    /// 根据落点端口建立或改接流程连接。
    /// </summary>
    /// <param name="editorPosition">画布中的编辑位置。</param>
    /// <param name="canceled">是否已取消。</param>
    /// <returns>根据落点端口建立或改接流程连接是否成功。</returns>
    internal bool CompleteConnectionDrag(Point editorPosition, bool canceled = false)
    {
        var connection = _rewiring;
        var sourceEnd = _rewiringSource;
        var stationId = _rewiringStation;
        var port = canceled ? null : PortAt(editorPosition, sourceEnd);
        CancelConnectionDrag();
        if (canceled || connection is null || Model?.Station?.Id != stationId) return false;
        return Model.Reconnect(connection, sourceEnd, port);
    }
    /// <summary>
    /// 查找鼠标位置下的流程端口。
    /// </summary>
    /// <param name="position">坐标轴位置。</param>
    /// <param name="sourceEnd">是否操作连线起点。</param>
    /// <returns>鼠标位置下的连接端口；未命中时为 null。</returns>
    private FlowPortViewModel? PortAt(Point position, bool sourceEnd)
    {
        if (Model is not { } model || !IsCanvasPointExposed(position)) return null;
        RefreshConnectionAnchors(Editor);
        // 直接对编辑器命中测试，跳过正在捕获鼠标的浮层手柄。
        for (var hit = Editor.InputHitTest(position) as DependencyObject; hit is not null && hit != Editor; hit = VisualTreeHelper.GetParent(hit))
        {
            if (hit is Connector { DataContext: FlowPortViewModel port }) return port;
            if (hit is ItemContainer { DataContext: FlowNodeViewModel node }) return sourceEnd ? node.Output : node.Input;
        }
        var world = new Point(Editor.ViewportLocation.X + position.X / Editor.ViewportZoom,
            Editor.ViewportLocation.Y + position.Y / Editor.ViewportZoom);
        return model.Nodes.Select(node => sourceEnd ? node.Output : node.Input)
            .Where(port => sourceEnd ? port.Node.HasOutput : port.Node.HasInput)
            .OrderBy(port => (port.Anchor - world).LengthSquared)
            .FirstOrDefault(port => (port.Anchor - world).Length <= 16 / Editor.ViewportZoom);
    }
    /// <summary>
    /// 取消尚未提交的连接拖动。
    /// </summary>
    internal void CancelConnectionDrag()
    {
        var connection = _rewiring; var thumb = _connectionThumb;
        _rewiring = null; _connectionThumb = null; _rewiringStation = null;
        connection?.ClearPreview();
        if (connection is not null) IsConnecting = false;
        if (thumb?.IsDragging == true) thumb.CancelDrag();
    }
    /// <summary>
    /// 处理流程编辑器的键盘快捷键。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ViewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        if (_handPanning) { EndHandPan(); e.Handled = true; }
        else if (_rewiring is not null) { CancelConnectionDrag(); e.Handled = true; }
        else if (!IsConnecting && Model is { IsPropertiesOpen: true } model) { model.IsPropertiesOpen = false; e.Handled = true; }
    }
    /// <summary>
    /// 记录动作库条目的拖动起点。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ActionMouseDown(object sender, MouseButtonEventArgs e)
    { _dragStart = e.GetPosition(this); _dragSource = sender as FrameworkElement; }
    /// <summary>
    /// 结束动作库条目的鼠标操作。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ActionMouseUp(object sender, MouseButtonEventArgs e) => _dragSource = null;
    /// <summary>
    /// 在鼠标捕获丢失后清理动作拖动状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ActionLostCapture(object sender, MouseEventArgs e)
    { if (ReferenceEquals(sender, _dragSource)) _dragSource = null; }
    // 一个真实的库按钮按下最多产生一次创建操作，防止 OLE 拖放结束后残留的 Button 捕获再次创建节点。
    /// <summary>
    /// 取得待拖入画布的动作库条目。
    /// </summary>
    /// <param name="source">数据来源。</param>
    /// <param name="position">坐标轴位置。</param>
    /// <returns>当前动作拖动携带的数据；未开始拖动时为 null。</returns>
    internal DataObject? TakeLibraryDrag(FrameworkElement source, Point position)
    {
        if (Model?.IsPanTool == true || !ReferenceEquals(_dragSource, source) || source.DataContext is not FlowActionLibraryItemViewModel action) return null;
        var offset = position - _dragStart;
        if (Math.Abs(offset.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(offset.Y) < SystemParameters.MinimumVerticalDragDistance) return null;
        _dragSource = null;
        source.ReleaseMouseCapture();
        if (Model is { } model) model.SelectedAction = action;
        return new DataObject(ActionDataFormat, action.Descriptor.Id);
    }
    /// <summary>
    /// 检测拖动距离并开始拖入动作节点。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ActionMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || sender is not FrameworkElement source) return;
        if (TakeLibraryDrag(source, e.GetPosition(this)) is not { } data) return;
        e.Handled = true;
        try { DragDrop.DoDragDrop(source, data, DragDropEffects.Copy); }
        finally { _dragSource = null; if (source.IsMouseCaptured) source.ReleaseMouseCapture(); }
    }
    /// <summary>
    /// 更新动作拖入画布时的反馈。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void EditorDragOver(object sender, DragEventArgs e)
    { e.Effects = Model?.IsSelectTool == true && IsCanvasPointExposed(e.GetPosition(Editor)) && e.Data.GetDataPresent(ActionDataFormat) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }
    /// <summary>
    /// 处理浮层上方的动作拖动反馈。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OverlayDragOver(object sender, DragEventArgs e)
    { e.Effects = DragDropEffects.None; e.Handled = true; }
    /// <summary>
    /// 将拖入的动作添加到画布落点。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void EditorDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(ActionDataFormat) is string id)
        {
            e.Handled = DropAction(id, e.GetPosition(Editor)) is not null;
            e.Effects = e.Handled ? DragDropEffects.Copy : DragDropEffects.None;
        }
    }
    /// <summary>
    /// 在指定画布位置创建动作节点。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <param name="position">坐标轴位置。</param>
    /// <returns>创建的流程节点；无法添加时为 null。</returns>
    internal FlowNodeViewModel? DropAction(string id, Point position)
    {
        if (Model?.IsSelectTool != true || !IsCanvasPointExposed(position) || Model.Services.Catalog.Find(id) is not { } action) return null;
        return Model.AddAction(action, new Point(Editor.ViewportLocation.X + position.X / Editor.ViewportZoom,
            Editor.ViewportLocation.Y + position.Y / Editor.ViewportZoom));
    }
    /// <summary>
    /// 放大流程画布。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ZoomInClick(object sender, RoutedEventArgs e) => Editor.ZoomIn();
    /// <summary>
    /// 缩小流程画布。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ZoomOutClick(object sender, RoutedEventArgs e) => Editor.ZoomOut();
    /// <summary>
    /// 恢复流程画布的默认视角。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ResetClick(object sender, RoutedEventArgs e)
    { Editor.ViewportZoom = 1; Editor.ViewportLocation = new Point(); }
    /// <summary>
    /// 调整视口以容纳全部流程节点。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void FitClick(object sender, RoutedEventArgs e) => Editor.FitToScreen();
    /// <summary>
    /// 选择鼠标点击的流程节点。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void NodeMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: FlowNodeViewModel node } && Model is { IsSelectTool: true } model)
        { model.SelectedNode = node; model.IsPropertiesOpen = true; }
    }
    /// <summary>
    /// 处理画布空白区域的鼠标选择。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void EditorMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (Model?.IsPanTool == true || e.ChangedButton != MouseButton.Left || IsConnecting) return;
        for (var current = e.OriginalSource as DependencyObject; current is not null && current != Editor; current = VisualTreeHelper.GetParent(current))
            if (current is ItemContainer or ConnectionContainer) return;
        if (Model is { } model) { model.SelectedNode = null; model.SelectedConnection = null; model.IsPropertiesOpen = false; }
    }
    /// <summary>
    /// 更新流程节点的显示尺寸。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ResizeNode(object sender, DragDeltaEventArgs e)
    {
        if (Model?.IsPanTool == true || sender is not Thumb { DataContext: FlowNodeViewModel node, Tag: string corner }) return;
        var left = corner.Contains('W'); var top = corner.Contains('N');
        var oldWidth = node.Width; var oldHeight = node.Height;
        // Thumb 提供节点局部坐标中的增量，已经包含画布缩放换算。
        node.Width += left ? -e.HorizontalChange : e.HorizontalChange;
        node.Height += top ? -e.VerticalChange : e.VerticalChange;
        node.Location = new Point(node.Location.X + (left ? oldWidth - node.Width : 0), node.Location.Y + (top ? oldHeight - node.Height : 0));
        e.Handled = true;
    }
    /// <summary>
    /// 定位当前选中的校验问题对应节点。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void IssueSelected(object sender, SelectionChangedEventArgs e)
    {
        if (ValidationIssues.SelectedItem is not FlowIssue { NodeId: { } id } || Model is not { IsSelectTool: true } model) return;
        var node = model.Nodes.FirstOrDefault(n => n.Model.Id == id);
        if (node is null) return;
        model.SelectedNode = node;
        Editor.BringIntoView(node.Location);
    }
    /// <summary>
    /// 定位当前选中的运行步骤对应节点。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void RunStepSelected(object sender, SelectionChangedEventArgs e)
    {
        if (RunStepList.SelectedItem is not FlowRunStepViewModel step || Model is not { IsSelectTool: true, CanLocateRunSteps: true } model) return;
        var node = model.Nodes.FirstOrDefault(n => n.Model.Id == step.NodeId);
        if (node is null) return;
        model.SelectedNode = node;
        Editor.BringIntoView(node.Location);
    }
    /// <summary>
    /// 记录日志列表是否需要自动跟随最新条目。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void RunLogScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is ScrollViewer viewer && e.ExtentHeightChange > 0
            && viewer.VerticalOffset >= viewer.ExtentHeight - viewer.ViewportHeight - e.ExtentHeightChange - 1)
            viewer.ScrollToEnd();
    }
    /// <summary>
    /// 打开当前节点的 C# 脚本编辑窗口。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private async void EditScriptClick(object sender, RoutedEventArgs e)
    {
        if (Model is not { Station: { } station, SelectedNode: { SupportsScript: true } node } model) return;
        var stationId = station.Id;
        var nodeId = node.Model.Id;
        using var editor = new FlowScriptEditorView(model.Services.Scripts, model.Theme, node.Script, node.Description, BarChip.Language.LangService.Instance.Format("UiCScript0", node.Name));
        var result = await HandyControl.Controls.Dialog.Show(editor, "HomePage").GetResultAsync<string?>();
        if (result is not null) model.ApplyScript(stationId, nodeId, result);
    }
}

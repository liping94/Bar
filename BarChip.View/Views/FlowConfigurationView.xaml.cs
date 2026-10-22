using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using BarChip.Flow;
using BarChip.View.ViewModels;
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
    public bool IsConnecting { get => (bool)GetValue(IsConnectingProperty); private set => SetValue(IsConnectingProperty, value); }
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
    private FlowConfigurationViewModel? Model => DataContext as FlowConfigurationViewModel;
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FlowConfigurationViewModel.Tool) or nameof(FlowConfigurationViewModel.Station))
            CancelEditorInteraction();
        if (_rewiring is not null && (Model?.Station?.Id != _rewiringStation || Model.SelectedConnection != _rewiring))
            CancelConnectionDrag();
    }
    private void CancelEditorInteraction()
    {
        EndHandPan(); CancelConnectionDrag(); _dragSource = null;
        foreach (var connector in VisualChildren<Connector>(Editor)) connector.CancelConnecting();
        Editor.CancelDragging(); Editor.CancelSelecting();
        IsConnecting = false;
    }
    private static IEnumerable<T> VisualChildren<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var item in VisualChildren<T>(child)) yield return item;
        }
    }
    private void PanMouseDown(object sender, MouseButtonEventArgs e)
    { e.Handled = BeginHandPan(e.GetPosition(Editor)); }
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
    private void PanMouseMove(object sender, MouseEventArgs e)
    {
        if (!_handPanning) return;
        if (e.LeftButton != MouseButtonState.Pressed) EndHandPan();
        else MoveHandPan(e.GetPosition(Editor));
        e.Handled = true;
    }
    internal void MoveHandPan(Point position)
    {
        if (!_handPanning) return;
        Editor.UpdatePanning((position - _panPoint) / Editor.ViewportZoom);
        _panPoint = position;
    }
    private void PanMouseUp(object sender, MouseButtonEventArgs e) { EndHandPan(); e.Handled = true; }
    private void PanLostCapture(object sender, MouseEventArgs e) => EndHandPan();
    internal void EndHandPan()
    {
        if (!_handPanning) return;
        _handPanning = false; Editor.EndPanning();
        PanSurface.ReleaseMouseCapture();
    }
    private void PanMouseWheel(object sender, MouseWheelEventArgs e)
    { ZoomHandTool(e.GetPosition(Editor), e.Delta); e.Handled = true; }
    internal void ZoomHandTool(Point position, int delta)
    {
        if (Model?.IsPanTool != true) return;
        Editor.ZoomAtPosition(Math.Pow(1.2, delta / 120.0), new Point(
            Editor.ViewportLocation.X + position.X / Editor.ViewportZoom,
            Editor.ViewportLocation.Y + position.Y / Editor.ViewportZoom));
        if (_handPanning) _panPoint = position;
    }
    private bool IsCanvasPointExposed(Point position)
    {
        if (!new Rect(Editor.RenderSize).Contains(position)) return false;
        foreach (var overlay in new FrameworkElement[] { LibraryPanel, PropertiesPanel, CanvasToolbar })
            if (overlay.IsHitTestVisible && new Rect(overlay.TranslatePoint(new Point(), Editor), overlay.RenderSize).Contains(position)) return false;
        return true;
    }
    private void ConnectionHandleStarted(object sender, DragStartedEventArgs e)
    {
        if (sender is Thumb { DataContext: FlowConnectionViewModel connection, Tag: string end } thumb
            && BeginConnectionDrag(connection, end == "Source"))
        { _connectionThumb = thumb; thumb.Focus(); }
        e.Handled = true;
    }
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
    private void ConnectionHandleMoved(object sender, DragDeltaEventArgs e)
    {
        if (_rewiring is not null)
        {
            _rewiringPoint += new Vector(e.HorizontalChange, e.VerticalChange);
            _rewiring.PreviewEndpoint(_rewiringSource, _rewiringPoint);
        }
        e.Handled = true;
    }
    private void ConnectionHandleCompleted(object sender, DragCompletedEventArgs e)
    { CompleteConnectionDrag(Mouse.GetPosition(Editor), e.Canceled); e.Handled = true; }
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
    internal void CancelConnectionDrag()
    {
        var connection = _rewiring; var thumb = _connectionThumb;
        _rewiring = null; _connectionThumb = null; _rewiringStation = null;
        connection?.ClearPreview();
        if (connection is not null) IsConnecting = false;
        if (thumb?.IsDragging == true) thumb.CancelDrag();
    }
    private void ViewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        if (_handPanning) { EndHandPan(); e.Handled = true; }
        else if (_rewiring is not null) { CancelConnectionDrag(); e.Handled = true; }
        else if (!IsConnecting && Model is { IsPropertiesOpen: true } model) { model.IsPropertiesOpen = false; e.Handled = true; }
    }
    private void ActionMouseDown(object sender, MouseButtonEventArgs e)
    { _dragStart = e.GetPosition(this); _dragSource = sender as FrameworkElement; }
    private void ActionMouseUp(object sender, MouseButtonEventArgs e) => _dragSource = null;
    private void ActionLostCapture(object sender, MouseEventArgs e)
    { if (ReferenceEquals(sender, _dragSource)) _dragSource = null; }
    // 一个真实的库按钮按下最多产生一次创建操作，防止 OLE 拖放结束后残留的 Button 捕获再次创建节点。
    internal DataObject? TakeLibraryDrag(FrameworkElement source, Point position)
    {
        if (Model?.IsPanTool == true || !ReferenceEquals(_dragSource, source) || source.DataContext is not FlowActionLibraryItem action) return null;
        var offset = position - _dragStart;
        if (Math.Abs(offset.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(offset.Y) < SystemParameters.MinimumVerticalDragDistance) return null;
        _dragSource = null;
        source.ReleaseMouseCapture();
        if (Model is { } model) model.SelectedAction = action;
        return new DataObject(ActionDataFormat, action.Descriptor.Id);
    }
    private void ActionMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || sender is not FrameworkElement source) return;
        if (TakeLibraryDrag(source, e.GetPosition(this)) is not { } data) return;
        e.Handled = true;
        try { DragDrop.DoDragDrop(source, data, DragDropEffects.Copy); }
        finally { _dragSource = null; if (source.IsMouseCaptured) source.ReleaseMouseCapture(); }
    }
    private void EditorDragOver(object sender, DragEventArgs e)
    { e.Effects = Model?.IsSelectTool == true && IsCanvasPointExposed(e.GetPosition(Editor)) && e.Data.GetDataPresent(ActionDataFormat) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }
    private void OverlayDragOver(object sender, DragEventArgs e)
    { e.Effects = DragDropEffects.None; e.Handled = true; }
    private void EditorDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(ActionDataFormat) is string id)
        {
            e.Handled = DropAction(id, e.GetPosition(Editor)) is not null;
            e.Effects = e.Handled ? DragDropEffects.Copy : DragDropEffects.None;
        }
    }
    internal FlowNodeViewModel? DropAction(string id, Point position)
    {
        if (Model?.IsSelectTool != true || !IsCanvasPointExposed(position) || Model.Services.Catalog.Find(id) is not { } action) return null;
        return Model.AddAction(action, new Point(Editor.ViewportLocation.X + position.X / Editor.ViewportZoom,
            Editor.ViewportLocation.Y + position.Y / Editor.ViewportZoom));
    }
    private void ZoomInClick(object sender, RoutedEventArgs e) => Editor.ZoomIn();
    private void ZoomOutClick(object sender, RoutedEventArgs e) => Editor.ZoomOut();
    private void ResetClick(object sender, RoutedEventArgs e)
    { Editor.ViewportZoom = 1; Editor.ViewportLocation = new Point(); }
    private void FitClick(object sender, RoutedEventArgs e) => Editor.FitToScreen();
    private void NodeMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: FlowNodeViewModel node } && Model is { IsSelectTool: true } model)
        { model.SelectedNode = node; model.IsPropertiesOpen = true; }
    }
    private void EditorMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (Model?.IsPanTool == true || e.ChangedButton != MouseButton.Left || IsConnecting) return;
        for (var current = e.OriginalSource as DependencyObject; current is not null && current != Editor; current = VisualTreeHelper.GetParent(current))
            if (current is ItemContainer or ConnectionContainer) return;
        if (Model is { } model) { model.SelectedNode = null; model.SelectedConnection = null; model.IsPropertiesOpen = false; }
    }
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
    private void IssueSelected(object sender, SelectionChangedEventArgs e)
    {
        if (ValidationIssues.SelectedItem is not FlowIssue { NodeId: { } id } || Model is not { IsSelectTool: true } model) return;
        var node = model.Nodes.FirstOrDefault(n => n.Model.Id == id);
        if (node is null) return;
        model.SelectedNode = node;
        Editor.BringIntoView(node.Location);
    }
    private void RunStepSelected(object sender, SelectionChangedEventArgs e)
    {
        if (RunStepList.SelectedItem is not FlowRunStepViewModel step || Model is not { IsSelectTool: true, CanLocateRunSteps: true } model) return;
        var node = model.Nodes.FirstOrDefault(n => n.Model.Id == step.NodeId);
        if (node is null) return;
        model.SelectedNode = node;
        Editor.BringIntoView(node.Location);
    }
    private void RunLogScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is ScrollViewer viewer && e.ExtentHeightChange > 0
            && viewer.VerticalOffset >= viewer.ExtentHeight - viewer.ViewportHeight - e.ExtentHeightChange - 1)
            viewer.ScrollToEnd();
    }
    private async void EditScriptClick(object sender, RoutedEventArgs e)
    {
        if (Model is not { Station: { } station, SelectedNode: { SupportsScript: true } node } model) return;
        var stationId = station.Id;
        var nodeId = node.Model.Id;
        using var editor = new FlowScriptEditorView(model.Services.Scripts, model.Theme, node.Script, node.Description, $"C# 脚本 · {node.Name}");
        var result = await HandyControl.Controls.Dialog.Show(editor, "HomePage").GetResultAsync<string?>();
        if (result is not null) model.ApplyScript(stationId, nodeId, result);
    }
}

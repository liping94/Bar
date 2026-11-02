using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using BarChip.View.ViewModels;
using BarChip.View.Models.Csv;
using BarChip.View.ViewModels.Csv;

namespace BarChip.View.Views;

/// <summary>
/// 使用原生 WPF 编辑 CSV 分组规则，并展示统一导出解析器生成的预览。
/// </summary>
public partial class CsvTemplateDesignerView : UserControl, IDisposable
{
    private CsvTemplateDesignerViewModel? _model;
    private IInputElement? _returnFocus;
    private bool _overlayOpen, _disposed, _revealPending;
    private Point _dragStart;
    private const string HeaderDragFormat = "BarChip.Csv.Header";
    private const string ColumnDragFormat = "BarChip.Csv.Column";
    private const string StationDragFormat = "BarChip.Csv.Station";
    private FrameworkElement? _dragSource, _dropTarget;
    private DropInsertionAdorner? _dropAdorner;
    private AdornerLayer? _dropLayer;
    /// <summary>
    /// 初始化 CsvTemplateDesignerView 实例。
    /// </summary>
    public CsvTemplateDesignerView()
    {
        InitializeComponent();
        Loaded += OnLoaded; Unloaded += OnUnloaded; DataContextChanged += OnDataContextChanged; SizeChanged += OnSizeChanged;
        TableScroll.PreviewMouseWheel += OnTableWheel;
    }
    /// <summary>
    /// 根据控件尺寸变化重新安排布局。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var compact = ActualWidth < 1050;
        ContentArea.Margin = compact ? new Thickness(12) : new Thickness(16, 12, 16, 12);
        SidebarWidth.Width = new GridLength(compact ? 300 : 340); GutterWidth.Width = new GridLength(compact ? 12 : 16);
        QueueRevealSelection();
    }
    /// <summary>
    /// 在控件加载后连接数据和界面事件。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_disposed) return;
        AttachModel();
        if (_model is not null) await _model.LoadedCommand.ExecuteAsync(null);
    }
    /// <summary>
    /// 在控件卸载时断开数据和界面事件。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnUnloaded(object sender, RoutedEventArgs e) { _model?.CloseOverlayCommand.Execute(null); DetachModel(); }
    /// <summary>
    /// 在数据上下文切换后重新绑定视图模型。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e) { if (IsLoaded) AttachModel(); }
    /// <summary>
    /// 订阅型号或编辑模型。
    /// </summary>
    private void AttachModel()
    {
        if (ReferenceEquals(_model, DataContext)) return;
        DetachModel(); _model = DataContext as CsvTemplateDesignerViewModel;
        if (_model is not null) _model.PropertyChanged += ModelChanged;
    }
    /// <summary>
    /// 取消订阅型号或编辑模型。
    /// </summary>
    private void DetachModel() { if (_model is not null) _model.PropertyChanged -= ModelChanged; _model = null; }
    /// <summary>
    /// 在型号或编辑模型变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CsvTemplateDesignerViewModel.SelectedOutputColumn)
            or nameof(CsvTemplateDesignerViewModel.SelectedInfoRow))
            QueueRevealSelection();
        if (e.PropertyName != nameof(CsvTemplateDesignerViewModel.Overlay) || _model is null) return;
        var open = _model.IsOverlayOpen;
        if (open && !_overlayOpen) _returnFocus = Keyboard.FocusedElement;
        ContentArea.IsHitTestVisible = !open;
        KeyboardNavigation.SetTabNavigation(ContentArea, open ? KeyboardNavigationMode.None : KeyboardNavigationMode.Continue);
        _overlayOpen = open;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (_disposed) return;
            if (_model?.IsOverlayOpen == true) OverlayHost.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            else if (_returnFocus is UIElement { IsVisible: true, IsEnabled: true } target) Keyboard.Focus(target);
        }));
    }

    /// <summary>设置区展开或排序后，让当前行/列及其附近内容保持可见。</summary>
    private void QueueRevealSelection()
    {
        if (_revealPending || _disposed) return;
        _revealPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            _revealPending = false;
            if (_disposed || _model is null) return;
            UpdateLayout();
            var column = _model.SelectedOutputColumn;
            var element = column is not null
                ? ColumnHeaders.ItemContainerGenerator.ContainerFromItem(column) as FrameworkElement
                : _model.SelectedInfoRow is { } row ? InfoList.ItemContainerGenerator.ContainerFromItem(row) as FrameworkElement : null;
            if (element is null) return;
            var position = element.TranslatePoint(new Point(), PreviewScroll);
            if (position.Y < 0 || position.Y + element.ActualHeight > PreviewScroll.ViewportHeight)
                PreviewScroll.ScrollToVerticalOffset(PreviewScroll.VerticalOffset + position.Y - (column is null ? 8 : 80));
            if (column is null) return;
            var horizontal = element.TranslatePoint(new Point(), TableScroll).X;
            if (horizontal < 0) TableScroll.ScrollToHorizontalOffset(TableScroll.HorizontalOffset + horizontal - 8);
            else if (horizontal + element.ActualWidth > TableScroll.ViewportWidth)
                TableScroll.ScrollToHorizontalOffset(TableScroll.HorizontalOffset + horizontal + element.ActualWidth - TableScroll.ViewportWidth + 8);
        }));
    }
    /// <summary>
    /// 关闭鼠标点击背景处的浮层。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnBackdropClick(object sender, MouseButtonEventArgs e) { _model?.CloseOverlayCommand.Execute(null); e.Handled = true; }
    /// <summary>
    /// 在编辑控件失去键盘焦点时结束当前编辑。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    { if (e.OldFocus is TextBox && !ReferenceEquals(e.OldFocus, e.NewFocus)) _model?.EndEdit(); }
    /// <summary>
    /// 将表格滚轮事件转发到适当的滚动区域。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnTableWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Shift) TableScroll.ScrollToHorizontalOffset(TableScroll.HorizontalOffset - e.Delta);
        else PreviewScroll.ScrollToVerticalOffset(PreviewScroll.VerticalOffset - e.Delta);
        e.Handled = true;
    }

    private void OnGripDown(object sender, MouseButtonEventArgs e)
    {
        _dragSource = sender as FrameworkElement;
        _dragStart = e.GetPosition(this);
    }

    /// <summary>行和列从抓手启动，工位从整块标题启动；设置按钮不参与拖拽。</summary>
    private void OnGripMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) { _dragSource = null; return; }
        if (_model?.CanEdit != true || sender is not FrameworkElement grip || !ReferenceEquals(grip, _dragSource)) return;
        var position = e.GetPosition(this);
        if (Math.Abs(position.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(position.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var data = grip.DataContext switch
        {
            CsvPreviewInfoRow { CanMove: true } row => new DataObject(HeaderDragFormat, row.FieldId),
            CsvPreviewColumnViewModel column => new DataObject(ColumnDragFormat, column.Key),
            CsvPreviewGroupViewModel { IsStation: true } station => new DataObject(StationDragFormat, station.GroupId),
            _ => null
        };
        if (data is null) return;
        grip.ReleaseMouseCapture();
        e.Handled = true;
        try { DragDrop.DoDragDrop(grip, data, DragDropEffects.Move); }
        finally { _dragSource = null; ClearDropIndicator(); }
    }

    private bool CanDropOn(FrameworkElement target, IDataObject data) => _model?.CanEdit == true && target.DataContext switch
    {
        CsvPreviewInfoRow { CanMove: true } row => data.GetData(HeaderDragFormat) is string id && id != row.FieldId,
        CsvPreviewColumnViewModel column => data.GetData(ColumnDragFormat) is string key && key != column.Key,
        CsvPreviewGroupViewModel { IsStation: true } station => data.GetData(StationDragFormat) is string id && id != station.GroupId,
        _ => false
    };

    private static bool DropAfter(FrameworkElement target, Point position) => target.DataContext is CsvPreviewInfoRow
        ? position.Y > target.ActualHeight / 2 : position.X > target.ActualWidth / 2;

    private void OnReportDragOver(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement target || !CanDropOn(target, e.Data))
        {
            e.Effects = DragDropEffects.None;
            ClearDropIndicator();
            e.Handled = true;
            return;
        }
        e.Effects = DragDropEffects.Move;
        ShowDropIndicator(target, DropAfter(target, e.GetPosition(target)));
        // 靠近可视区域边缘时滚动，使长列表和较宽的工位组也能拖到目标位置。
        var point = e.GetPosition(PreviewScroll);
        if (point.Y < 24) PreviewScroll.ScrollToVerticalOffset(PreviewScroll.VerticalOffset - 14);
        else if (point.Y > PreviewScroll.ViewportHeight - 24) PreviewScroll.ScrollToVerticalOffset(PreviewScroll.VerticalOffset + 14);
        if (target.DataContext is not CsvPreviewInfoRow)
        {
            var x = e.GetPosition(TableScroll).X;
            if (x < 24) TableScroll.ScrollToHorizontalOffset(TableScroll.HorizontalOffset - 14);
            else if (x > TableScroll.ViewportWidth - 24) TableScroll.ScrollToHorizontalOffset(TableScroll.HorizontalOffset + 14);
        }
        e.Handled = true;
    }

    private void OnReportDragLeave(object sender, DragEventArgs e)
    {
        if (ReferenceEquals(sender, _dropTarget)) ClearDropIndicator();
    }

    private void OnReportDrop(object sender, DragEventArgs e)
    {
        ClearDropIndicator();
        if (sender is not FrameworkElement target || !CanDropOn(target, e.Data)) return;
        var after = DropAfter(target, e.GetPosition(target));
        switch (target.DataContext)
        {
            case CsvPreviewInfoRow row when e.Data.GetData(HeaderDragFormat) is string id:
                _model!.DropHeader(id, row.FieldId, after);
                break;
            case CsvPreviewColumnViewModel column when e.Data.GetData(ColumnDragFormat) is string key:
                _model!.DropColumn(key, column.Key, after);
                break;
            case CsvPreviewGroupViewModel station when e.Data.GetData(StationDragFormat) is string id:
                _model!.DropStation(id, station.GroupId, after);
                break;
        }
        e.Handled = true;
    }

    private void ShowDropIndicator(FrameworkElement target, bool after)
    {
        if (!ReferenceEquals(target, _dropTarget))
        {
            ClearDropIndicator();
            _dropLayer = AdornerLayer.GetAdornerLayer(target);
            if (_dropLayer is null) return;
            _dropTarget = target;
            _dropAdorner = new(target, target.DataContext is not CsvPreviewInfoRow);
            _dropLayer.Add(_dropAdorner);
        }
        _dropAdorner!.After = after;
        _dropAdorner.InvalidateVisual();
    }

    private void ClearDropIndicator()
    {
        if (_dropAdorner is not null) _dropLayer?.Remove(_dropAdorner);
        _dropAdorner = null; _dropTarget = null; _dropLayer = null;
    }

    /// <summary>插入线只提示放置位置，不改变控件尺寸或其背景样式。</summary>
    private sealed class DropInsertionAdorner : Adorner
    {
        private readonly FrameworkElement _target;
        private readonly bool _vertical;
        public DropInsertionAdorner(FrameworkElement target, bool vertical) : base(target)
        {
            _target = target; _vertical = vertical;
            IsHitTestVisible = false;
        }
        public bool After { get; set; }
        protected override void OnRender(DrawingContext drawingContext)
        {
            var brush = _target.TryFindResource("AccentTextBrush") as Brush ?? SystemColors.HighlightBrush;
            var pen = new Pen(brush, 2.5);
            var x = After ? Math.Max(1, _target.ActualWidth - 1.5) : 1.5;
            var y = After ? Math.Max(1, _target.ActualHeight - 1.5) : 1.5;
            drawingContext.DrawLine(pen, _vertical ? new Point(x, 0) : new Point(0, y),
                _vertical ? new Point(x, _target.ActualHeight) : new Point(_target.ActualWidth, y));
        }
    }
    /// <summary>
    /// 处理控件的快捷键和键盘导航。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_model is null) return;
        if (e.Key == Key.Escape)
        {
            if (_model.IsOverlayOpen) { _model.CloseOverlayCommand.Execute(null); e.Handled = true; return; }
            if (_model.HasColumnSelection) { _model.CloseColumnEditorCommand.Execute(null); e.Handled = true; return; }
        }
        if (_model.IsColumnOpen && e.Key == Key.Enter)
        {
            _model.ApplyColumnNameCommand.Execute(null); e.Handled = true; return;
        }
        if (_model.IsOverlayOpen) return;
        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.Z)
        {
            if (_model.RedoCommand.CanExecute(null)) _model.RedoCommand.Execute(null);
            e.Handled = true; return;
        }
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        var command = e.Key switch { Key.S => (ICommand)_model.SaveCommand, Key.Z => _model.UndoCommand, Key.Y => _model.RedoCommand, _ => null };
        if (command?.CanExecute(null) == true) { command.Execute(null); e.Handled = true; }
    }
    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        ClearDropIndicator();
        DetachModel(); Loaded -= OnLoaded; Unloaded -= OnUnloaded; DataContextChanged -= OnDataContextChanged; SizeChanged -= OnSizeChanged; TableScroll.PreviewMouseWheel -= OnTableWheel;
    }
}

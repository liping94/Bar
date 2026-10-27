using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using BarChip.View.ViewModels;

namespace BarChip.View.Views;

/// <summary>
/// 使用原生 WPF 编辑 CSV 分组规则，并展示统一导出解析器生成的预览。
/// </summary>
public partial class CsvTemplateDesignerView : UserControl, IDisposable
{
    private CsvTemplateDesignerViewModel? _model;
    private IInputElement? _returnFocus;
    private bool _overlayOpen, _disposed;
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
        SidebarWidth.Width = new GridLength(compact ? 236 : 276); GutterWidth.Width = new GridLength(compact ? 12 : 16);
        Drawer.Width = Math.Min(382, Math.Max(250, ActualWidth));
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
    /// <summary>
    /// 处理控件的快捷键和键盘导航。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_model is null) return;
        if (e.Key == Key.Escape && (_model.IsOverlayOpen || _model.IsMoreOpen)) { _model.CloseOverlayCommand.Execute(null); e.Handled = true; return; }
        if (Keyboard.Modifiers != ModifierKeys.Control || _model.IsOverlayOpen) return;
        var command = e.Key switch { Key.S => (ICommand)_model.SaveCommand, Key.Z => _model.UndoCommand, Key.Y => _model.RedoCommand, _ => null };
        if (command?.CanExecute(null) == true) { command.Execute(null); e.Handled = true; }
    }
    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        DetachModel(); Loaded -= OnLoaded; Unloaded -= OnUnloaded; DataContextChanged -= OnDataContextChanged; SizeChanged -= OnSizeChanged; TableScroll.PreviewMouseWheel -= OnTableWheel;
    }
}

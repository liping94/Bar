using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using BarChip.View.ViewModels;

namespace BarChip.View.Views;

public partial class TestModelDialogView : UserControl
{
    private Window? _owner;
    private TestModelDialogViewModel? _model;
    private IInputElement? _returnFocus;
    /// <summary>
    /// 初始化 TestModelDialogView 实例。
    /// </summary>
    public TestModelDialogView() => InitializeComponent();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _owner = Window.GetWindow(this);
        if (_owner is not null) _owner.SizeChanged += OnOwnerSizeChanged;
        _model = DataContext as TestModelDialogViewModel;
        if (_model is not null) _model.PropertyChanged += OnModelChanged;
        UpdateSize();
        SearchInput.Focus();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_owner is not null) _owner.SizeChanged -= OnOwnerSizeChanged;
        if (_model is not null) _model.PropertyChanged -= OnModelChanged;
        _owner = null;
        _model = null;
        _returnFocus = null;
    }

    private void OnOwnerSizeChanged(object sender, SizeChangedEventArgs e) => UpdateSize();

    /// <summary>按宿主可用区域限制弹窗尺寸，让小窗口下的底部操作仍然可见。</summary>
    private void UpdateSize()
    {
        if (_owner is null) return;
        MaxWidth = Math.Max(1, _owner.ActualWidth - 48);
        MaxHeight = Math.Max(1, _owner.ActualHeight - 80);
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_model is null) return;
        if (e.PropertyName == nameof(TestModelDialogViewModel.IsConfirmationOpen))
        {
            if (_model.IsConfirmationOpen)
            {
                // 在布局更新后聚焦确认按钮；背景同时禁用，防止 Tab 进入被遮挡的表单。
                if (!ReferenceEquals(Keyboard.FocusedElement, ConfirmationCancel)) _returnFocus = Keyboard.FocusedElement;
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                {
                    if (IsLoaded && _model?.IsConfirmationOpen == true) ConfirmationCancel.Focus();
                }));
            }
            else Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (!IsLoaded || _model?.IsConfirmationOpen == true) return;
                if (_returnFocus is UIElement { IsVisible: true, IsEnabled: true } element) element.Focus();
                else if (_model?.IsCreating == true) NewNameInput.Focus();
                else SearchInput.Focus();
                _returnFocus = null;
            }));
        }
        if (e.PropertyName == nameof(TestModelDialogViewModel.IsCreating))
        {
            ContentScroll.ScrollToTop();
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (!IsLoaded || _model is null || _model.IsConfirmationOpen) return;
                if (_model.IsCreating) NewNameInput.Focus();
                else if (UseButton.IsEnabled) UseButton.Focus();
                else SearchInput.Focus();
            }));
        }
        if (e.PropertyName == nameof(TestModelDialogViewModel.SelectedModel)) ContentScroll.ScrollToTop();
        if (e.PropertyName == nameof(TestModelDialogViewModel.HasErrors) && _model.HasErrors)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (_model?.IsCreating != true || _model.IsConfirmationOpen) return;
                if (Validation.GetHasError(NewNameInput)) NewNameInput.BringIntoView();
                else if (Validation.GetHasError(NewCodeInput)) NewCodeInput.BringIntoView();
            }));
        }
    }

    private void OnMoreClick(object sender, RoutedEventArgs e)
    {
        if (MoreButton.ContextMenu is not { } menu) return;
        menu.PlacementTarget = MoreButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || DataContext is not TestModelDialogViewModel model) return;
        // 下拉框和更多菜单先处理自己的 Esc，下一次才退出当前编辑状态。
        if (MoreButton.ContextMenu?.IsOpen == true) { MoreButton.ContextMenu.IsOpen = false; e.Handled = true; return; }
        if (Keyboard.FocusedElement is ComboBox { IsDropDownOpen: true }) return;
        model.CloseCommand.Execute(null);
        e.Handled = true;
    }
}

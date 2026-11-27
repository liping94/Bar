using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using HandyControl.Controls;
using HandyControl.Interactivity;
using Windows.Win32;

namespace BarChip.Share.Uc;

/// <summary>复用 HandyControl 调色板，吸管单次取色后触发确认。</summary>
public sealed class ScreenColorPicker : ColorPicker
{
    private static readonly DependencyPropertyKey IsSamplingPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(IsSampling), typeof(bool), typeof(ScreenColorPicker),
            new PropertyMetadata(false));

    public static readonly DependencyProperty IsSamplingProperty = IsSamplingPropertyKey.DependencyProperty;

    /// <summary>正在等待屏幕取色，宿主可据此隐藏调色板。</summary>
    public bool IsSampling => (bool)GetValue(IsSamplingProperty);

    /// <summary>供调色板外层绑定到取色状态，驱动共享样式隐藏界面。</summary>
    public static readonly DependencyProperty HideWhileSamplingProperty =
        DependencyProperty.RegisterAttached("HideWhileSampling", typeof(bool), typeof(ScreenColorPicker));

    public static bool GetHideWhileSampling(DependencyObject element) =>
        (bool)element.GetValue(HideWhileSamplingProperty);

    public static void SetHideWhileSampling(DependencyObject element, bool value) =>
        element.SetValue(HideWhileSamplingProperty, value);

    private ToggleButton? _activeDropper;
    private Cursor? _previousCursor;

    static ScreenColorPicker()
    {
        // 类处理器先于 HandyControl 的模板按钮处理器运行。仅接管本控件的吸管按钮。
        EventManager.RegisterClassHandler(typeof(ToggleButton), ButtonBase.ClickEvent,
            new RoutedEventHandler(OnDropperClick));
    }

    public ScreenColorPicker()
    {
        Unloaded += (_, _) => StopSampling();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) StopSampling();
        };
    }

    public override void OnApplyTemplate()
    {
        StopSampling();
        base.OnApplyTemplate();
    }

    private static void OnDropperClick(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton { TemplatedParent: ScreenColorPicker picker } button ||
            !ReferenceEquals(e.OriginalSource, button) ||
            !ReferenceEquals(picker.GetTemplateChild("PART_ButtonDropper"), button))
            return;

        e.Handled = true;
        if (picker._activeDropper is null)
            picker.StartSampling(button);
        else
            picker.CancelSampling();
    }

    private void StartSampling(ToggleButton button)
    {
        button.Focus();
        // 保留弹层内的鼠标捕获，宿主只隐藏绘制，取色时仍能接收屏幕点击。
        if (!CaptureMouse())
        {
            button.SetCurrentValue(ToggleButton.IsCheckedProperty, false);
            ControlCommands.Cancel.Execute(null, this);
            return;
        }

        _activeDropper = button;
        _previousCursor = Mouse.OverrideCursor;
        Mouse.OverrideCursor = Cursors.Cross;
        SetValue(IsSamplingPropertyKey, true);
    }

    private void StopSampling()
    {
        if (_activeDropper is not { } button) return;

        _activeDropper = null;
        button.SetCurrentValue(ToggleButton.IsCheckedProperty, false);
        Mouse.OverrideCursor = _previousCursor;
        _previousCursor = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        SetValue(IsSamplingPropertyKey, false);
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);
        if (_activeDropper is not null) e.Handled = true;
    }

    protected override void OnPreviewMouseUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseUp(e);
        if (_activeDropper is null) return;

        e.Handled = true;
        if (e.ChangedButton is not (MouseButton.Left or MouseButton.Right)) return;

        if (e.ChangedButton != MouseButton.Left || ReadScreenColor() is not { } picked)
        {
            CancelSampling();
            return;
        }

        StopSampling();
        SetCurrentValue(SelectedBrushProperty, new SolidColorBrush(picked));
        ControlCommands.Confirm.Execute(null, this);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key != Key.Escape) return;

        e.Handled = true;
        CancelSampling();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_activeDropper is null || !ReferenceEquals(e.OriginalSource, this)) return;

        CancelSampling();
    }

    private void CancelSampling()
    {
        StopSampling();
        ControlCommands.Cancel.Execute(null, this);
    }

    private static Color? ReadScreenColor()
    {
        // 光标和桌面 DC 使用同一套屏幕坐标，避免把 WPF 的 DIP 当作像素。
        if (!Win32Api.GetCursorPos(out var cursor)) return null;
        var dc = Win32Api.GetDC(default);
        if (dc.IsNull) return null;

        try
        {
            var pixel = Win32Api.GetPixel(dc, cursor.X, cursor.Y).Value;
            return pixel == uint.MaxValue
                ? null
                : Color.FromRgb((byte)pixel, (byte)(pixel >> 8), (byte)(pixel >> 16));
        }
        finally
        {
            Win32Api.ReleaseDC(default, dc);
        }
    }
}

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using BarChip.View.Services.Appearance;
using BarChip.View.ViewModels.Operation;

namespace BarChip.View.Uc;

/// <summary>
/// Chip 的自适应单行选择器。尺寸、分组和编号定位都留在控件内，不进入业务 ViewModel。
/// </summary>
public partial class OperationChipStrip : UserControl
{
    // 槽宽包含按钮左右各 2 DIP 的外边距。
    private const double MinimumChipSlotWidth = 36;
    private const double MaximumChipSlotWidth = 100;
    private const double CompactChipSlotWidth = 68;
    private const double ChipSlotWidthStep = 2;
    private const int PickerGroupSize = 48;
    private readonly ObservableCollection<ChipChoice> _visibleChoices = new();
    private readonly ObservableCollection<ChipChoice> _pickerChoices = new();
    private IReadOnlyList<OperationChipViewModel> _chips = Array.Empty<OperationChipViewModel>();
    private INotifyCollectionChanged? _observedSource;
    private int _stripCapacity = 1;
    private int _stripPage;
    private int _pickerPage;
    private bool _initialized;
    private bool _updatingRanges;
    private bool _savingColor;
    private ChipResultColorState _colorTarget;
    private OperationChipColorService? _loadedColorService;

    public static readonly DependencyProperty ChipsProperty = DependencyProperty.Register(
        nameof(Chips), typeof(IEnumerable<OperationChipViewModel>), typeof(OperationChipStrip),
        new PropertyMetadata(null, ChipsChanged));

    public static readonly DependencyProperty SelectedChipProperty = DependencyProperty.Register(
        nameof(SelectedChip), typeof(OperationChipViewModel), typeof(OperationChipStrip),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, SelectedChipChanged));

    public static readonly DependencyProperty ColorServiceProperty = DependencyProperty.Register(
        nameof(ColorService), typeof(OperationChipColorService), typeof(OperationChipStrip),
        new PropertyMetadata(OperationChipColorService.Shared, ColorServiceChanged));

    public static readonly DependencyProperty ChipClickCommandProperty = DependencyProperty.Register(
        nameof(ChipClickCommand), typeof(ICommand), typeof(OperationChipStrip),
        new PropertyMetadata(null));

    /// <summary>用户点击或翻选 Chip 时触发的命令（即使重复点击当前已选 Chip 也会触发）。</summary>
    public ICommand? ChipClickCommand
    {
        get => (ICommand?)GetValue(ChipClickCommandProperty);
        set => SetValue(ChipClickCommandProperty, value);
    }

    /// <summary>显示偏好服务可替换，临时验证无需访问真实用户配色。</summary>
    public OperationChipColorService ColorService
    {
        get => (OperationChipColorService)GetValue(ColorServiceProperty);
        set => SetValue(ColorServiceProperty, value);
    }

    public IEnumerable<OperationChipViewModel>? Chips
    {
        get => (IEnumerable<OperationChipViewModel>?)GetValue(ChipsProperty);
        set => SetValue(ChipsProperty, value);
    }

    public OperationChipViewModel? SelectedChip
    {
        get => (OperationChipViewModel?)GetValue(SelectedChipProperty);
        set => SetValue(SelectedChipProperty, value);
    }

    public OperationChipStrip()
    {
        InitializeComponent();
        _initialized = true;
        VisibleItems.ItemsSource = _visibleChoices;
        PickerItems.ItemsSource = _pickerChoices;
        RefreshSource();
    }

    private static void ChipsChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var strip = (OperationChipStrip)sender;
        if (!strip._initialized) return;
        strip.ObserveSource();
        strip.RefreshSource();
    }

    private static void SelectedChipChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var strip = (OperationChipStrip)sender;
        if (!strip._initialized) return;
        strip.RefreshStrip(locateSelection: true);
        if (strip.ChipPopup.IsOpen)
        {
            strip.LocatePickerSelection();
            strip.RefreshPicker();
        }
    }

    private static void ColorServiceChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var strip = (OperationChipStrip)sender;
        if (!strip._initialized) return;
        foreach (var choice in strip._visibleChoices.Concat(strip._pickerChoices)) choice.Palette = strip.ColorService;
        if (strip.IsLoaded) strip.LoadColors();
    }

    private void StripLoaded(object sender, RoutedEventArgs e)
    {
        ObserveSource();
        RefreshSource();
        UpdateCapacity();
        LoadColors();
    }

    private async void LoadColors()
    {
        var palette = ColorService;
        if (ReferenceEquals(_loadedColorService, palette)) return;
        _loadedColorService = palette;
        if (!await palette.InitializeAsync()) ShowColorNotification("UiChipColorsLoadFailed", success: false);
    }

    private void StripUnloaded(object sender, RoutedEventArgs e)
    {
        DismissPicker();
        DetachSource();
    }

    // 弱事件加卸载解绑，防止料盒长寿命集合保留已经离开的页面。
    private void ObserveSource()
    {
        DetachSource();
        if (!IsLoaded || Chips is not INotifyCollectionChanged source) return;
        _observedSource = source;
        CollectionChangedEventManager.AddHandler(source, SourceCollectionChanged);
    }

    private void DetachSource()
    {
        if (_observedSource is null) return;
        CollectionChangedEventManager.RemoveHandler(_observedSource, SourceCollectionChanged);
        _observedSource = null;
    }

    private void SourceCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshSource();

    private void RefreshSource()
    {
        _chips = Chips?.ToArray() ?? Array.Empty<OperationChipViewModel>();
        _updatingRanges = true;
        try
        {
            RangeSelector.ItemsSource = Enumerable.Range(0, PickerPageCount)
                .Select(page => new ChipRange(page, $"{page * PickerGroupSize + 1}–{Math.Min(_chips.Count, (page + 1) * PickerGroupSize)}"))
                .ToArray();
        }
        finally { _updatingRanges = false; }
        RefreshStrip(locateSelection: true);
        if (ChipPopup.IsOpen)
        {
            LocatePickerSelection();
            RefreshPicker();
        }
    }

    private int PickerPageCount => (_chips.Count + PickerGroupSize - 1) / PickerGroupSize;

    private int SelectedIndex()
    {
        for (var index = 0; index < _chips.Count; index++)
            if (ReferenceEquals(_chips[index], SelectedChip)) return index;
        return -1;
    }

    private void VisibleItemsSizeChanged(object sender, SizeChangedEventArgs e) => UpdateCapacity();

    private void UpdateCapacity()
    {
        // 分页使用完整的可用宽度，当前组的显示上限只影响按钮排列。
        var next = Math.Max(1, (int)Math.Floor(VisibleItemsHost.ActualWidth / MinimumChipSlotWidth));
        if (_stripCapacity == next) return;
        _stripCapacity = next;
        RefreshStrip(locateSelection: true);
    }

    private void RefreshStrip(bool locateSelection)
    {
        var selected = SelectedIndex();
        if (locateSelection && selected >= 0) _stripPage = selected / _stripCapacity;
        _stripPage = Math.Clamp(_stripPage, 0, Math.Max(0, (_chips.Count - 1) / _stripCapacity));
        var first = _stripPage * _stripCapacity;
        ReplaceChoices(_visibleChoices, first, _stripCapacity);
        // 每增加一颗就收紧单槽的显示上限。末组按实际数量计算，组内仍等宽。
        var visibleCount = _visibleChoices.Count;
        var slotWidthLimit = Math.Clamp(MaximumChipSlotWidth - (visibleCount - 1) * ChipSlotWidthStep,
            CompactChipSlotWidth, MaximumChipSlotWidth);
        VisibleItems.MinWidth = visibleCount * MinimumChipSlotWidth;
        VisibleItems.MaxWidth = visibleCount * slotWidthLimit;
        PreviousGroupButton.IsEnabled = _chips.Count > 0 && _stripPage > 0;
        NextGroupButton.IsEnabled = first + _stripCapacity < _chips.Count;
        PickerToggle.IsEnabled = _chips.Count > 0;
        PositionText.Text = selected >= 0 && SelectedChip is { } chip
            ? $"{chip.Label} / {_chips.Count}"
            : $"— / {_chips.Count}";
    }

    private void ReplaceChoices(ObservableCollection<ChipChoice> target, int first, int count)
    {
        // 只生成可见组的数据项；上千颗时也不会一次创建同量按钮。
        var next = _chips.Skip(first).Take(count).ToArray();
        if (target.Count == next.Length && target.Select(choice => choice.Chip).SequenceEqual(next))
        {
            foreach (var choice in target)
            {
                choice.Palette = ColorService;
                choice.IsCurrent = ReferenceEquals(choice.Chip, SelectedChip);
            }
            return;
        }
        foreach (var choice in target) choice.Dispose();
        target.Clear();
        foreach (var chip in next) target.Add(new ChipChoice(chip, ReferenceEquals(chip, SelectedChip), ColorService));
    }

    private void PreviousGroupClicked(object sender, RoutedEventArgs e) => SelectStripPage(_stripPage - 1);
    private void NextGroupClicked(object sender, RoutedEventArgs e) => SelectStripPage(_stripPage + 1);

    private void SelectStripPage(int page)
    {
        var index = page * _stripCapacity;
        if (index < 0 || index >= _chips.Count) return;
        SelectChip(_chips[index], closePicker: false);
    }

    private void ChipClicked(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is ChipChoice choice)
            SelectChip(choice.Chip, closePicker: ChipPopup.IsOpen);
    }

    private void SelectChip(OperationChipViewModel chip, bool closePicker)
    {
        // SetCurrentValue 保留调用方的双向绑定，选中规则继续由上层 SelectedChip 处理。
        SetCurrentValue(SelectedChipProperty, chip);
        if (ChipClickCommand?.CanExecute(chip) == true) ChipClickCommand.Execute(chip);
        if (closePicker) ClosePicker();
    }

    private void PickerOpened(object sender, EventArgs e)
    {
        ShowColorEditor(false);
        JumpError.Visibility = Visibility.Collapsed;
        JumpInput.Clear();
        LocatePickerSelection();
        RefreshPicker();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (ChipPopup.IsOpen) JumpInput.Focus();
        }));
    }

    private void LocatePickerSelection() => _pickerPage = Math.Max(0, SelectedIndex()) / PickerGroupSize;

    private void RefreshPicker()
    {
        _pickerPage = Math.Clamp(_pickerPage, 0, Math.Max(0, PickerPageCount - 1));
        _updatingRanges = true;
        try { RangeSelector.SelectedIndex = _chips.Count > 0 ? _pickerPage : -1; }
        finally { _updatingRanges = false; }
        ReplaceChoices(_pickerChoices, _pickerPage * PickerGroupSize, PickerGroupSize);
        PreviousPickerGroupButton.IsEnabled = _pickerPage > 0;
        NextPickerGroupButton.IsEnabled = _pickerPage + 1 < PickerPageCount;
    }

    private void PickerRangeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingRanges || RangeSelector.SelectedItem is not ChipRange range) return;
        _pickerPage = range.Page;
        RefreshPicker();
    }

    private void PreviousPickerGroupClicked(object sender, RoutedEventArgs e) { _pickerPage--; RefreshPicker(); }
    private void NextPickerGroupClicked(object sender, RoutedEventArgs e) { _pickerPage++; RefreshPicker(); }

    private void JumpClicked(object sender, RoutedEventArgs e) => JumpToNumber();

    private void JumpInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        JumpToNumber();
        e.Handled = true;
    }

    private void JumpInputTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_initialized) JumpError.Visibility = Visibility.Collapsed;
    }

    private void JumpToNumber()
    {
        var chip = int.TryParse(JumpInput.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? _chips.FirstOrDefault(item => item.Number == number)
            : null;
        if (chip is not null) { SelectChip(chip, closePicker: true); return; }
        JumpError.Text = BarChip.Language.LangService.Instance.Format("UiChipInvalidNumber", _chips.Count);
        JumpError.Visibility = Visibility.Visible;
        JumpInput.Focus();
    }

    private void StripKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !ChipPopup.IsOpen) return;
        if (ColorEditorHost.Visibility == Visibility.Visible)
        {
            if (!_savingColor) ShowColorEditor(false);
            e.Handled = true;
            return;
        }
        ClosePicker();
        e.Handled = true;
    }

    private void ClosePickerClicked(object sender, RoutedEventArgs e) => ClosePicker();

    private void ClosePicker()
    {
        DismissPicker();
        PickerToggle.Focus();
    }

    private void DismissPicker()
    {
        PickerToggle.SetCurrentValue(ToggleButton.IsCheckedProperty, false);
        if (_initialized) ShowColorEditor(false);
    }
    private void StripVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e) { if (!IsVisible) DismissPicker(); }
    private void StripEnabledChanged(object sender, DependencyPropertyChangedEventArgs e) { if (!IsEnabled) DismissPicker(); }

    private sealed record ChipRange(int Page, string Label);

    private void ColorSettingsToggled(object sender, RoutedEventArgs e)
    {
        if (!_initialized) return;
        ColorSettingsPanel.Visibility = ColorSettingsToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (ColorSettingsToggle.IsChecked != true) ShowColorEditor(false);
    }

    private void OpenResultColor(object sender, RoutedEventArgs e)
    {
        if (_savingColor || sender is not FrameworkElement { Tag: string target }) return;
        _colorTarget = Enum.Parse<ChipResultColorState>(target);
        var current = _colorTarget switch
        {
            ChipResultColorState.Ng => ColorService.NgBackground,
            ChipResultColorState.Pass => ColorService.PassBackground,
            _ => ColorService.PendingBackground
        };
        ResultColorPicker.SelectedBrush = ((SolidColorBrush)current).Clone();
        ShowColorEditor(true);
    }

    private void ShowColorEditor(bool visible)
    {
        ColorEditorHost.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        JumpPanel.Visibility = RangePanel.Visibility = PickerItems.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void ResultColorConfirmed(object sender, RoutedEventArgs e)
    {
        if (_savingColor || ResultColorPicker.SelectedBrush is not SolidColorBrush brush) return;
        SetColorSaving(true);
        try
        {
            // 确认时统一保存不透明 RGB。失败时不关闭选择器，用户可以重试当前草稿。
            var color = $"#{brush.Color.R:X2}{brush.Color.G:X2}{brush.Color.B:X2}";
            var saved = await ColorService.SetColorAsync(_colorTarget, color);
            if (saved) ShowColorEditor(false);
            ShowColorNotification(saved ? "UiChipColorsSaved" : "UiChipColorsSaveFailed", saved);
        }
        finally
        {
            SetColorSaving(false);
        }
    }

    private async void RestoreColorDefaultsClicked(object sender, RoutedEventArgs e)
    {
        if (_savingColor) return;
        SetColorSaving(true);
        try
        {
            var restored = await ColorService.RestoreDefaultsAsync();
            if (restored) ShowColorEditor(false);
            ShowColorNotification(restored ? "UiChipDefaultsRestored" : "UiChipColorsSaveFailed", restored);
        }
        finally { SetColorSaving(false); }
    }

    private void SetColorSaving(bool saving)
    {
        _savingColor = saving;
        ColorSettingsPanel.IsEnabled = ColorSettingsToggle.IsEnabled = ResultColorPicker.IsEnabled = !saving;
    }

    private void ResultColorCanceled(object sender, EventArgs e) { if (!_savingColor) ShowColorEditor(false); }

    private static void ShowColorNotification(string key, bool success)
    {
        var message = BarChip.Language.LangService.Instance.GetValue(key);
        if (success) BarChip.Share.Services.GrowlNotificationService.Default.Success(message, waitTime: 5);
        else BarChip.Share.Services.GrowlNotificationService.Default.Warning(message, waitTime: 5);
    }

    /// <summary>结果变化及配色变化只刷新可见项，不重建整根 Bar 的按钮。</summary>
    private sealed class ChipChoice : INotifyPropertyChanged, IDisposable
    {
        private bool _isCurrent;
        private OperationChipColorService _palette;
        public OperationChipViewModel Chip { get; }
        public ChipChoice(OperationChipViewModel chip, bool isCurrent, OperationChipColorService palette)
        {
            Chip = chip; _isCurrent = isCurrent; _palette = palette;
            PropertyChangedEventManager.AddHandler(chip, ColorsChanged, nameof(OperationChipViewModel.Verdict));
            PropertyChangedEventManager.AddHandler(palette, ColorsChanged, nameof(OperationChipColorService.Settings));
        }
        public OperationChipColorService Palette
        {
            get => _palette;
            set
            {
                if (ReferenceEquals(value, _palette)) return;
                PropertyChangedEventManager.RemoveHandler(_palette, ColorsChanged, nameof(OperationChipColorService.Settings));
                _palette = value;
                PropertyChangedEventManager.AddHandler(value, ColorsChanged, nameof(OperationChipColorService.Settings));
                ColorsChanged(this, new PropertyChangedEventArgs(""));
            }
        }
        public Brush Background => Palette.GetBackground(Chip.Verdict);
        public Brush Foreground => Palette.GetForeground(Chip.Verdict);
        public bool UsesThemePending => Palette.Settings.PendingColor is null
            && OperationChipColorService.GetState(Chip.Verdict) == ChipResultColorState.Pending;
        public bool IsCurrent
        {
            get => _isCurrent;
            set
            {
                if (_isCurrent == value) return;
                _isCurrent = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsCurrent)));
            }
        }
        private void ColorsChanged(object? sender, PropertyChangedEventArgs e)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Background)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Foreground)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UsesThemePending)));
        }
        public void Dispose()
        {
            PropertyChangedEventManager.RemoveHandler(Chip, ColorsChanged, nameof(OperationChipViewModel.Verdict));
            PropertyChangedEventManager.RemoveHandler(_palette, ColorsChanged, nameof(OperationChipColorService.Settings));
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
}

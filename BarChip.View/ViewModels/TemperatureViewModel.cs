using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using BarChip.View.Conditions;
using CommunityToolkit.Mvvm.Input;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public partial class TemperatureViewModel : StationPageViewModel
{
    private readonly AppContext _context;
    private TemperatureCondition? _observed, _colorTarget;
    private bool _writing;
    private string _target = "", _lower = "", _upper = "";

    public TemperatureViewModel(AppContext context) : base(context) => _context = context;
    public TemperatureCondition? Parameters => Station?.TemperatureCondition;
    public bool HasStation => Parameters is not null;
    public bool IsControlled => Parameters?.IsControlled == true;
    public bool IsUncontrolled => HasStation && !IsControlled;
    public string TargetTemperature { get => _target; set { if (SetProperty(ref _target, value)) WriteNumbers(); } }
    public string LowerTolerance { get => _lower; set { if (SetProperty(ref _lower, value)) WriteNumbers(); } }
    public string UpperTolerance { get => _upper; set { if (SetProperty(ref _upper, value)) WriteNumbers(); } }
    public string ErrorMessage => Parameters?.GetValidationError() ?? "";
    public bool HasError => ErrorMessage.Length > 0;
    public string RangeSummary => !IsControlled ? "当前工位不控温，已填写的参数保留。"
        : HasError ? "填写有效参数后显示允许温度范围。"
        : $"{Parameters!.TargetTemperature + Parameters.LowerTolerance:0.####} ～ {Parameters.TargetTemperature + Parameters.UpperTolerance:0.####} ℃";
    public string ColorHex => Parameters?.DisplayColor?.ToUpperInvariant() ?? TemperatureCondition.DefaultDisplayColor;
    public Brush DisplayBrush => ColorBrush(ColorHex);
    public Brush PreviewBrush => IsColorPickerOpen && ColorDraft is SolidColorBrush draft
        ? new SolidColorBrush(Color.FromRgb(draft.Color.R, draft.Color.G, draft.Color.B)) : DisplayBrush;
    public bool IsColorPickerOpen
    {
        get;
        set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(PreviewBrush)); }
    }
    public Brush ColorDraft
    {
        get;
        set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(PreviewBrush)); }
    } = ColorBrush(TemperatureCondition.DefaultDisplayColor);

    protected override void OnStationChanged(StationCondition? station)
    {
        CancelColor();
        if (_observed is not null) PropertyChangedEventManager.RemoveHandler(_observed, ParametersChanged, "");
        if (station is not null) station.TemperatureCondition ??= new();
        _observed = Parameters;
        if (_observed is not null) PropertyChangedEventManager.AddHandler(_observed, ParametersChanged, "");
        ReadNumbers();
        RaisePropertyChanged(nameof(Parameters));
        Refresh();
        OpenColorPickerCommand.NotifyCanExecuteChanged();
    }

    private static string Format(double? value) => value?.ToString("G", CultureInfo.CurrentCulture) ?? "";
    private static double? Parse(string value) => double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out var n)
        && double.IsFinite(n) ? n : null;
    private void ReadNumbers()
    {
        _target = Format(Parameters?.TargetTemperature); _lower = Format(Parameters?.LowerTolerance); _upper = Format(Parameters?.UpperTolerance);
        foreach (var name in new[] { nameof(TargetTemperature), nameof(LowerTolerance), nameof(UpperTolerance) }) RaisePropertyChanged(name);
    }
    private void WriteNumbers()
    {
        if (Parameters is null) return;
        _writing = true;
        try { Parameters.TargetTemperature = Parse(_target); Parameters.LowerTolerance = Parse(_lower); Parameters.UpperTolerance = Parse(_upper); }
        finally { _writing = false; }
        Edited();
    }
    private void ParametersChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_writing) return;
        if (e.PropertyName is nameof(TemperatureCondition.TargetTemperature) or nameof(TemperatureCondition.LowerTolerance) or nameof(TemperatureCondition.UpperTolerance)) ReadNumbers();
        Edited();
    }
    private void Edited()
    {
        Refresh();
        if (Station is { } station) _context.NotifyStationConfigurationChanged(station.Id);
    }
    private void Refresh()
    {
        foreach (var name in new[] { nameof(HasStation), nameof(IsControlled), nameof(IsUncontrolled), nameof(ErrorMessage), nameof(HasError),
            nameof(RangeSummary), nameof(ColorHex), nameof(DisplayBrush), nameof(PreviewBrush) }) RaisePropertyChanged(name);
    }
    private static Brush ColorBrush(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
            TemperatureCondition.IsValidColor(color) ? color : TemperatureCondition.DefaultDisplayColor));
        brush.Freeze(); return brush;
    }
    [RelayCommand(CanExecute = nameof(HasStation))]
    private void OpenColorPicker()
    {
        _colorTarget = Parameters;
        ColorDraft = DisplayBrush.Clone();
        IsColorPickerOpen = true;
    }
    [RelayCommand]
    private void ConfirmColor()
    {
        if (IsColorPickerOpen && ReferenceEquals(_colorTarget, Parameters) && _colorTarget is not null && ColorDraft is SolidColorBrush brush)
            _colorTarget.DisplayColor = $"#{brush.Color.R:X2}{brush.Color.G:X2}{brush.Color.B:X2}";
        CancelColor();
    }
    [RelayCommand]
    private void CancelColor() { IsColorPickerOpen = false; _colorTarget = null; }
}

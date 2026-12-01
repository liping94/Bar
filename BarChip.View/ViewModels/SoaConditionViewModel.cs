using System.Collections.ObjectModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using BarChip.Common.Models.Conditions;
using BarChip.Hardware.Abstractions;
using BarChip.Language;
using BarChip.Share.Localization;
using BarChip.Share.Uc;
using BarChip.View.Conditions;
using BarChip.View.Services.Devices;
using BarChip.View.Store;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;
using Instrument.Models;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public sealed partial class SoaConditionViewModel : StationPageViewModel
{
    private readonly HardwareService _hardware;
    // 保留尚未输入完成的文本，随工位切换恢复。移除工位后草稿随配置释放。
    private readonly ConditionalWeakTable<StationCondition, SoaEditorViewModel> _editors = new();

    public SoaConditionViewModel(AppContext context, HardwareService hardware) : base(context)
    {
        _hardware = hardware;
        context.BindHardware(hardware);
        WeakEventManager<HardwareService, EventArgs>.AddHandler(hardware, nameof(hardware.CatalogChanged), OnCatalogChanged);
        WeakEventManager<AppContext, StationConfigurationChangedEventArgs>.AddHandler(context,
            nameof(context.StationConfigurationChanged), OnStationConfigurationChanged);
    }

    public SoaEditorViewModel? Editor { get; private set => SetProperty(ref field, value); }
    public SoaPointViewModel? FocusPoint { get; private set => SetProperty(ref field, value); }

    protected override void OnStationChanged(StationCondition? station)
    {
        FocusPoint = null;
        Editor = station is null ? null : _editors.GetValue(station,
            item => new SoaEditorViewModel(item.SoaCondition, () => Context.NotifyStationConfigurationChanged(item.Id)));
        AddPointCommand.NotifyCanExecuteChanged();
        RefreshRanges();
    }

    private bool CanAddPoint() => Editor?.Settings.NextPointIndex is > 0 and < int.MaxValue;

    [RelayCommand(CanExecute = nameof(CanAddPoint))]
    private void AddPoint()
    {
        if (Editor is not { } editor || !CanAddPoint()) return;
        FocusPoint = editor.AddPoint();
        AddPointCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void DeletePoint(SoaPointViewModel? row)
    {
        if (row is null || Editor is not { } editor || !editor.Points.Contains(row)) return;
        Growl.Ask(new GrowlInfo
        {
            Token = GrowlHost.Token,
            Message = LangService.Instance.Format("SoaDeletePointPrompt", row.Outputs),
            ConfirmStr = LangService.Instance.GetValue("CsvTemplateDelete"),
            CancelStr = LangService.Instance.GetValue("DbCancel"),
            ActionBeforeClose = confirmed =>
            {
                if (confirmed && ReferenceEquals(Editor, editor))
                {
                    if (ReferenceEquals(FocusPoint, row)) FocusPoint = null;
                    editor.RemovePoint(row);
                }
                return true;
            }
        });
    }

    private void OnCatalogChanged(object? sender, EventArgs e) => RefreshRanges();
    private void OnStationConfigurationChanged(object? sender, StationConfigurationChangedEventArgs e)
    {
        if (Station?.Id == e.StationId) RefreshRanges();
    }

    private void RefreshRanges()
    {
        if (Station is not { } station || Editor is not { } editor || Context.IsSynchronizingSourceRanges) return;
        if (Context.SynchronizeSourceRanges(station)) Context.NotifyStationConfigurationChanged(station.Id);
        var binding = station.FindSource(StationSourceRole.SoaOutput)?.Binding;
        var device = SourceRangeSelections.Device(_hardware, binding);
        editor.SetRanges(SourceRangeSelections.Choices(device, binding?.Key ?? "", SourceRangeRole.Current));
    }
}

public sealed class SoaEditorViewModel : LocalizedBindableBase
{
    private readonly Action _changed;
    private readonly ObservableCollection<SoaPointViewModel> _points;
    private readonly SoaNumberField[] _scanFields;
    private bool _settingRanges;

    internal SoaEditorViewModel(SoaCondition settings, Action changed)
    {
        Settings = settings;
        _changed = changed;
        Start = Number("UiStartCurrent", "mA", () => settings.StartCurrent, value => settings.StartCurrent = value);
        End = Number("UiEndCurrent", "mA", () => settings.EndCurrent, value => settings.EndCurrent = value,
            () => Start.Number is { } start && settings.EndCurrent <= start ? "SoaEndAfterStart" : null);
        Step = Number("UiCurrentStep", "mA", () => settings.StepCurrent, value => settings.StepCurrent = value, positive: true);
        ContinuousPeriod = Number("SoaPeriod", "μs", () => settings.ContinuousPeriod, value => settings.ContinuousPeriod = value, positive: true);
        PulseWidth = Number("UiPulseWidth", "μs", () => settings.PulseWidth, value => settings.PulseWidth = value, positive: true);
        PulsePeriod = Number("UiPulseScanPeriod", "μs", () => settings.PulsePeriod, value => settings.PulsePeriod = value,
            () => PulseWidth.Number is { } width && settings.PulsePeriod < width ? "SoaPeriodAtLeastWidth" : null, positive: true);
        LdCurrent = Number("UiLDCurrent", "mA", () => settings.LdCurrent, value => settings.LdCurrent = value);
        EaVoltage = Number("SoaEaVoltage", "V", () => settings.EaVoltage, value => settings.EaVoltage = value, signed: true);
        _scanFields = [Start, End, Step, ContinuousPeriod, PulseWidth, PulsePeriod, LdCurrent, EaVoltage];

        Calculations =
        [
            new("SoaLinearity", settings.Linearity, changed, new(SoaAlgorithm.Ln, "SoaLn"), new(SoaAlgorithm.SeRatio, "Se2/Se1", false)),
            new("SoaKink", settings.Kink, changed, new(SoaAlgorithm.Polynomial, "SoaPolynomial"), new(SoaAlgorithm.Derivative, "SoaDerivative")),
            new("SoaResistance", settings.Resistance, changed, new(SoaAlgorithm.TwoPoint, "UiTwoPointFit"), new(SoaAlgorithm.Linear, "UiLinearFit"))
        ];
        _points = new(settings.Points.Select(point => new SoaPointViewModel(point, changed)));
        Points = new(_points);
        RefreshPreview();
    }

    internal SoaCondition Settings { get; }
    public SoaNumberField Start { get; }
    public SoaNumberField End { get; }
    public SoaNumberField Step { get; }
    public SoaNumberField ContinuousPeriod { get; }
    public SoaNumberField PulseWidth { get; }
    public SoaNumberField PulsePeriod { get; }
    public SoaNumberField LdCurrent { get; }
    public SoaNumberField EaVoltage { get; }
    public IReadOnlyList<SoaCalculationViewModel> Calculations { get; }
    public ReadOnlyObservableCollection<SoaPointViewModel> Points { get; }
    public SoaSweepPreview? Sweep { get; private set => SetProperty(ref field, value); }
    public double? Duty { get; private set => SetProperty(ref field, value); }
    public bool HasTiming => Duty.HasValue;
    public string Count => Sweep?.Count.ToString("N0", CultureInfo.CurrentCulture) ?? "–";
    public bool HasSweep => Sweep is not null;
    [LocalizedProperty] public string PreviewMessage => LangService.Instance.GetValue(!Enabled ? "SoaScanDisabled"
        : Settings.HasValidCurrentSweep() ? "SoaTooManyPoints" : "UiEnterAValidScanRange");
    [LocalizedProperty] public string? TimingText => Duty is not { } duty ? null : IsPulse
        ? LangService.Instance.Format("SoaPulseDuty", duty)
        : LangService.Instance.Format("SoaContinuousTiming", Settings.ContinuousPeriod);

    public bool Enabled
    {
        get => Settings.Enabled;
        set { if (Settings.Enabled != value) { Settings.Enabled = value; ScanChanged(nameof(Enabled)); } }
    }
    public IReadOnlyList<SoaOption<LivTimingMode>> TimingModes { get; } =
        [new(LivTimingMode.Continuous, "UiContinuousScan"), new(LivTimingMode.Pulse, "UiPulseScan")];
    public LivTimingMode TimingMode
    {
        get => Settings.TimingMode;
        set
        {
            if (Settings.TimingMode == value) return;
            Settings.TimingMode = value;
            RaisePropertyChanged(nameof(IsPulse));
            ScanChanged(nameof(TimingMode));
        }
    }
    public bool IsPulse => TimingMode == LivTimingMode.Pulse;

    public IReadOnlyList<SoaOption<bool>> EaModes { get; } = [new(false, "SoaFloating"), new(true, "SoaBiased")];
    public bool EaBiased
    {
        get => Settings.EaBiased;
        set { if (Settings.EaBiased != value) { Settings.EaBiased = value; ScanChanged(nameof(EaBiased)); } }
    }

    public IReadOnlyList<InstrumentRange> CurrentRanges { get; private set; } = [];
    public bool HasRanges => CurrentRanges.Count > 0;
    public InstrumentRange? CurrentRange
    {
        get => Settings.CurrentRange;
        set
        {
            if (_settingRanges || value is null || !CurrentRanges.Contains(value) || value == Settings.CurrentRange) return;
            Settings.CurrentRange = value;
            RaisePropertyChanged(nameof(CurrentRange));
            _changed();
        }
    }

    internal void SetRanges(IReadOnlyList<InstrumentRange> ranges)
    {
        _settingRanges = true;
        try
        {
            if (!CurrentRanges.SequenceEqual(ranges))
            {
                CurrentRanges = ranges;
                RaisePropertyChanged(nameof(CurrentRanges));
                RaisePropertyChanged(nameof(HasRanges));
            }
            RaisePropertyChanged(nameof(CurrentRange));
        }
        finally { _settingRanges = false; }
    }

    internal SoaPointViewModel AddPoint()
    {
        var point = new SoaPointCondition { Index = Settings.NextPointIndex++ };
        Settings.Points.Add(point);
        var row = new SoaPointViewModel(point, _changed);
        _points.Add(row);
        _changed();
        return row;
    }

    internal void RemovePoint(SoaPointViewModel row)
    {
        if (!_points.Remove(row)) return;
        Settings.Points.Remove(row.Point);
        _changed();
    }

    private SoaNumberField Number(string label, string unit, Func<double?> get, Action<double?> set,
        Func<string?>? check = null, bool positive = false, bool signed = false)
        => new(label, unit, get, set, () => ScanChanged(), check, positive, signed, () => Enabled);

    private void ScanChanged(string? property = null)
    {
        if (property is not null) RaisePropertyChanged(property);
        foreach (var field in _scanFields) field.RefreshError();
        RefreshPreview();
        _changed();
    }

    private void RefreshPreview()
    {
        Sweep = Enabled ? SoaSweepPreview.Create(Settings) : null;
        Duty = Enabled && Settings.HasValidTiming() ? IsPulse ? Settings.PulseWidth / Settings.PulsePeriod : 1 : null;
        RaisePropertyChanged(nameof(Count));
        RaisePropertyChanged(nameof(HasSweep));
        RaisePropertyChanged(nameof(HasTiming));
        RaisePropertyChanged(nameof(TimingText));
        RaisePropertyChanged(nameof(PreviewMessage));
    }
}

public sealed record SoaSweepPreview(double Start, double End, double Step, long Count)
{
    internal static SoaSweepPreview? Create(SoaCondition settings)
    {
        if (!settings.HasValidCurrentSweep()) return null;
        var start = settings.StartCurrent!.Value;
        var end = settings.EndCurrent!.Value;
        var step = settings.StepCurrent!.Value;
        var intervals = (end - start) / step;
        if (!double.IsFinite(intervals) || intervals >= 9_007_199_254_740_991d) return null;
        // 修正 0.3 / 0.1 一类极接近整数的浮点误差。实际设备点数仍由执行侧决定。
        var rounded = Math.Round(intervals);
        var whole = Math.Abs(intervals - rounded) <= Math.Min(1e-7, intervals * 9e-16) ? rounded : Math.Floor(intervals);
        return new(start, end, step, (long)whole + 1);
    }
}

public sealed class SoaNumberField(string label, string unit, Func<double?> read, Action<double?> write,
    Action changed, Func<string?>? check = null, bool positive = false, bool signed = false,
    Func<bool>? isActive = null) : LocalizedBindableBase
{
    [LocalizedProperty] public string Label => LangService.Instance.GetValue(label);
    public string Unit { get; } = unit;
    public double? Number => read();
    public string Input
    {
        get;
        set
        {
            if (!SetProperty(ref field, value)) return;
            var parsed = double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out var number);
            write(parsed && double.IsFinite(number) ? number : null);
            RefreshError();
            changed();
        }
    } = read()?.ToString("G", CultureInfo.CurrentCulture) ?? "";

    [LocalizedProperty] public string? Error
    {
        get
        {
            if (isActive?.Invoke() == false) return null;
            var key = Number switch
            {
                null => "IrVrFiniteValue",
                <= 0 when positive => "SoaPositiveValue",
                < 0 when !signed => "SoaNonnegativeValue",
                _ => check?.Invoke()
            };
            return key is null ? null : LangService.Instance.GetValue(key);
        }
    }

    internal void RefreshError() => RaisePropertyChanged(nameof(Error));
}

public sealed class SoaOption<T>(T value, string label, bool localized = true) : LocalizedBindableBase
{
    public T Value { get; } = value;
    [LocalizedProperty] public string Text => localized ? LangService.Instance.GetValue(label) : label;
}

public sealed class SoaCalculationViewModel : LocalizedBindableBase
{
    private readonly SoaCalculationCondition _settings;
    private readonly Action _changed;
    private readonly string _label;

    internal SoaCalculationViewModel(string label, SoaCalculationCondition settings, Action changed, params SoaOption<SoaAlgorithm>[] algorithms)
    {
        _label = label;
        _settings = settings;
        _changed = changed;
        Algorithms = algorithms;
        (CurrentStart, CurrentEnd) = Range("mA", () => settings.CurrentStart, value => settings.CurrentStart = value,
            () => settings.CurrentEnd, value => settings.CurrentEnd = value);
        (PowerStart, PowerEnd) = Range("mW", () => settings.PowerStart, value => settings.PowerStart = value,
            () => settings.PowerEnd, value => settings.PowerEnd = value);
    }

    [LocalizedProperty] public string Title => LangService.Instance.GetValue(_label);
    public IReadOnlyList<SoaOption<SoaAlgorithm>> Algorithms { get; }
    public IReadOnlyList<SoaOption<SoaRangeBasis>> Bases { get; } =
        [new(SoaRangeBasis.Current, "SoaCurrent"), new(SoaRangeBasis.Power, "SoaPower")];
    public SoaAlgorithm Algorithm
    {
        get => _settings.Algorithm;
        set { if (_settings.Algorithm != value) { _settings.Algorithm = value; RaisePropertyChanged(); _changed(); } }
    }
    public SoaRangeBasis Basis
    {
        get => _settings.Basis;
        set
        {
            if (_settings.Basis == value) return;
            _settings.Basis = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(Start));
            RaisePropertyChanged(nameof(End));
            _changed();
        }
    }

    private SoaNumberField CurrentStart { get; }
    private SoaNumberField CurrentEnd { get; }
    private SoaNumberField PowerStart { get; }
    private SoaNumberField PowerEnd { get; }
    public SoaNumberField Start => Basis == SoaRangeBasis.Current ? CurrentStart : PowerStart;
    public SoaNumberField End => Basis == SoaRangeBasis.Current ? CurrentEnd : PowerEnd;

    private (SoaNumberField Start, SoaNumberField End) Range(string unit,
        Func<double?> getStart, Action<double?> setStart, Func<double?> getEnd, Action<double?> setEnd)
    {
        var end = new SoaNumberField("SoaUpperBound", unit, getEnd, setEnd, _changed,
            () => getEnd() <= getStart() ? "SoaUpperAfterLower" : null);
        var start = new SoaNumberField("SoaLowerBound", unit, getStart, setStart, () => { end.RefreshError(); _changed(); });
        return (start, end);
    }
}

public sealed class SoaPointViewModel(SoaPointCondition point, Action changed)
{
    internal SoaPointCondition Point { get; } = point;
    public string Outputs => $"Po{Point.Index} / Vf{Point.Index} / Im{Point.Index}";
    public SoaNumberField Current { get; } = new("SoaSpecifiedCurrent", "mA", () => point.Current, value => point.Current = value, changed);
}

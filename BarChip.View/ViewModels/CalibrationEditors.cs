using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using BarChip.Common.Models;
using BarChip.View.Conditions;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public sealed class CalibrationNumber : BindableBase
{
    private string _text, _original;
    private readonly Action _changed;
    internal CalibrationNumber(string key, string labelKey, string unit, double? value, bool optional, Action changed)
    {
        Key = key; LabelKey = labelKey; Unit = unit; Optional = optional; _changed = changed;
        _text = _original = Format(value);
    }
    public string Key { get; }
    public string LabelKey { get; }
    public string Unit { get; }
    public bool Optional { get; }
    public bool IsEnabled { get; internal set => SetProperty(ref field, value); } = true;
    public string Text
    {
        get => _text;
        set { if (SetProperty(ref _text, value)) { RaisePropertyChanged(nameof(IsInvalid)); _changed(); } }
    }
    public double? Value => double.TryParse(Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value)
        && double.IsFinite(value) ? value : null;
    public bool IsInvalid => !(Optional && string.IsNullOrWhiteSpace(Text)) && Value is null;
    public bool IsDirty => Text != _original;
    internal void Accept(double? value) { _original = Format(value); Text = _original; }
    internal static string Format(double? value) => value?.ToString("G", CultureInfo.CurrentCulture) ?? "";
}

public sealed record CalibrationMeasurement(string LabelKey, string Unit, CalibrationNumber Measured,
    CalibrationNumber Standard, CalibrationNumber Coefficient);

public sealed class CalibrationWavelengthEditor : BindableBase
{
    internal CalibrationWavelengthEditor(ConditionBaseItem point, int ordinal, double value, Action changed)
    {
        Point = point; PointId = point.PointId; Ordinal = ordinal;
        Offset = new(point.PointId.ToString("N"), "CalWavelengthOffsets", "nm", value, false, changed);
    }
    public ConditionBaseItem Point { get; private set; }
    public Guid PointId { get; }
    public int Ordinal { get; private set => SetProperty(ref field, value); }
    public string Name => Point.Name ?? "";
    public string ConditionText => Point is CustomConditionItem single
        ? (Point is SingleConditionWithIth { IthEnable: true } ? "Ith + " : "") + single.Value.ToString("G", CultureInfo.CurrentCulture)
            + (Point.AddFunItem?.AddMode == BarChip.Common.Enums.FuncAddMode.SpecifiedPower ? " mW" : " mA")
        : "";
    public CalibrationNumber Offset { get; }
    internal void Refresh(ConditionBaseItem point, int ordinal)
    {
        Point = point; Ordinal = ordinal; RaisePropertyChanged(nameof(Name)); RaisePropertyChanged(nameof(ConditionText));
    }
}

/// <summary>Uncommitted text stays separate from the saved station configuration.</summary>
public sealed class CalibrationStationEditor : BindableBase, IDisposable
{
    private readonly Action _changed;
    private readonly Dictionary<string, CalibrationNumber> _numbers = new();
    private CalibrationCondition _saved;
    private bool _loading;
    private CalibrationMode _mode;
    private CalibrationCoupling _coupling;
    private ObservableCollection<ConditionBaseItem>? _spectralPoints;
    private readonly List<ConditionBaseItem> _observedPoints = new();
    private bool _syncingPoints;
    private int _chartRevision;

    public CalibrationStationEditor(StationCondition station, Action changed)
    {
        Station = station; _changed = changed;
        _saved = (station.Calibration ??= new()).Clone(); _mode = _saved.Mode; _coupling = _saved.Coupling;
        foreach (var (prefix, label, unit) in new[] { ("Front", "CalFrontPower", "mW"), ("Back", "CalBackPower", "mW"), ("Voltage", "CalVoltage", "V") })
        {
            var coefficient = Add(prefix + "Coefficient", label, "", false); Coefficients.Add(coefficient);
            Measurements.Add(new(label, unit, Add(prefix + "Measured", label, unit, true), Add(prefix + "Standard", label, unit, true), coefficient));
        }
        Offsets.Add(Add("ThresholdOffset", "CalThresholdOffset", "", false));
        Offsets.Add(Add("ResistanceOffset", "CalResistanceOffset", "", false));
        foreach (var (key, label, unit) in new[]
        {
            ("Current", "CalCurrent", "mA"), ("ContinuousPeriod", "CalContinuousPeriod", "μs"),
            ("BufferTime", "CalBufferTime", "ms"), ("PulseWidth", "CalPulseWidth", "μs"),
            ("PulsePeriod", "CalPulsePeriod", "μs"), ("SamplingDelay", "CalSamplingDelay", "μs"),
            ("IntegrationTime", "CalIntegrationTime", "μs")
        }) Conditions.Add(Add(key, label, unit, false));
        UpdateModeFields();
        RefreshSpectralPoints();
        if (Station.Info is not null) PropertyChangedEventManager.AddHandler(Station.Info, InfoChanged, "");
    }

    public StationCondition Station { get; }
    public Guid Id => Station.Id;
    public string Name => Station.Info?.Description ?? Station.Info?.Prefix ?? Id.ToString("N")[..8];
    public string Prefix => Station.Info?.Prefix ?? "";
    public ObservableCollection<CalibrationMeasurement> Measurements { get; } = new();
    public ObservableCollection<CalibrationNumber> Coefficients { get; } = new();
    public ObservableCollection<CalibrationNumber> Offsets { get; } = new();
    public ObservableCollection<CalibrationWavelengthEditor> Wavelengths { get; } = new();
    public ObservableCollection<CalibrationNumber> Conditions { get; } = new();
    public ObservableCollection<CalibrationNumber> ActiveConditions { get; } = new();
    public bool HasWavelengths => Wavelengths.Count > 0;
    public int ChartRevision => _chartRevision;
    public string this[int index] => index >= 0 && index < Wavelengths.Count
        ? _saved.WavelengthOffsets.GetValueOrDefault(Wavelengths[index].PointId).ToString("F2", CultureInfo.CurrentCulture) : "—";
    public CalibrationNumber Current => _numbers["Current"];
    public CalibrationNumber Number(string key) => _numbers[key];
    public CalibrationCondition Saved => _saved;
    public CalibrationMode Mode
    {
        get => _mode;
        set { if (SetProperty(ref _mode, value)) { RaisePropertyChanged(nameof(IsContinuous)); RaisePropertyChanged(nameof(IsPulse)); UpdateModeFields(); InvalidateReadings(); Changed(); } }
    }
    public bool IsContinuous => Mode == CalibrationMode.Continuous;
    public bool IsPulse => Mode == CalibrationMode.Pulse;
    public CalibrationCoupling Coupling
    {
        get => _coupling;
        set { if (SetProperty(ref _coupling, value)) { InvalidateReadings(); Changed(); } }
    }
    public bool IsDirty => _mode != _saved.Mode || _coupling != _saved.Coupling || _numbers.Values.Any(n => n.IsDirty) || Wavelengths.Any(w => w.Offset.IsDirty);
    public string StatusKey => IsDirty ? "CalDirty" : _saved.SavedAt.HasValue ? "CalSaved" : "CalPending";
    public double? MaximumDeviation
    {
        get
        {
            var values = new[] { Deviation(_saved.FrontMeasured, _saved.FrontStandard, _saved.FrontCoefficient),
                Deviation(_saved.BackMeasured, _saved.BackStandard, _saved.BackCoefficient),
                Deviation(_saved.VoltageMeasured, _saved.VoltageStandard, _saved.VoltageCoefficient) }
                .Where(n => n.HasValue).Select(n => n!.Value).ToArray();
            return values.Length == 0 ? null : values.OrderByDescending(Math.Abs).First();
        }
    }
    public string DeviationText => MaximumDeviation?.ToString("+0.00%;−0.00%;0.00%", CultureInfo.CurrentCulture) ?? "—";
    private static double? Deviation(double? measured, double? standard, double coefficient)
    {
        if (measured is not > 0 || standard is not > 0) return null;
        var value = measured.Value * coefficient / standard.Value - 1;
        return double.IsFinite(value) ? value : null;
    }
    private CalibrationNumber Add(string key, string label, string unit, bool optional)
    {
        var number = new CalibrationNumber(key, label, unit, (double?)typeof(CalibrationCondition).GetProperty(key)!.GetValue(_saved), optional, () => NumberChanged(key));
        _numbers.Add(key, number); return number;
    }
    private void NumberChanged(string key)
    {
        if (_loading) return;
        if (Conditions.Any(n => n.Key == key)) InvalidateReadings();
        Changed();
    }
    private void InvalidateReadings()
    {
        if (_loading) return;
        _loading = true;
        try { foreach (var item in Measurements) item.Measured.Text = ""; }
        finally { _loading = false; }
    }
    private void UpdateModeFields()
    {
        Number("ContinuousPeriod").IsEnabled = Number("BufferTime").IsEnabled = IsContinuous;
        Number("PulseWidth").IsEnabled = Number("PulsePeriod").IsEnabled = IsPulse;
        ActiveConditions.Clear();
        foreach (var number in Conditions.Where(n => n.IsEnabled)) ActiveConditions.Add(number);
    }
    private void Changed()
    {
        if (_loading) return;
        RaisePropertyChanged(nameof(IsDirty)); RaisePropertyChanged(nameof(StatusKey));
        _chartRevision++; RaisePropertyChanged(nameof(ChartRevision)); _changed();
    }
    private void InfoChanged(object? sender, PropertyChangedEventArgs e)
    {
        RaisePropertyChanged(nameof(Name)); RaisePropertyChanged(nameof(Prefix)); _changed();
    }
    public string? Validate(bool requireMeasurements = false)
    {
        if (_numbers.Values.Any(n => n.IsEnabled && n.IsInvalid) || Wavelengths.Any(w => w.Offset.IsInvalid)) return "CalInvalidNumber";
        if (!Enum.IsDefined(typeof(CalibrationMode), Mode) || !Enum.IsDefined(typeof(CalibrationCoupling), Coupling)) return "CalInvalidNumber";
        foreach (var item in Measurements)
        {
            if (item.Coefficient.Value is not > 0 || item.Measured.Value is <= 0 || item.Standard.Value is <= 0) return "CalPositiveRequired";
            if (requireMeasurements && (item.Measured.Value is null || item.Standard.Value is null)) return "CalMissingMeasurement";
        }
        if (ActiveConditions.Any(n => n.Value is < 0)) return "CalPositiveRequired";
        if (Number("IntegrationTime").Value is not > 0 || (IsContinuous && Number("ContinuousPeriod").Value is not > 0) ||
            (IsPulse && (Number("PulseWidth").Value is not > 0 || Number("PulsePeriod").Value is not > 0))) return "CalPositiveRequired";
        if (IsPulse && Number("PulseWidth").Value >= Number("PulsePeriod").Value) return "CalPulseRange";
        return null;
    }
    public string? Generate()
    {
        var error = Validate(true); if (error is not null) return error;
        var values = Measurements.Select(m => m.Standard.Value!.Value / m.Measured.Value!.Value).ToArray();
        if (values.Any(v => !double.IsFinite(v) || v <= 0)) return "CalInvalidNumber";
        for (var i = 0; i < values.Length; i++) Measurements[i].Coefficient.Text = CalibrationNumber.Format(values[i]);
        return null;
    }
    public CalibrationCondition Snapshot()
    {
        var copy = _saved.Clone();
        foreach (var pair in _numbers.Where(p => p.Value.IsEnabled))
            typeof(CalibrationCondition).GetProperty(pair.Key)!.SetValue(copy, pair.Value.Value);
        copy.WavelengthOffsets = Wavelengths.ToDictionary(w => w.PointId, w => w.Offset.Value!.Value);
        copy.Mode = Mode; copy.Coupling = Coupling; return copy;
    }
    public void Accept(CalibrationCondition value)
    {
        _loading = true;
        try
        {
            _saved = value.Clone(); _mode = value.Mode; _coupling = value.Coupling;
            UpdateModeFields();
            foreach (var pair in _numbers) pair.Value.Accept((double?)typeof(CalibrationCondition).GetProperty(pair.Key)!.GetValue(value));
            foreach (var point in Wavelengths) point.Offset.Accept(value.WavelengthOffsets.GetValueOrDefault(point.PointId));
        }
        finally { _loading = false; }
        foreach (var property in new[] { nameof(Saved), nameof(Mode), nameof(Coupling), nameof(IsContinuous), nameof(IsPulse), nameof(MaximumDeviation), nameof(DeviationText), "Item[]" }) RaisePropertyChanged(property);
        Changed();
    }
    public void Revert() => Accept(_saved);

    public void RefreshSpectralPoints()
    {
        if (_syncingPoints) return;
        _syncingPoints = true;
        try
        {
            Station.SpectralCondition?.NormalizePointIds();
            var source = Station.SpectralCondition?.ConditionItems;
            if (!ReferenceEquals(_spectralPoints, source))
            {
                if (_spectralPoints is not null) CollectionChangedEventManager.RemoveHandler(_spectralPoints, SpectralPointsChanged);
                _spectralPoints = source;
                if (_spectralPoints is not null) CollectionChangedEventManager.AddHandler(_spectralPoints, SpectralPointsChanged);
            }
            foreach (var point in _observedPoints) PropertyChangedEventManager.RemoveHandler(point, SpectralPointChanged, "");
            _observedPoints.Clear();
            var points = _spectralPoints?.ToArray() ?? Array.Empty<ConditionBaseItem>();
            _saved.NormalizeWavelengthOffsets(points); Station.Calibration.NormalizeWavelengthOffsets(points);
            foreach (var removed in Wavelengths.Where(w => !points.Any(p => p.PointId == w.PointId)).ToArray()) Wavelengths.Remove(removed);
            for (var i = 0; i < points.Length; i++)
            {
                var point = points[i];
                var item = Wavelengths.FirstOrDefault(w => w.PointId == point.PointId);
                if (item is null) Wavelengths.Insert(i, item = new(point, i + 1, _saved.WavelengthOffsets.GetValueOrDefault(point.PointId), Changed));
                else if (Wavelengths.IndexOf(item) != i) Wavelengths.Move(Wavelengths.IndexOf(item), i);
                item.Refresh(point, i + 1);
                _observedPoints.Add(point); PropertyChangedEventManager.AddHandler(point, SpectralPointChanged, "");
            }
            RaisePropertyChanged(nameof(HasWavelengths)); RaisePropertyChanged("Item[]");
        }
        finally { _syncingPoints = false; }
        Changed();
    }
    private void SpectralPointsChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshSpectralPoints();
    private void SpectralPointChanged(object? sender, PropertyChangedEventArgs e) => RefreshSpectralPoints();
    public void Dispose()
    {
        if (Station.Info is not null) PropertyChangedEventManager.RemoveHandler(Station.Info, InfoChanged, "");
        if (_spectralPoints is not null) CollectionChangedEventManager.RemoveHandler(_spectralPoints, SpectralPointsChanged);
        foreach (var point in _observedPoints) PropertyChangedEventManager.RemoveHandler(point, SpectralPointChanged, "");
    }
}

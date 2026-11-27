using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using BarChip.Common.Models.Conditions;
using BarChip.Hardware.Abstractions;
using BarChip.Language;
using BarChip.Share.Localization;
using BarChip.View.Conditions;
using BarChip.View.Services.Devices;
using BarChip.View.Store;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;
using Instrument.Models;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>工位的两个扫描编辑器和一个可筛选的定点列表。</summary>
public sealed partial class IrVrConditionViewModel : StationPageViewModel
{
    private readonly AppContext _context;
    private readonly HardwareService _hardware;
    private readonly ObservableCollection<IrVrPointViewModel> _rows = [];
    private IrVrTestType? _filter;
    private IrVrPointViewModel? _editingPoint;
    private bool _refreshingRanges;

    public IrVrConditionViewModel(AppContext context, HardwareService hardware) : base(context)
    {
        _context = context;
        _hardware = hardware;
        Points = CollectionViewSource.GetDefaultView(_rows);
        Points.Filter = item => item is IrVrPointViewModel row && (_filter is null || row.Point.Type == _filter);
        context.BindHardware(hardware);
        WeakEventManager<HardwareService, EventArgs>.AddHandler(hardware, nameof(hardware.CatalogChanged), OnCatalogChanged);
        WeakEventManager<AppContext, StationConfigurationChangedEventArgs>.AddHandler(context,
            nameof(context.StationConfigurationChanged), OnStationConfigurationChanged);
    }

    private IrVrCondition? Condition => Station?.IrVrCondition;
    public bool HasStation => Station is not null;
    public ICollectionView Points { get; }
    public IrVrScanViewModel? IrScan { get; private set; }
    public IrVrScanViewModel? VrScan { get; private set; }
    public bool ShowAll => _filter is null;
    public bool ShowIr => _filter == IrVrTestType.Ir;
    public bool ShowVr => _filter == IrVrTestType.Vr;
    public int AllCount => _rows.Count;
    public int IrCount => _rows.Count(row => row.Point.Type == IrVrTestType.Ir);
    public int VrCount => AllCount - IrCount;

    public IReadOnlyList<StationDeviceBinding> SourceDevices { get; private set; } = [];
    public bool HasSourceChoice => SourceDevices.Count > 1;
    public string? SourceDeviceKey
    {
        get => Condition?.SourceDeviceKey;
        set
        {
            if (_refreshingRanges || Condition is not { } condition || value is null || value == condition.SourceDeviceKey
                || !SourceDevices.Any(device => device.Key == value)) return;
            condition.SourceDeviceKey = value;
            NotifyChanged();
        }
    }

    public bool IsPointEditorOpen
    {
        get;
        set
        {
            if (SetProperty(ref field, value) && !value) _editingPoint = null;
        }
    }
    [LocalizedProperty]
    public string PointEditorTitle => LangService.Instance.GetValue(_editingPoint is null ? "IrVrNewPoint" : "IrVrEditPoint");
    [LocalizedProperty]
    public string PointEditorSubmit => LangService.Instance.GetValue(_editingPoint is null ? "UiAdd" : "UiSaveChanges");

    public IReadOnlyList<IrVrTestType> PointTypes { get; } = [IrVrTestType.Ir, IrVrTestType.Vr];
    public IrVrTestType DraftType
    {
        get;
        set
        {
            if (!SetProperty(ref field, value)) return;
            if (_editingPoint is null) DraftName = NextName(value);
            RaisePropertyChanged(nameof(DraftUnit));
            RaisePropertyChanged(nameof(DraftValueLabel));
            RaisePropertyChanged(nameof(DraftNameError));
        }
    }
    public string DraftUnit => DraftType == IrVrTestType.Ir ? "V" : "μA";
    [LocalizedProperty]
    public string DraftValueLabel => LangService.Instance.GetValue(DraftType == IrVrTestType.Ir
        ? "IrVrSpecifiedVoltage" : "IrVrSpecifiedCurrent");
    public string DraftName
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                RaisePropertyChanged(nameof(DraftNameError));
        }
    } = "";
    public string DraftValue
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                RaisePropertyChanged(nameof(DraftValueError));
        }
    } = "";
    public string DraftIndex
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                RaisePropertyChanged(nameof(DraftIndexError));
        }
    } = "";
    private bool CheckDraft { get; set; }
    private int MaxDraftIndex => _rows.Count + (_editingPoint is null ? 1 : 0);
    [LocalizedProperty]
    public string? DraftNameError => CheckDraft ? GetNameError(DraftType, DraftName, _editingPoint?.Point) : null;
    [LocalizedProperty]
    public string? DraftValueError => CheckDraft && !TryGetDraftValue(out _)
        ? LangService.Instance.GetValue("IrVrFiniteValue") : null;
    [LocalizedProperty]
    public string? DraftIndexError => CheckDraft && !TryGetDraftPosition(out _)
        ? LangService.Instance.Format("IrVrPointIndexRange", MaxDraftIndex) : null;

    protected override void OnStationChanged(StationCondition? station)
    {
        IsPointEditorOpen = false;
        NotifyDraftErrors(false);
        IrScan?.Detach();
        VrScan?.Detach();
        IrScan = null;
        VrScan = null;
        _rows.Clear();
        if (station?.IrVrCondition is { } condition)
        {
            IrScan = new IrVrScanViewModel(IrVrTestType.Ir, condition.IrScan, NotifyChanged);
            VrScan = new IrVrScanViewModel(IrVrTestType.Vr, condition.VrScan, NotifyChanged);
            foreach (var point in condition.Points) _rows.Add(new IrVrPointViewModel(point));
        }
        RaisePropertyChanged(nameof(HasStation));
        RaisePropertyChanged(nameof(IrScan));
        RaisePropertyChanged(nameof(VrScan));
        RefreshRanges();
        NotifyPointsChanged();
    }

    public override void OnNavigatedFrom(NavigationContext navigationContext) => IsPointEditorOpen = false;

    [RelayCommand]
    private void FilterPoints(IrVrTestType? type)
    {
        if (_filter == type) return;
        _filter = type;
        IsPointEditorOpen = false;
        Points.Refresh();
        RaisePropertyChanged(nameof(ShowAll));
        RaisePropertyChanged(nameof(ShowIr));
        RaisePropertyChanged(nameof(ShowVr));
        NotifyPointsChanged();
    }

    [RelayCommand]
    private void OpenAdd()
    {
        if (Condition is null) return;
        if (IsPointEditorOpen && _editingPoint is null)
        {
            IsPointEditorOpen = false;
            return;
        }
        OpenPointEditor(null);
    }

    [RelayCommand]
    private void EditPoint(IrVrPointViewModel? row)
    {
        if (row is not null && _rows.Contains(row)) OpenPointEditor(row);
    }

    private void OpenPointEditor(IrVrPointViewModel? row)
    {
        NotifyDraftErrors(false);
        _editingPoint = row;
        DraftType = row?.Point.Type ?? _filter ?? IrVrTestType.Ir;
        DraftIndex = (row?.Index ?? MaxDraftIndex).ToString(CultureInfo.CurrentCulture);
        DraftName = row?.Name ?? NextName(DraftType);
        DraftValue = row?.Point.Value.ToString("R", CultureInfo.CurrentCulture) ?? "";
        RaisePropertyChanged(nameof(PointEditorTitle));
        RaisePropertyChanged(nameof(PointEditorSubmit));
        IsPointEditorOpen = true;
    }

    [RelayCommand]
    private void CancelPointEdit() => IsPointEditorOpen = false;

    [RelayCommand]
    private void SavePoint()
    {
        if (!IsPointEditorOpen || Condition is not { } condition) return;
        NotifyDraftErrors(true);
        if (DraftNameError is not null || !TryGetDraftValue(out var value) || !TryGetDraftPosition(out var position)) return;

        var row = _editingPoint;
        if (row is null)
        {
            var point = new IrVrPointCondition { Type = DraftType, Name = DraftName.Trim(), Value = value };
            condition.Points.Insert(position, point);
            row = new IrVrPointViewModel(point);
            _rows.Insert(position, row);
        }
        else
        {
            var previousPosition = _rows.IndexOf(row);
            if (previousPosition < 0)
            {
                IsPointEditorOpen = false;
                return;
            }
            var typeChanged = row.Point.Type != DraftType;
            row.Point.Type = DraftType;
            row.Point.Name = DraftName.Trim();
            row.Point.Value = value;
            row.RefreshPoint();

            // 更新筛选结果后再移动集合，确保改了类型的定点也能按新索引移动。
            if (typeChanged && _filter.HasValue) FilterPoints(DraftType);
            if (previousPosition != position)
            {
                condition.Points.Move(previousPosition, position);
                _rows.Move(previousPosition, position);
            }
        }

        IsPointEditorOpen = false;
        if (_filter.HasValue) FilterPoints(row.Point.Type);
        Points.MoveCurrentTo(row);
        NotifyPointsChanged();
        NotifyChanged();
    }

    [RelayCommand]
    private void DeletePoint(IrVrPointViewModel? row)
    {
        if (row is null || Condition is not { } condition || !_rows.Contains(row)) return;
        Growl.Ask(new GrowlInfo
        {
            Token = "HomePage",
            Message = LangService.Instance.Format("IrVrDeletePointPrompt", row.Name),
            ConfirmStr = LangService.Instance.GetValue("CsvTemplateDelete"),
            CancelStr = LangService.Instance.GetValue("DbCancel"),
            ActionBeforeClose = confirmed =>
            {
                // 从确认发起时的工位删除，切换工位后旧确认不会影响新列表。
                if (confirmed && ReferenceEquals(Condition, condition) && _rows.Remove(row))
                {
                    condition.Points.Remove(row.Point);
                    if (ReferenceEquals(_editingPoint, row)) IsPointEditorOpen = false;
                    NotifyPointsChanged();
                    NotifyChanged();
                }
                return true;
            }
        });
    }

    [RelayCommand]
    private void MoveUp(IrVrPointViewModel? row) => Move(row, -1);

    [RelayCommand]
    private void MoveDown(IrVrPointViewModel? row) => Move(row, 1);

    private void Move(IrVrPointViewModel? row, int direction)
    {
        if (row is null || Condition is not { } condition) return;
        var visible = Points.Cast<IrVrPointViewModel>().ToList();
        int position = visible.IndexOf(row), neighbor = position + direction;
        if (position < 0 || neighbor < 0 || neighbor >= visible.Count) return;
        int from = _rows.IndexOf(row), to = _rows.IndexOf(visible[neighbor]);
        // 只交换可见的两个点，筛选隐藏的另一类点继续占用原位置。
        condition.Points.Move(from, to);
        if (Math.Abs(from - to) > 1) condition.Points.Move(to - direction, from);
        _rows.Move(from, to);
        if (Math.Abs(from - to) > 1) _rows.Move(to - direction, from);
        Points.MoveCurrentTo(row);
        NotifyPointsChanged();
        NotifyChanged();
    }

    private void NotifyPointsChanged()
    {
        // 索引代表当前工位的全量顺序，筛选仅改变所见的行。
        for (var position = 0; position < _rows.Count; position++) _rows[position].Index = position + 1;
        RaisePropertyChanged(nameof(AllCount));
        RaisePropertyChanged(nameof(IrCount));
        RaisePropertyChanged(nameof(VrCount));
        IrVrPointViewModel? previous = null;
        foreach (var row in Points.Cast<IrVrPointViewModel>())
        {
            row.CanMoveUp = previous is not null;
            row.CanMoveDown = false;
            if (previous is not null) previous.CanMoveDown = true;
            previous = row;
        }
        if (IsPointEditorOpen)
        {
            RaisePropertyChanged(nameof(DraftIndexError));
            RaisePropertyChanged(nameof(DraftNameError));
        }
    }

    private void NotifyDraftErrors(bool enabled)
    {
        CheckDraft = enabled;
        RaisePropertyChanged(nameof(DraftNameError));
        RaisePropertyChanged(nameof(DraftValueError));
        RaisePropertyChanged(nameof(DraftIndexError));
    }

    private bool TryGetDraftPosition(out int position)
    {
        var parsed = int.TryParse(DraftIndex, NumberStyles.Integer, CultureInfo.CurrentCulture, out var index);
        position = parsed && index >= 1 && index <= MaxDraftIndex ? index - 1 : -1;
        return position >= 0;
    }

    private bool TryGetDraftValue(out double value)
        => double.TryParse(DraftValue, NumberStyles.Float, CultureInfo.CurrentCulture, out value) && double.IsFinite(value);

    private string NextName(IrVrTestType type)
    {
        var index = 1;
        while (Condition?.HasPointName(type, $"{type}{index}") == true) index++;
        return $"{type}{index}";
    }

    private string? GetNameError(IrVrTestType type, string? name, IrVrPointCondition? except)
    {
        if (string.IsNullOrWhiteSpace(name)) return LangService.Instance.GetValue("IrVrPointNameRequired");
        return Condition?.HasPointName(type, name, except) == true ? LangService.Instance.GetValue("IrVrPointNameDuplicate") : null;
    }

    private void NotifyChanged()
    {
        if (Station is { } station) _context.NotifyStationConfigurationChanged(station.Id);
    }

    private void OnCatalogChanged(object? sender, EventArgs e) => RefreshRanges();

    private void OnStationConfigurationChanged(object? sender, StationConfigurationChangedEventArgs e)
    {
        if (Station?.Id == e.StationId) RefreshRanges();
    }

    private void RefreshRanges()
    {
        if (_refreshingRanges || _context.IsSynchronizingSourceRanges) return;
        _refreshingRanges = true;
        try
        {
            if (_context.SynchronizeSourceRanges(Station)) NotifyChanged();
            SourceDevices = Station?.Info?.DeviceBindings.Where(binding => binding.Kind == StationDeviceKinds.SourceMeter).ToArray() ?? [];
            RaisePropertyChanged(nameof(SourceDevices));
            RaisePropertyChanged(nameof(HasSourceChoice));
            RaisePropertyChanged(nameof(SourceDeviceKey));

            var key = SourceDeviceKey ?? "smu1";
            var device = SourceRangeSelections.Device(_hardware, Station, key);
            var current = SourceRangeSelections.Choices(device, key, SourceRangeRole.Current);
            var voltage = SourceRangeSelections.Choices(device, key, SourceRangeRole.Voltage);
            IrScan?.SetRanges(current, []);
            VrScan?.SetRanges(current, voltage);
        }
        finally { _refreshingRanges = false; }
    }
}

public sealed class IrVrPointViewModel(IrVrPointCondition point) : LocalizedBindableBase
{
    internal IrVrPointCondition Point { get; } = point;
    public int Index { get; internal set => SetProperty(ref field, value); }
    public string Name => Point.Name ?? "";
    public string Setpoint => $"{Point.Value:G} {(Point.Type == IrVrTestType.Ir ? "V" : "μA")}";
    [LocalizedProperty]
    public string Measurement => LangService.Instance.GetValue(Point.Type == IrVrTestType.Ir ? "IrVrMeasureIr" : "IrVrMeasureVr");
    public bool CanMoveUp { get; internal set => SetProperty(ref field, value); }
    public bool CanMoveDown { get; internal set => SetProperty(ref field, value); }

    internal void RefreshPoint()
    {
        RaisePropertyChanged(nameof(Name));
        RaisePropertyChanged(nameof(Measurement));
        RaisePropertyChanged(nameof(Setpoint));
    }
}

public sealed class IrVrScanViewModel : LocalizedBindableBase
{
    private readonly Action _changed;
    private bool _updatingRanges;
    private IReadOnlyList<InstrumentRange> _current = [];
    private IReadOnlyList<InstrumentRange> _voltage = [];

    public IrVrScanViewModel(IrVrTestType type, IrVrScanCondition settings, Action changed)
    {
        IsVoltageScan = type == IrVrTestType.Ir;
        Settings = settings;
        _changed = changed;
        Settings.PropertyChanged += OnSettingsChanged;
    }

    public IrVrScanCondition Settings { get; }
    private bool IsVoltageScan { get; }
    public bool HasVoltageRange => !IsVoltageScan;
    [LocalizedProperty]
    public string Title => LangService.Instance.GetValue(IsVoltageScan ? "IrVrIrScanTitle" : "IrVrVrScanTitle");
    [LocalizedProperty]
    public string AxisTitle => LangService.Instance.GetValue(IsVoltageScan ? "IrVrVoltageLimits" : "IrVrCurrentLimits");
    [LocalizedProperty]
    public string? StepError => Settings.IsStepValid ? null : LangService.Instance.GetValue("IrVrStepDirectionError");
    public IReadOnlyList<InstrumentRange> CurrentRanges => _current;
    public IReadOnlyList<InstrumentRange> VoltageRanges => _voltage;
    public InstrumentRange? SelectedCurrentRange
    {
        get => Match(_current, Settings.CurrentRange);
        set { if (!_updatingRanges && value is not null && _current.Contains(value)) Settings.CurrentRange = value; }
    }
    public InstrumentRange? SelectedVoltageRange
    {
        get => Match(_voltage, Settings.VoltageRange);
        set { if (!_updatingRanges && value is not null && _voltage.Contains(value)) Settings.VoltageRange = value; }
    }

    private static InstrumentRange? Match(IReadOnlyList<InstrumentRange> available, InstrumentRange? selection)
        => selection is null ? null : available.FirstOrDefault(range => SourceRangeSelections.Matches(selection, range));

    internal void SetRanges(IReadOnlyList<InstrumentRange> current, IReadOnlyList<InstrumentRange> voltage)
    {
        _updatingRanges = true;
        try
        {
            if (!_current.SequenceEqual(current)) { _current = current; RaisePropertyChanged(nameof(CurrentRanges)); }
            if (!_voltage.SequenceEqual(voltage)) { _voltage = voltage; RaisePropertyChanged(nameof(VoltageRanges)); }
            RaisePropertyChanged(nameof(SelectedCurrentRange));
            RaisePropertyChanged(nameof(SelectedVoltageRange));
        }
        finally { _updatingRanges = false; }
    }

    internal void Detach() => Settings.PropertyChanged -= OnSettingsChanged;

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IrVrScanCondition.Enabled) or nameof(IrVrScanCondition.Step)
            or nameof(IrVrScanCondition.Start) or nameof(IrVrScanCondition.End))
            RaisePropertyChanged(nameof(StepError));
        _changed();
    }
}

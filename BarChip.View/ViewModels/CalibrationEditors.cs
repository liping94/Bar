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
    /// <summary>
    /// 初始化 CalibrationNumber 实例。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="labelKey">显示标签键。</param>
    /// <param name="unit">数值单位。</param>
    /// <param name="value">待处理的值。</param>
    /// <param name="optional">是否为可选项。</param>
    /// <param name="changed">状态变化后的回调。</param>
    internal CalibrationNumber(string key, string labelKey, string unit, double? value, bool optional, Action changed)
    {
        Key = key; LabelKey = labelKey; Unit = unit; Optional = optional; _changed = changed;
        _text = _original = Format(value);
    }
    /// <summary>
    /// 用于查找或绑定的键。
    /// </summary>
    public string Key { get; }
    /// <summary>
    /// 显示标签键。
    /// </summary>
    public string LabelKey { get; }
    /// <summary>
    /// 数值单位。
    /// </summary>
    public string Unit { get; }
    /// <summary>
    /// 是否为可选项。
    /// </summary>
    public bool Optional { get; }
    /// <summary>
    /// 是否启用。
    /// </summary>
    public bool IsEnabled { get; internal set => SetProperty(ref field, value); } = true;
    /// <summary>
    /// 文本内容。
    /// </summary>
    public string Text
    {
        get => _text;
        set { if (SetProperty(ref _text, value)) { RaisePropertyChanged(nameof(IsInvalid)); _changed(); } }
    }
    /// <summary>
    /// 当前值。
    /// </summary>
    public double? Value => double.TryParse(Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value)
        && double.IsFinite(value) ? value : null;
    /// <summary>
    /// 当前配置是否无效。
    /// </summary>
    public bool IsInvalid => !(Optional && string.IsNullOrWhiteSpace(Text)) && Value is null;
    /// <summary>
    /// 是否存在未保存的修改。
    /// </summary>
    public bool IsDirty => Text != _original;
    /// <summary>
    /// 接受编辑结果并更新保存基线。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    internal void Accept(double? value) { _original = Format(value); Text = _original; }
    /// <summary>
    /// 将数值转换为界面或协议要求的文本。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <returns>按当前格式生成的显示文本。</returns>
    internal static string Format(double? value) => value?.ToString("G", CultureInfo.CurrentCulture) ?? "";
}

/// <summary>
/// 一项校准测量的实测值、标准值及单位。
/// </summary>
/// <param name="LabelKey">显示标签键。</param>
/// <param name="Unit">数值单位。</param>
/// <param name="Measured">实测值。</param>
/// <param name="Standard">标准值。</param>
/// <param name="Coefficient">校准系数。</param>
public sealed record CalibrationMeasurement(string LabelKey, string Unit, CalibrationNumber Measured,
    CalibrationNumber Standard, CalibrationNumber Coefficient);

public sealed class CalibrationWavelengthEditor : BindableBase
{
    /// <summary>
    /// 初始化 CalibrationWavelengthEditor 实例。
    /// </summary>
    /// <param name="point">测量点。</param>
    /// <param name="ordinal">显示序号。</param>
    /// <param name="value">待处理的值。</param>
    /// <param name="changed">状态变化后的回调。</param>
    internal CalibrationWavelengthEditor(ConditionBaseItem point, int ordinal, double value, Action changed)
    {
        Point = point; PointId = point.PointId; Ordinal = ordinal;
        Offset = new(point.PointId.ToString("N"), "CalWavelengthOffsets", "nm", value, false, changed);
    }
    /// <summary>
    /// 测量点。
    /// </summary>
    public ConditionBaseItem Point { get; private set; }
    /// <summary>
    /// 测量点的稳定标识。
    /// </summary>
    public Guid PointId { get; }
    /// <summary>
    /// 显示序号。
    /// </summary>
    public int Ordinal { get; private set => SetProperty(ref field, value); }
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name => Point.Name ?? "";
    /// <summary>
    /// 测试条件的显示文本。
    /// </summary>
    public string ConditionText => Point is CustomConditionItem single
        ? (Point is SingleConditionWithIth { IthEnable: true } ? "Ith + " : "") + single.Value.ToString("G", CultureInfo.CurrentCulture)
            + (Point.AddFunItem?.AddMode == BarChip.Common.Enums.FuncAddMode.SpecifiedPower ? " mW" : " mA")
        : "";
    /// <summary>
    /// 跳过的记录数。
    /// </summary>
    public CalibrationNumber Offset { get; }
    /// <summary>
    /// 刷新界面或缓存中的当前状态。
    /// </summary>
    /// <param name="point">测量点。</param>
    /// <param name="ordinal">显示序号。</param>
    internal void Refresh(ConditionBaseItem point, int ordinal)
    {
        Point = point; Ordinal = ordinal; RaisePropertyChanged(nameof(Name)); RaisePropertyChanged(nameof(ConditionText));
    }
}

/// <summary>
/// 保存尚未提交的校准输入，隔离工位已保存配置。
/// </summary>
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

    /// <summary>
    /// 初始化 CalibrationStationEditor 实例。
    /// </summary>
    /// <param name="station">工位。</param>
    /// <param name="changed">状态变化后的回调。</param>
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

    /// <summary>
    /// 工位。
    /// </summary>
    public StationCondition Station { get; }
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public Guid Id => Station.Id;
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name => Station.Info?.Description ?? Station.Info?.Prefix ?? Id.ToString("N")[..8];
    /// <summary>
    /// 名称前缀。
    /// </summary>
    public string Prefix => Station.Info?.Prefix ?? "";
    /// <summary>
    /// 测量数据集合。
    /// </summary>
    public ObservableCollection<CalibrationMeasurement> Measurements { get; } = new();
    /// <summary>
    /// 校准系数集合。
    /// </summary>
    public ObservableCollection<CalibrationNumber> Coefficients { get; } = new();
    /// <summary>
    /// 偏移量集合。
    /// </summary>
    public ObservableCollection<CalibrationNumber> Offsets { get; } = new();
    /// <summary>
    /// 波长校准项集合。
    /// </summary>
    public ObservableCollection<CalibrationWavelengthEditor> Wavelengths { get; } = new();
    /// <summary>
    /// 测试条件集合。
    /// </summary>
    public ObservableCollection<CalibrationNumber> Conditions { get; } = new();
    /// <summary>
    /// 当前型号的测试条件。
    /// </summary>
    public ObservableCollection<CalibrationNumber> ActiveConditions { get; } = new();
    /// <summary>
    /// 是否存在波长校准项。
    /// </summary>
    public bool HasWavelengths => Wavelengths.Count > 0;
    /// <summary>
    /// 图表数据的修订号。
    /// </summary>
    public int ChartRevision => _chartRevision;
    public string this[int index] => index >= 0 && index < Wavelengths.Count
        ? _saved.WavelengthOffsets.GetValueOrDefault(Wavelengths[index].PointId).ToString("F2", CultureInfo.CurrentCulture) : "—";
    /// <summary>
    /// 校准输出电流的编辑值。
    /// </summary>
    public CalibrationNumber Current => _numbers["Current"];
    /// <summary>
    /// 解析并检查输入的数值。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <returns>支持编辑和验证的校准数值。</returns>
    public CalibrationNumber Number(string key) => _numbers[key];
    /// <summary>
    /// 已保存的状态。
    /// </summary>
    public CalibrationCondition Saved => _saved;
    /// <summary>
    /// 执行或显示模式。
    /// </summary>
    public CalibrationMode Mode
    {
        get => _mode;
        set { if (SetProperty(ref _mode, value)) { RaisePropertyChanged(nameof(IsContinuous)); RaisePropertyChanged(nameof(IsPulse)); UpdateModeFields(); InvalidateReadings(); Changed(); } }
    }
    /// <summary>
    /// 是否使用连续扫描。
    /// </summary>
    public bool IsContinuous => Mode == CalibrationMode.Continuous;
    /// <summary>
    /// 是否使用脉冲扫描。
    /// </summary>
    public bool IsPulse => Mode == CalibrationMode.Pulse;
    /// <summary>
    /// 耦合方式。
    /// </summary>
    public CalibrationCoupling Coupling
    {
        get => _coupling;
        set { if (SetProperty(ref _coupling, value)) { InvalidateReadings(); Changed(); } }
    }
    /// <summary>
    /// 是否存在未保存的修改。
    /// </summary>
    public bool IsDirty => _mode != _saved.Mode || _coupling != _saved.Coupling || _numbers.Values.Any(n => n.IsDirty) || Wavelengths.Any(w => w.Offset.IsDirty);
    /// <summary>
    /// 状态说明键。
    /// </summary>
    public string StatusKey => IsDirty ? "CalDirty" : _saved.SavedAt.HasValue ? "CalSaved" : "CalPending";
    /// <summary>
    /// 最大校准偏差。
    /// </summary>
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
    /// <summary>
    /// 偏差的显示文本。
    /// </summary>
    public string DeviationText => MaximumDeviation?.ToString("+0.00%;−0.00%;0.00%", CultureInfo.CurrentCulture) ?? "—";
    /// <summary>
    /// 计算实测值与标准值之间的偏差。
    /// </summary>
    /// <param name="measured">实测值。</param>
    /// <param name="standard">标准值。</param>
    /// <param name="coefficient">校准系数。</param>
    /// <returns>实测值相对标准值的偏差；输入缺失时为 null。</returns>
    private static double? Deviation(double? measured, double? standard, double coefficient)
    {
        if (measured is not > 0 || standard is not > 0) return null;
        var value = measured.Value * coefficient / standard.Value - 1;
        return double.IsFinite(value) ? value : null;
    }
    /// <summary>
    /// 添加一个配置条目。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    /// <param name="label">显示标签。</param>
    /// <param name="unit">数值单位。</param>
    /// <param name="optional">是否为可选项。</param>
    /// <returns>支持编辑和验证的校准数值。</returns>
    private CalibrationNumber Add(string key, string label, string unit, bool optional)
    {
        var number = new CalibrationNumber(key, label, unit, (double?)typeof(CalibrationCondition).GetProperty(key)!.GetValue(_saved), optional, () => NumberChanged(key));
        _numbers.Add(key, number); return number;
    }
    /// <summary>
    /// 在数值或序号变化后更新关联状态。
    /// </summary>
    /// <param name="key">用于查找或绑定的键。</param>
    private void NumberChanged(string key)
    {
        if (_loading) return;
        if (Conditions.Any(n => n.Key == key)) InvalidateReadings();
        Changed();
    }
    /// <summary>
    /// 清除不再匹配当前条件的读数。
    /// </summary>
    private void InvalidateReadings()
    {
        if (_loading) return;
        _loading = true;
        try { foreach (var item in Measurements) item.Measured.Text = ""; }
        finally { _loading = false; }
    }
    /// <summary>
    /// 更新当前模式相关的字段。
    /// </summary>
    private void UpdateModeFields()
    {
        Number("ContinuousPeriod").IsEnabled = Number("BufferTime").IsEnabled = IsContinuous;
        Number("PulseWidth").IsEnabled = Number("PulsePeriod").IsEnabled = IsPulse;
        ActiveConditions.Clear();
        foreach (var number in Conditions.Where(n => n.IsEnabled)) ActiveConditions.Add(number);
    }
    /// <summary>
    /// 在配置变化后同步关联状态。
    /// </summary>
    private void Changed()
    {
        if (_loading) return;
        RaisePropertyChanged(nameof(IsDirty)); RaisePropertyChanged(nameof(StatusKey));
        _chartRevision++; RaisePropertyChanged(nameof(ChartRevision)); _changed();
    }
    /// <summary>
    /// 在工位信息变化后刷新显示名称。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void InfoChanged(object? sender, PropertyChangedEventArgs e)
    {
        RaisePropertyChanged(nameof(Name)); RaisePropertyChanged(nameof(Prefix)); _changed();
    }
    /// <summary>
    /// 检查配置的内容和引用是否有效。
    /// </summary>
    /// <param name="requireMeasurements">是否要求提供完整的测量值。</param>
    /// <returns>验证失败的原因；验证通过时为 null。</returns>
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
    /// <summary>
    /// 根据实测值和标准值计算校准系数。
    /// </summary>
    /// <returns>校准输入的验证错误；生成成功时为 null。</returns>
    public string? Generate()
    {
        var error = Validate(true); if (error is not null) return error;
        var values = Measurements.Select(m => m.Standard.Value!.Value / m.Measured.Value!.Value).ToArray();
        if (values.Any(v => !double.IsFinite(v) || v <= 0)) return "CalInvalidNumber";
        for (var i = 0; i < values.Length; i++) Measurements[i].Coefficient.Text = CalibrationNumber.Format(values[i]);
        return null;
    }
    /// <summary>
    /// 创建当前数据的快照。
    /// </summary>
    /// <returns>当前对象的副本。</returns>
    public CalibrationCondition Snapshot()
    {
        var copy = _saved.Clone();
        foreach (var pair in _numbers.Where(p => p.Value.IsEnabled))
            typeof(CalibrationCondition).GetProperty(pair.Key)!.SetValue(copy, pair.Value.Value);
        copy.WavelengthOffsets = Wavelengths.ToDictionary(w => w.PointId, w => w.Offset.Value!.Value);
        copy.Mode = Mode; copy.Coupling = Coupling; return copy;
    }
    /// <summary>
    /// 接受编辑结果并更新保存基线。
    /// </summary>
    /// <param name="value">待处理的值。</param>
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
    /// <summary>
    /// 放弃当前修改并恢复已保存内容。
    /// </summary>
    public void Revert() => Accept(_saved);

    /// <summary>
    /// 刷新光谱测量点集合。
    /// </summary>
    public void RefreshSpectralPoints()
    {
        if (_syncingPoints) return;
        _syncingPoints = true;
        try
        {
            BarChip.Common.Models.PointSourceCatalogue.Validate(Station);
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
    /// <summary>
    /// 在光谱测量点集合变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void SpectralPointsChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshSpectralPoints();
    /// <summary>
    /// 在当前光谱测量点变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void SpectralPointChanged(object? sender, PropertyChangedEventArgs e) => RefreshSpectralPoints();
    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose()
    {
        if (Station.Info is not null) PropertyChangedEventManager.RemoveHandler(Station.Info, InfoChanged, "");
        if (_spectralPoints is not null) CollectionChangedEventManager.RemoveHandler(_spectralPoints, SpectralPointsChanged);
        foreach (var point in _observedPoints) PropertyChangedEventManager.RemoveHandler(point, SpectralPointChanged, "");
    }
}

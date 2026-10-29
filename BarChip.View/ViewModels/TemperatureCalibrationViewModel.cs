using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using BarChip.Hardware.Abstractions;
using BarChip.PermissionControl;
using BarChip.View.Conditions;
using BarChip.View.Services;
using BarChip.View.Store;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public sealed class TemperatureCalibrationEditor : BindableBase
{
    private readonly Action _changed;
    /// <summary>
    /// 初始化 TemperatureCalibrationEditor 实例。
    /// </summary>
    /// <param name="station">工位。</param>
    /// <param name="changed">状态变化后的回调。</param>
    public TemperatureCalibrationEditor(StationCondition station, Action changed)
    {
        Station = station; _changed = changed;
        station.TemperatureCalibration ??= new();
        Working = new("Working", "TcWorking", "℃", Saved.WorkingTemperature, false, Edited);
        Offset = new("Offset", "TcOffset", "℃", Saved.Offset, false, Edited);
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
    public string Name => Station.Info?.Description ?? "";
    /// <summary>
    /// 工作状态。
    /// </summary>
    public CalibrationNumber Working { get; }
    /// <summary>
    /// 跳过的记录数。
    /// </summary>
    public CalibrationNumber Offset { get; }
    /// <summary>
    /// 已保存的状态。
    /// </summary>
    public TemperatureCalibrationCondition Saved => Station.TemperatureCalibration;
    /// <summary>
    /// 是否存在未保存的修改。
    /// </summary>
    public bool IsDirty => Working.Value != Saved.WorkingTemperature || Offset.Value != Saved.Offset;
    /// <summary>
    /// 是否正在执行操作。
    /// </summary>
    public bool IsBusy { get; set; }
    /// <summary>
    /// 最近一次设备读数。
    /// </summary>
    public TemperatureControllerReading? Reading { get; set; }
    /// <summary>
    /// 设备读数时间。
    /// </summary>
    public DateTimeOffset? ReadAt { get; set; }
    /// <summary>
    /// 设备是否已连接。
    /// </summary>
    public bool IsConnected { get; set; }
    /// <summary>
    /// 状态说明键。
    /// </summary>
    public string StatusKey => !IsConnected ? "TcUnavailable" : Reading is null ? "TcUnknown" : Reading.OutputEnabled ? "TcOn" : "TcOff";
    /// <summary>
    /// 已保存工作温度的显示文本。
    /// </summary>
    public string SavedWorkingText => Format(Saved.WorkingTemperature);
    /// <summary>
    /// 已保存温度偏移的显示文本。
    /// </summary>
    public string SavedOffsetText => Saved.Offset.ToString("+0.0###;-0.0###;0.0", CultureInfo.CurrentCulture) + " ℃";
    /// <summary>
    /// 当前文本内容。
    /// </summary>
    public string CurrentText => Reading is null ? "—" : Format(Reading.Temperature, false);
    /// <summary>
    /// 设备回读值的显示文本。
    /// </summary>
    public string ReadbackText => Reading is null ? "—" : Format(Reading.Setpoint);
    /// <summary>
    /// 生效配置的显示文本。
    /// </summary>
    public string EffectiveText => Snapshot() is { IsValid: true } value ? Format(value.ControllerSetpoint) : "—";
    /// <summary>
    /// 计算公式。
    /// </summary>
    public string Formula => Snapshot() is { IsValid: true } value
        ? $"{Format(value.WorkingTemperature, false)} {(value.Offset < 0 ? "−" : "+")} {Format(Math.Abs(value.Offset), false)}" : "—";
    /// <summary>
    /// 读数时间的显示文本。
    /// </summary>
    public string ReadTimeText => ReadAt?.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture) ?? "—";
    /// <summary>
    /// 创建当前数据的快照。
    /// </summary>
    /// <returns>当前对象的副本。</returns>
    public TemperatureCalibrationCondition? Snapshot() => Working.Value is double working && Offset.Value is double offset
        ? new() { WorkingTemperature = working, Offset = offset } : null;
    /// <summary>
    /// 接受编辑结果并更新保存基线。
    /// </summary>
    public void Accept()
    {
        Working.Accept(Saved.WorkingTemperature); Offset.Accept(Saved.Offset); Refresh();
    }
    /// <summary>
    /// 标记编辑内容变化并刷新相关状态。
    /// </summary>
    private void Edited() { Refresh(); _changed(); }
    /// <summary>
    /// 刷新界面或缓存中的当前状态。
    /// </summary>
    internal void Refresh()
    {
        foreach (var name in new[] { nameof(Name), nameof(IsDirty), nameof(SavedWorkingText), nameof(SavedOffsetText), nameof(EffectiveText),
            nameof(Formula), nameof(CurrentText), nameof(ReadbackText), nameof(ReadTimeText), nameof(StatusKey) }) RaisePropertyChanged(name);
    }
    /// <summary>
    /// 将数值转换为界面或协议要求的文本。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <param name="unit">数值单位。</param>
    /// <returns>按当前格式生成的显示文本。</returns>
    private static string Format(double value, bool unit = true) => value.ToString("0.0###", CultureInfo.CurrentCulture) + (unit ? " ℃" : "");
}

public partial class TemperatureCalibrationViewModel : BindableBase, IModelDraft
{
    private readonly AppContext _context;
    private readonly TemperatureCalibrationService _devices;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _timer;
    private ObservableCollection<StationCondition>? _source;
    private TemperatureCalibrationEditor? _selected;
    private bool _initialized, _saving;
    /// <summary>
    /// 初始化 TemperatureCalibrationViewModel 实例。
    /// </summary>
    /// <param name="context">应用型号与测试参数上下文。</param>
    /// <param name="devices">设备集合。</param>
    public TemperatureCalibrationViewModel(AppContext context, TemperatureCalibrationService devices)
    {
        _context = context; _devices = devices; _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, Poll, _dispatcher); _timer.Stop();
        context.RegisterModelDraft(this);
        WeakEventManager<AppContext, ActiveModelChangedEventArgs>.AddHandler(context, nameof(context.ActiveModelChanged), ModelChanged);
        WeakEventManager<AppContext, StationConfigurationChangedEventArgs>.AddHandler(context, nameof(context.StationConfigurationChanged), ConfigurationChanged);
        WeakEventManager<TemperatureCalibrationService, EventArgs>.AddHandler(devices, nameof(devices.Changed), DevicesChanged);
        WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), AccessChanged);
    }
    /// <summary>
    /// 工位集合。
    /// </summary>
    public ObservableCollection<TemperatureCalibrationEditor> Stations { get; } = new();
    /// <summary>
    /// 当前选中的工位。
    /// </summary>
    public TemperatureCalibrationEditor? SelectedStation
    {
        get => _selected;
        set { if (SetProperty(ref _selected, value)) { MessageKey = ""; Refresh(); } }
    }
    /// <summary>
    /// 提示或日志消息键。
    /// </summary>
    public string MessageKey { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 错误详细信息。
    /// </summary>
    public string ErrorDetail { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 是否具有工位集合。
    /// </summary>
    public bool HasStations => Stations.Count != 0;
    /// <summary>
    /// 是否具有当前选择。
    /// </summary>
    public bool HasSelection => SelectedStation is not null;
    /// <summary>
    /// 是否存在未保存修改。
    /// </summary>
    public bool HasUnsavedChanges => Stations.Any(s => s.IsDirty);
    /// <summary>
    /// 是否允许编辑。
    /// </summary>
    public bool CanEdit => _initialized && !_saving && SelectedStation?.IsBusy != true && HasPermission;
    /// <summary>
    /// 是否具有权限。
    /// </summary>
    private bool HasPermission => PermissionSession.Current.CanAccess(ApplicationPermissions.Calibration);
    /// <summary>
    /// 是否允许查询条件。
    /// </summary>
    public bool CanQuery => CanEdit && SelectedStation?.IsConnected == true;
    /// <summary>
    /// 是否允许保存。
    /// </summary>
    public bool CanSave => CanEdit && SelectedStation?.Snapshot() is { IsValid: true } && ValidationKey.Length == 0;
    /// <summary>
    /// 是否允许切换状态。
    /// </summary>
    public bool CanToggle => CanQuery && (SelectedStation!.Reading?.OutputEnabled != false
        || (!SelectedStation.IsDirty && MatchesSaved(SelectedStation)));
    /// <summary>
    /// 应用按钮的语言资源键。
    /// </summary>
    public string ApplyLabelKey => SelectedStation?.IsConnected == true ? "TcSet" : "TcSave";
    /// <summary>
    /// 温控输出按钮的语言资源键。
    /// </summary>
    public string PowerLabelKey => SelectedStation?.Reading?.OutputEnabled == false ? "TcStart" : "TcStop";
    /// <summary>
    /// 验证提示的语言资源键。
    /// </summary>
    public string ValidationKey
    {
        get
        {
            if (SelectedStation is not { } row) return "";
            if (row.Snapshot() is not { IsValid: true } values) return "TcInvalid";
            if (_devices.GetController(row.Id) is { } device && (values.ControllerSetpoint < device.MinimumSetpoint || values.ControllerSetpoint > device.MaximumSetpoint)) return "TcOutsideRange";
            return "";
        }
    }
    /// <summary>
    /// 异步加载配置并初始化当前对象。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task InitializeAsync()
    {
        await _context.InitParam; _initialized = true; Synchronize();
    }
    /// <summary>
    /// 同步配置与当前来源的有效状态。
    /// </summary>
    private void Synchronize()
    {
        if (!_dispatcher.CheckAccess()) { _dispatcher.InvokeAsync(Synchronize); return; }
        var source = _context.Condition?.StationConditions;
        if (!ReferenceEquals(source, _source))
        {
            if (_source is not null) CollectionChangedEventManager.RemoveHandler(_source, StationsChanged);
            _source = source; Stations.Clear(); SelectedStation = null;
            if (_source is not null) CollectionChangedEventManager.AddHandler(_source, StationsChanged);
        }
        var desired = source?.ToArray() ?? Array.Empty<StationCondition>();
        foreach (var row in Stations.Where(row => !desired.Contains(row.Station)).ToArray()) Stations.Remove(row);
        for (var index = 0; index < desired.Length; index++)
        {
            var row = Stations.FirstOrDefault(row => ReferenceEquals(row.Station, desired[index]));
            if (row is null) Stations.Insert(index, new(desired[index], Edited));
            else if (Stations.IndexOf(row) != index) Stations.Move(Stations.IndexOf(row), index);
        }
        if (SelectedStation is null || !Stations.Contains(SelectedStation)) SelectedStation = Stations.FirstOrDefault();
        Refresh();
    }
    /// <summary>
    /// 在工位集合变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void StationsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Synchronize();
    /// <summary>
    /// 在型号或编辑模型变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ModelChanged(object? sender, ActiveModelChangedEventArgs e) => Synchronize();
    /// <summary>
    /// 在配置信息变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ConfigurationChanged(object? sender, StationConfigurationChangedEventArgs e) => Refresh();
    /// <summary>
    /// 在权限变化后刷新可见内容和命令状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void AccessChanged(object? sender, EventArgs e) => Refresh();
    /// <summary>
    /// 在设备状态变化后刷新温度校准可用性。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void DevicesChanged(object? sender, EventArgs e)
    {
        if (!_dispatcher.CheckAccess()) { _dispatcher.InvokeAsync(() => DevicesChanged(sender, e)); return; }
        foreach (var row in Stations) { row.Reading = null; row.ReadAt = null; }
        Refresh();
    }
    /// <summary>
    /// 标记编辑内容变化并刷新相关状态。
    /// </summary>
    private void Edited() { MessageKey = ""; Refresh(); }
    /// <summary>
    /// 刷新界面或缓存中的当前状态。
    /// </summary>
    private void Refresh()
    {
        if (!_dispatcher.CheckAccess()) { _dispatcher.InvokeAsync(Refresh); return; }
        foreach (var row in Stations)
        {
            row.IsConnected = _devices.GetController(row.Id)?.IsConnected == true;
            if (!row.IsConnected) { row.Reading = null; row.ReadAt = null; }
            row.Refresh();
        }
        foreach (var name in new[] { nameof(HasStations), nameof(HasSelection), nameof(CanEdit), nameof(CanSave), nameof(CanQuery), nameof(CanToggle),
            nameof(ApplyLabelKey), nameof(PowerLabelKey), nameof(ValidationKey), nameof(HasUnsavedChanges) }) RaisePropertyChanged(name);
        SaveCommand.NotifyCanExecuteChanged(); QueryCommand.NotifyCanExecuteChanged(); TogglePowerCommand.NotifyCanExecuteChanged();
    }
    /// <summary>
    /// 设置当前活动状态。
    /// </summary>
    /// <param name="active">当前活动状态。</param>
    public void SetActive(bool active) { if (active) _timer.Start(); else _timer.Stop(); }
    /// <summary>
    /// 读取当前可见工位的温控状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private async void Poll(object? sender, EventArgs e)
    {
        Refresh(); if (CanQuery) await ReadSelectedAsync(false);
    }
    /// <summary>
    /// 判断是否为当前实例。
    /// </summary>
    /// <param name="row">当前行。</param>
    /// <param name="generation">用于识别异步更新是否过期的版本号。</param>
    /// <param name="device">设备配置。</param>
    /// <returns>为当前实例的判断结果。</returns>
    private bool IsCurrent(TemperatureCalibrationEditor row, long generation, ITemperatureCalibrationController device)
        => generation == _context.ModelGeneration && Stations.Contains(row) && ReferenceEquals(_devices.GetController(row.Id), device);
    /// <summary>
    /// 判断当前读数是否对应已保存的温控配置。
    /// </summary>
    /// <param name="row">当前行。</param>
    /// <returns>当前读数是否对应已保存的温控配置。</returns>
    private bool MatchesSaved(TemperatureCalibrationEditor row) => row.Reading is { } reading && _devices.GetController(row.Id) is { } controller
        && Math.Abs(reading.Setpoint - row.Saved.ControllerSetpoint) <= controller.SetpointResolution / 2 + 1e-9;
    /// <summary>
    /// 接收与当前工位和设备匹配的温度读数。
    /// </summary>
    /// <param name="row">当前行。</param>
    /// <param name="reading">最近一次设备读数。</param>
    private static void AcceptReading(TemperatureCalibrationEditor row, TemperatureControllerReading reading)
    {
        if (!double.IsFinite(reading.Temperature) || !double.IsFinite(reading.Setpoint) || reading.Temperature < -273.15 || reading.Setpoint < -273.15)
            throw new InvalidDataException(BarChip.Language.LangService.Instance.GetValue("UiTemperatureDeviceReturnedAnInvalidReading"));
        row.Reading = reading; row.ReadAt = DateTimeOffset.Now;
    }
    /// <summary>
    /// 申请设备使用权并执行一次温控操作。
    /// </summary>
    /// <param name="row">当前行。</param>
    /// <param name="operation">运行配置。</param>
    /// <param name="failureKey">失败提示的资源键。</param>
    /// <param name="announce">是否向用户显示操作提示。</param>
    /// <param name="expectedOutput">预期的温控输出状态。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    private async Task DeviceOperationAsync(TemperatureCalibrationEditor row, Func<ITemperatureCalibrationController, CancellationToken, Task> operation,
        string failureKey, bool announce, bool? expectedOutput = null)
    {
        var device = _devices.GetController(row.Id);
        if (row.IsBusy || device?.IsConnected != true || !HasPermission) return;
        var generation = _context.ModelGeneration;
        row.IsBusy = true; Refresh();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await operation(device, cancellation.Token);
            var reading = await device.ReadAsync(cancellation.Token);
            if (IsCurrent(row, generation, device))
            {
                AcceptReading(row, reading);
                if (expectedOutput.HasValue && reading.OutputEnabled != expectedOutput.Value)
                    throw new InvalidDataException(BarChip.Language.LangService.Instance.GetValue("UiDeviceOutputStateDidNotChangeAsInstructed"));
                if (announce && ReferenceEquals(row, SelectedStation)) { ErrorDetail = ""; MessageKey = MatchesSaved(row) ? "TcReadComplete" : "TcSetpointMismatch"; }
                else if (ReferenceEquals(row, SelectedStation) && MessageKey == "TcReadFailed") { ErrorDetail = ""; MessageKey = ""; }
            }
        }
        catch (Exception ex)
        {
            if (IsCurrent(row, generation, device))
            {
                row.Reading = null; row.ReadAt = null;
                if (ReferenceEquals(row, SelectedStation)) { ErrorDetail = ex.Message; MessageKey = failureKey; }
            }
        }
        finally { row.IsBusy = false; Refresh(); }
    }
    /// <summary>
    /// 发送查询并返回匹配的结果。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand(CanExecute = nameof(CanQuery))]
    private Task QueryAsync() => ReadSelectedAsync(true);
    /// <summary>
    /// 读取当前选中项。
    /// </summary>
    /// <param name="announce">是否向用户显示操作提示。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    private Task ReadSelectedAsync(bool announce) => SelectedStation is { } row
        ? DeviceOperationAsync(row, (_, _) => Task.CompletedTask, "TcReadFailed", announce) : Task.CompletedTask;
    /// <summary>
    /// 异步保存当前编辑内容。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (!CanSave || SelectedStation is not { } row) return;
        var generation = _context.ModelGeneration;
        var controller = _devices.GetController(row.Id);
        try { await SaveRowsAsync(new[] { row }); }
        catch { return; }
        if (generation != _context.ModelGeneration || !Stations.Contains(row)) return;
        if (controller?.IsConnected != true || !ReferenceEquals(controller, _devices.GetController(row.Id)))
        { if (ReferenceEquals(row, SelectedStation)) MessageKey = "TcSavedOffline"; return; }
        var setpoint = row.Saved.ControllerSetpoint;
        await DeviceOperationAsync(row, (device, token) => device.SetSetpointAsync(setpoint, token), "TcApplyFailed", true);
    }
    /// <summary>
    /// 切换功率。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand(CanExecute = nameof(CanToggle))]
    private Task TogglePowerAsync()
    {
        if (!CanToggle || SelectedStation is not { } row) return Task.CompletedTask;
        var enable = row.Reading?.OutputEnabled == false;
        var generation = _context.ModelGeneration;
        return DeviceOperationAsync(row, async (device, token) =>
        {
            // 启动前再次查询，防止其它界面或设备面板修改了设定值。
            if (enable)
            {
                var reading = await device.ReadAsync(token);
                if (!double.IsFinite(reading.Setpoint) || !double.IsFinite(reading.Temperature) || reading.Temperature < -273.15
                    || Math.Abs(reading.Setpoint - row.Saved.ControllerSetpoint) > device.SetpointResolution / 2 + 1e-9)
                    throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("UiDeviceSetpointChangedSetTheCalibrationParametersAgain"));
            }
            if (!IsCurrent(row, generation, device) || !HasPermission) throw new OperationCanceledException();
            await device.SetOutputAsync(enable, token);
        }, "TcPowerFailed", true, enable);
    }
    /// <summary>
    /// 保存行集合。
    /// </summary>
    /// <param name="rows">行集合。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    private async Task SaveRowsAsync(IReadOnlyList<TemperatureCalibrationEditor> rows)
    {
        PermissionSession.Current.Demand(ApplicationPermissions.Calibration);
        if (_saving || rows.Any(row => row.IsBusy)) throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("UiTemperatureCalibrationIsInProgress"));
        var values = rows.ToDictionary(row => row, row => row.Snapshot());
        if (values.Any(pair => pair.Value is not { IsValid: true })) { MessageKey = "TcInvalid"; throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("UiInvalidTemperatureCalibrationSettings")); }
        var originals = rows.ToDictionary(row => row, row => row.Saved);
        _saving = true; Refresh();
        try
        {
            foreach (var pair in values) pair.Key.Station.TemperatureCalibration = pair.Value!;
            if (!await _context.SaveAsync()) throw new IOException(BarChip.Language.LangService.Instance.GetValue("UiFailedToSaveTemperatureCalibrationSettings"));
            foreach (var row in rows) { row.Accept(); _context.NotifyStationConfigurationChanged(row.Id); }
            ErrorDetail = "";
        }
        catch (Exception ex)
        {
            foreach (var pair in originals) pair.Key.Station.TemperatureCalibration = pair.Value;
            MessageKey = "TcSaveFailed"; ErrorDetail = ex.Message; throw;
        }
        finally { _saving = false; Refresh(); }
    }
    /// <summary>
    /// 保存当前作用域内尚未提交的编辑草稿。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public Task SavePendingAsync() => SaveRowsAsync(Stations.Where(row => row.IsDirty).ToArray());
    /// <summary>
    /// 在型号切换后重新加载该型号的配置。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    public Task ReloadForModelAsync() { Synchronize(); return Task.CompletedTask; }
}

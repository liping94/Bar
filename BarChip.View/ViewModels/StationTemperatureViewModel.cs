using System.ComponentModel;
using System.Globalization;
using System.Windows.Threading;
using BarChip.Common.Models.Conditions;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Services.Devices;

namespace BarChip.View.ViewModels;

/// <summary>
/// 工位卡片的实测温度。参数仅用于显示目标与判断范围，不作为设备读数。
/// </summary>
public sealed class StationTemperatureViewModel : Share.Localization.LocalizedBindableBase, IDisposable
{
    private readonly Dispatcher _dispatcher;
    private TemperatureCondition? _parameters;
    private TemperatureDisplaySettings? _appearance;
    private double? _reading;
    private bool _disposed;

    /// <summary>
    /// 初始化 StationTemperatureViewModel 实例。
    /// </summary>
    /// <param name="dispatcher">界面线程调度器。</param>
    internal StationTemperatureViewModel(Dispatcher dispatcher) => _dispatcher = dispatcher;

    /// <summary>
    /// 设备实际温度。
    /// </summary>
    public double? ActualTemperature => _reading;
    /// <summary>
    /// 是否已有设备读数。
    /// </summary>
    public bool HasReading => _reading.HasValue;
    /// <summary>
    /// 用于界面显示的数值。
    /// </summary>
    public string DisplayValue => _reading?.ToString("0.0", CultureInfo.CurrentCulture) ?? "--.-";
    /// <summary>
    /// 十六进制颜色文本。
    /// </summary>
    public string ColorHex => TemperatureDisplaySettings.IsValidColor(_appearance?.DisplayColor)
        ? _appearance!.DisplayColor : TemperatureDisplaySettings.DefaultDisplayColor;
    /// <summary>
    /// 引用信息的显示文本。
    /// </summary>
    [Language.LocalizedProperty] public string ReferenceText => _parameters?.Mode == TemperatureControlMode.Uncontrolled ? Language.LangService.Instance.GetValue("UiLiveMonitoring")
        : TemperatureCondition.IsFinite(_parameters?.TargetTemperature) ? Language.LangService.Instance.Format("UiTarget00C", _parameters!.TargetTemperature) : Language.LangService.Instance.GetValue("UiTargetC");
    /// <summary>
    /// 运行状态。
    /// </summary>
    public StationTemperatureState State => !HasReading ? StationTemperatureState.NoReading
        : _parameters is null || _parameters.GetValidationError(_appearance) is not null ? StationTemperatureState.InvalidConfiguration
        : !_parameters.IsControlled ? StationTemperatureState.Uncontrolled
        : _reading < _parameters.TargetTemperature + _parameters.LowerTolerance ? StationTemperatureState.BelowRange
        : _reading > _parameters.TargetTemperature + _parameters.UpperTolerance ? StationTemperatureState.AboveRange
        : StationTemperatureState.InRange;
    /// <summary>
    /// 运行状态文本。
    /// </summary>
    [Language.LocalizedProperty] public string StateText => State switch
    {
        StationTemperatureState.InRange => Language.LangService.Instance.GetValue("UiInRange"),
        StationTemperatureState.BelowRange => Language.LangService.Instance.GetValue("UiTemperatureNotReached"),
        StationTemperatureState.AboveRange => Language.LangService.Instance.GetValue("UiAboveLimit"),
        StationTemperatureState.Uncontrolled => Language.LangService.Instance.GetValue("UiNoTemperatureControl"),
        StationTemperatureState.InvalidConfiguration => Language.LangService.Instance.GetValue("UiInvalidParameters"),
        _ => ""
    };
    /// <summary>
    /// 控件提示文字。
    /// </summary>
    [Language.LocalizedProperty] public string ToolTip => Language.LangService.Instance.Format("UiActualTemperature0C1", DisplayValue, ReferenceText)
        + (_parameters?.GetValidationError(_appearance) is { } error ? error
            : _parameters?.IsControlled == true ? Language.LangService.Instance.Format("UiAllowedRange00To10C", _parameters.TargetTemperature + _parameters.LowerTolerance, _parameters.TargetTemperature + _parameters.UpperTolerance)
            : Language.LangService.Instance.GetValue("UiDisplayMeasuredTemperatureOnly"))
        + (HasReading ? Language.LangService.Instance.Format("UiTemperatureStatus0", StateText) : "");

    /// <summary>
    /// 同步配置与当前来源的有效状态。
    /// </summary>
    /// <param name="parameters">配置参数。</param>
    /// <param name="appearance">当前工位的温度显示配置。</param>
    internal void Synchronize(TemperatureCondition parameters, TemperatureDisplaySettings? appearance = null)
    {
        if (!_dispatcher.CheckAccess())
        {
            if (!_dispatcher.HasShutdownStarted) _dispatcher.BeginInvoke(new Action(() => Synchronize(parameters, appearance)));
            return;
        }
        if (_disposed || ReferenceEquals(_parameters, parameters) && ReferenceEquals(_appearance, appearance)) return;
        if (_parameters is not null) PropertyChangedEventManager.RemoveHandler(_parameters, ParametersChanged, "");
        if (_appearance is not null) PropertyChangedEventManager.RemoveHandler(_appearance, ParametersChanged, "");
        _parameters = parameters;
        _appearance = appearance;
        PropertyChangedEventManager.AddHandler(parameters, ParametersChanged, "");
        if (_appearance is not null) PropertyChangedEventManager.AddHandler(_appearance, ParametersChanged, "");
        Refresh();
    }

    /// <summary>
    /// 提交当前实测摄氏温度；无有效读数时传 null。允许从采集线程调用，不判断设备连接状态。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    public void UpdateReading(double? value)
    {
        if (!_dispatcher.CheckAccess())
        {
            if (!_dispatcher.HasShutdownStarted) _dispatcher.BeginInvoke(new Action(() => UpdateReading(value)));
            return;
        }
        if (_disposed) return;
        var valid = TemperatureCondition.IsFinite(value) ? value : null;
        if (_reading == valid) return;
        _reading = valid;
        Refresh();
    }

    /// <summary>
    /// 在测试参数修改后同步引用并标记草稿。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ParametersChanged(object? sender, PropertyChangedEventArgs e) => Refresh();
    /// <summary>
    /// 刷新界面或缓存中的当前状态。
    /// </summary>
    private void Refresh()
    {
        if (!_dispatcher.CheckAccess())
        {
            if (!_dispatcher.HasShutdownStarted) _dispatcher.BeginInvoke(new Action(Refresh));
            return;
        }
        if (_disposed) return;
        foreach (var name in new[] { nameof(ActualTemperature), nameof(HasReading), nameof(DisplayValue), nameof(ColorHex),
                     nameof(ReferenceText), nameof(State), nameof(StateText), nameof(ToolTip) }) RaisePropertyChanged(name);
    }

    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose()
    {
        _disposed = true;
        if (_parameters is not null) PropertyChangedEventManager.RemoveHandler(_parameters, ParametersChanged, "");
        if (_appearance is not null) PropertyChangedEventManager.RemoveHandler(_appearance, ParametersChanged, "");
    }
}

using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using BarChip.View.Conditions;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public enum StationTemperatureState { NoReading, InRange, BelowRange, AboveRange, Uncontrolled, InvalidConfiguration }

/// <summary>工位卡片的实测温度。参数仅用于显示目标与判断范围，不作为设备读数。</summary>
public sealed class StationTemperatureViewModel : BindableBase, IDisposable
{
    private readonly Dispatcher _dispatcher;
    private TemperatureCondition? _parameters;
    private double? _reading;
    private bool _disposed;

    internal StationTemperatureViewModel(Dispatcher dispatcher) => _dispatcher = dispatcher;

    public double? ActualTemperature => _reading;
    public bool HasReading => _reading.HasValue;
    public string DisplayValue => _reading?.ToString("0.0", CultureInfo.CurrentCulture) ?? "--.-";
    public string ColorHex => TemperatureCondition.IsValidColor(_parameters?.DisplayColor)
        ? _parameters!.DisplayColor : TemperatureCondition.DefaultDisplayColor;
    public string ReferenceText => _parameters?.Mode == TemperatureControlMode.Uncontrolled ? "实时监测"
        : TemperatureCondition.IsFinite(_parameters?.TargetTemperature) ? $"目标 {_parameters!.TargetTemperature:0.####} °C" : "目标 -- °C";
    public StationTemperatureState State => !HasReading ? StationTemperatureState.NoReading
        : _parameters is null || _parameters.GetValidationError() is not null ? StationTemperatureState.InvalidConfiguration
        : !_parameters.IsControlled ? StationTemperatureState.Uncontrolled
        : _reading < _parameters.TargetTemperature + _parameters.LowerTolerance ? StationTemperatureState.BelowRange
        : _reading > _parameters.TargetTemperature + _parameters.UpperTolerance ? StationTemperatureState.AboveRange
        : StationTemperatureState.InRange;
    public string StateText => State switch
    {
        StationTemperatureState.InRange => "范围内",
        StationTemperatureState.BelowRange => "未达温",
        StationTemperatureState.AboveRange => "超出上限",
        StationTemperatureState.Uncontrolled => "不控温",
        StationTemperatureState.InvalidConfiguration => "参数无效",
        _ => ""
    };
    public string ToolTip => $"实际温度：{DisplayValue} °C\n{ReferenceText}\n"
        + (_parameters?.GetValidationError() is { } error ? error
            : _parameters?.IsControlled == true ? $"允许范围：{_parameters.TargetTemperature + _parameters.LowerTolerance:0.####} ～ {_parameters.TargetTemperature + _parameters.UpperTolerance:0.####} °C"
            : "不控温，仅显示实测温度")
        + (HasReading ? $"\n温度状态：{StateText}" : "");

    internal void Synchronize(TemperatureCondition parameters)
    {
        if (!_dispatcher.CheckAccess())
        {
            if (!_dispatcher.HasShutdownStarted) _dispatcher.BeginInvoke(new Action(() => Synchronize(parameters)));
            return;
        }
        if (_disposed || ReferenceEquals(_parameters, parameters)) return;
        if (_parameters is not null) PropertyChangedEventManager.RemoveHandler(_parameters, ParametersChanged, "");
        _parameters = parameters;
        PropertyChangedEventManager.AddHandler(parameters, ParametersChanged, "");
        Refresh();
    }

    /// <summary>提交当前实测摄氏温度；无有效读数时传 null。允许从采集线程调用，不判断设备连接状态。</summary>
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

    private void ParametersChanged(object? sender, PropertyChangedEventArgs e) => Refresh();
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

    public void Dispose()
    {
        _disposed = true;
        if (_parameters is not null) PropertyChangedEventManager.RemoveHandler(_parameters, ParametersChanged, "");
    }
}

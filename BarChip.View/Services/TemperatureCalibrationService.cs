using BarChip.Hardware.Abstractions;

namespace BarChip.View.Services;

/// <summary>
/// 宿主用真实温控驱动绑定工位。没有绑定时保持不可用，不创建模拟设备。
/// </summary>
public sealed class TemperatureCalibrationService
{
    private readonly Dictionary<Guid, ITemperatureCalibrationController> _controllers = new();
    public event EventHandler<EventArgs>? Changed;
    /// <summary>
    /// 获取指定设备的温度校准控制接口。
    /// </summary>
    /// <param name="stationId">工位的稳定标识。</param>
    /// <returns>指定设备的温度校准接口；未绑定时为 null。</returns>
    public ITemperatureCalibrationController? GetController(Guid stationId)
    {
        lock (_controllers) return _controllers.GetValueOrDefault(stationId);
    }
    /// <summary>
    /// 绑定对象与其运行服务。
    /// </summary>
    /// <param name="stationId">工位的稳定标识。</param>
    /// <param name="controller">温度校准控制器。</param>
    public void Bind(Guid stationId, ITemperatureCalibrationController controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        if (stationId == Guid.Empty) throw new ArgumentException(BarChip.Language.LangService.Instance.GetValue("UiStationIDCannotBeEmpty"), nameof(stationId));
        if (!double.IsFinite(controller.MinimumSetpoint) || !double.IsFinite(controller.MaximumSetpoint)
            || controller.MinimumSetpoint < -273.15 || controller.MinimumSetpoint > controller.MaximumSetpoint
            || !double.IsFinite(controller.SetpointResolution) || controller.SetpointResolution <= 0)
            throw new ArgumentException(BarChip.Language.LangService.Instance.GetValue("UiInvalidTemperatureDeviceRangeOrResolution"), nameof(controller));
        lock (_controllers)
        {
            if (_controllers.ContainsKey(stationId)) throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("UiThisStationAlreadyHasATemperatureDeviceUnbindIt"));
            if (_controllers.Values.Any(value => ReferenceEquals(value, controller)))
                throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("UiATemperatureChannelCannotBeAssignedToMultipleStations"));
            _controllers.Add(stationId, controller);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }
    /// <summary>
    /// 解除对象与其运行服务的绑定。
    /// </summary>
    /// <param name="stationId">工位的稳定标识。</param>
    public void Unbind(Guid stationId)
    {
        lock (_controllers) _controllers.Remove(stationId);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

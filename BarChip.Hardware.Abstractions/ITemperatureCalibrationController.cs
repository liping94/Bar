namespace BarChip.Hardware.Abstractions;

/// <summary>
/// 驱动必须返回真实设备回读。SetSetpointAsync 只写绝对设定温度，不开启输出，也不再次叠加补偿。
/// </summary>
public interface ITemperatureCalibrationController
{
    /// <summary>
    /// 设备是否已连接。
    /// </summary>
    bool IsConnected { get; }
    /// <summary>
    /// 允许设置的最低温度。
    /// </summary>
    double MinimumSetpoint { get; }
    /// <summary>
    /// 允许设置的最高温度。
    /// </summary>
    double MaximumSetpoint { get; }
    /// <summary>
    /// 用于确认设定值回读的设备分辨率，单位 ℃。
    /// </summary>
    double SetpointResolution { get; }
    /// <summary>
    /// 读取指定来源的数据。
    /// </summary>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回实际温度、设定值及输出状态。</returns>
    Task<TemperatureControllerReading> ReadAsync(CancellationToken cancellationToken);
    /// <summary>
    /// 设置温控设定值。
    /// </summary>
    /// <param name="temperature">温度条件。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    Task SetSetpointAsync(double temperature, CancellationToken cancellationToken);
    /// <summary>
    /// 设置输出值。
    /// </summary>
    /// <param name="enabled">是否启用。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    Task SetOutputAsync(bool enabled, CancellationToken cancellationToken);
}

/// <summary>
/// 温控设备的实际温度、设定温度和输出状态。
/// </summary>
/// <param name="Temperature">温度条件。</param>
/// <param name="Setpoint">温控设定值。</param>
/// <param name="OutputEnabled">输出值是否启用。</param>
public sealed record TemperatureControllerReading(double Temperature, double Setpoint, bool OutputEnabled);

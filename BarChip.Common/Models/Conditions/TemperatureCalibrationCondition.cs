using Newtonsoft.Json;

namespace BarChip.Common.Models.Conditions;

/// <summary>
/// 按工位保存的台面温度校准参数；不持久化设备读数或输出状态。
/// </summary>
public sealed class TemperatureCalibrationCondition : IConditionValidatable
{
    /// <inheritdoc />
    public IEnumerable<ConditionValidationIssue> ValidateCondition(int? index = null)
    {
        if (!IsValid)
            yield return new("TemperatureCalibration", "Ui0TemperatureCalibrationSettingsAreInvalid", "温度校准参数无效。");
    }
    /// <summary>
    /// 工作温度。
    /// </summary>
    public double WorkingTemperature { get; set; } = 25;
    /// <summary>
    /// 跳过的记录数。
    /// </summary>
    public double Offset { get; set; }
    /// <summary>
    /// 控制器当前设定温度。
    /// </summary>
    [JsonIgnore] public double ControllerSetpoint => WorkingTemperature + Offset;
    /// <summary>
    /// 当前配置是否有效。
    /// </summary>
    [JsonIgnore] public bool IsValid => double.IsFinite(WorkingTemperature) && double.IsFinite(Offset)
        && double.IsFinite(ControllerSetpoint) && WorkingTemperature >= -273.15 && ControllerSetpoint >= -273.15;
}

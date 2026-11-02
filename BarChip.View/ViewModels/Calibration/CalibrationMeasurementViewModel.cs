namespace BarChip.View.ViewModels.Calibration;

/// <summary>
/// 一项校准测量的实测值、标准值及单位。
/// </summary>
/// <param name="LabelKey">显示标签键。</param>
/// <param name="Unit">数值单位。</param>
/// <param name="Measured">实测值。</param>
/// <param name="Standard">标准值。</param>
/// <param name="Coefficient">校准系数。</param>
public sealed record CalibrationMeasurementViewModel(string LabelKey, string Unit, CalibrationNumberViewModel Measured,
    CalibrationNumberViewModel Standard, CalibrationNumberViewModel Coefficient);

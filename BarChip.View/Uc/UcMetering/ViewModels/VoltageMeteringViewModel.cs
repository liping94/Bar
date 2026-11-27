using BarChip.Common.Models.Conditions;

namespace BarChip.View.Uc.UcMetering.ViewModels;

/// <summary>
/// 指定电流 指定功率
/// </summary>
public class VoltageMeteringViewModel(ConditionItem? item = null) : SinglePointMeteringViewModel(item, supportsPower: true)
{
}

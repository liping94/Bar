using BarChip.Common.Models.Conditions;

namespace BarChip.View.Uc.UcMetering.ViewModels;

public class BackPowerViewModel(ConditionItem? item) : SinglePointMeteringViewModel(item)
{
}

using BarChip.Common.Models.Conditions;
using BarChip.View.Conditions;

namespace BarChip.View.Services.Devices;

/// <summary>温控编辑页的本地化校验；共用模型不依赖语言或界面组件。</summary>
public static class TemperatureConditionValidation
{
    public static string? GetValidationError(this TemperatureCondition condition, TemperatureDisplaySettings? appearance = null)
    {
        if (!Enum.IsDefined(typeof(TemperatureControlMode), condition.Mode)) return Language.LangService.Instance.GetValue("UiSelectATemperatureControlMode");
        if (appearance is not null && !TemperatureDisplaySettings.IsValidColor(appearance.DisplayColor))
            return Language.LangService.Instance.GetValue("UiInvalidTemperatureColorSelectAnotherColor");
        if (!condition.IsControlled) return null;
        if (!TemperatureCondition.IsFinite(condition.TargetTemperature)) return Language.LangService.Instance.GetValue("UiTargetTemperatureMustBeAValidNumber");
        if (!TemperatureCondition.IsFinite(condition.LowerTolerance)) return Language.LangService.Instance.GetValue("UiLowerTemperatureToleranceMustBeAValidNumber");
        if (!TemperatureCondition.IsFinite(condition.UpperTolerance)) return Language.LangService.Instance.GetValue("UiUpperTemperatureToleranceMustBeAValidNumber");
        if (condition.LowerTolerance > condition.UpperTolerance) return Language.LangService.Instance.GetValue("UiUpperToleranceCannotBeLessThanLowerTolerance");
        if (!TemperatureCondition.IsFinite(condition.TargetTemperature + condition.LowerTolerance)
            || !TemperatureCondition.IsFinite(condition.TargetTemperature + condition.UpperTolerance))
            return Language.LangService.Instance.GetValue("UiAllowedTemperatureExceedsTheNumericRange");
        return null;
    }
}

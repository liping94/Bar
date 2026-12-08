using BarChip.Common.Models.Conditions;
using BarChip.View.Conditions;

namespace BarChip.View.Services.Devices;

/// <summary>温控编辑页的本地化校验；业务校验委托给共用模型，界面仅补充颜色检查。</summary>
public static class TemperatureConditionValidation
{
    public static string? GetDisplayColorError(this TemperatureDisplaySettings? appearance)
        => appearance is not null && !TemperatureDisplaySettings.IsValidColor(appearance.DisplayColor)
            ? Language.LangService.Instance.GetValue("UiInvalidTemperatureColorSelectAnotherColor")
            : null;

    public static string? GetValidationError(this TemperatureCondition condition, TemperatureDisplaySettings? appearance = null)
    {
        if (!Enum.IsDefined(typeof(TemperatureControlMode), condition.Mode))
            return Language.LangService.Instance.GetValue("UiSelectATemperatureControlMode");
        if (appearance.GetDisplayColorError() is { } colorError)
            return colorError;
        var issue = condition.ValidateCondition().FirstOrDefault();
        return issue is null ? null : Language.LangService.Instance.GetValue(issue.MessageKey);
    }
}

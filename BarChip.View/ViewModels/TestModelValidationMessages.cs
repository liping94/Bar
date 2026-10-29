namespace BarChip.View.ViewModels;

/// <summary>型号表单的数据注解资源入口。</summary>
public static class TestModelValidationMessages
{
    public static string ModelNameRequired => BarChip.Language.LangService.Instance.GetValue("UiEnterAModelName");
    public static string ModelNameLength => BarChip.Language.LangService.Instance.GetValue("UiModelNameCannotExceed48Characters");
    public static string ModelCodeRequired => BarChip.Language.LangService.Instance.GetValue("UiEnterAModelCode");
    public static string ModelCodeLength => BarChip.Language.LangService.Instance.GetValue("UiModelCodeCannotExceed32Characters");
}

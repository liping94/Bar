namespace BarChip.View.Validation;

/// <summary>型号表单的数据注解资源入口。</summary>
public static class TestModelValidationMessages
{
    public static string ModelNameRequired => Language.LangService.Instance.GetValue("UiEnterAModelName");
    public static string ModelNameLength => Language.LangService.Instance.GetValue("UiModelNameCannotExceed48Characters");
    public static string ModelCodeRequired => Language.LangService.Instance.GetValue("UiEnterAModelCode");
    public static string ModelCodeLength => Language.LangService.Instance.GetValue("UiModelCodeCannotExceed32Characters");
}

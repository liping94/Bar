using BarChip.Language;

namespace BarChip.View.Validation;

/// <summary>数据注解通过资源属性取提示，界面无需解析异常或暴露连接凭据。</summary>
public static class DatabaseValidationMessages
{
    public static string Required => LangService.Instance.GetValue("DbRequired");
    public static string NameLength => LangService.Instance.GetValue("DbNameLength");
    public static string DuplicateName => LangService.Instance.GetValue("DbDuplicateName");
    public static string InvalidTimeout => LangService.Instance.GetValue("DbInvalidTimeout");
    public static string InvalidString => LangService.Instance.GetValue("DbInvalidString");

}

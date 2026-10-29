using System.ComponentModel.DataAnnotations;
using System.Data.Common;
using System.Globalization;
using BarChip.Language;

namespace BarChip.View.ViewModels;

/// <summary>数据注解通过资源属性取提示，界面无需解析异常或暴露连接凭据。</summary>
public static class DatabaseValidationMessages
{
    public static string Required => LangService.Instance.GetValue("DbRequired");
    public static string NameLength => LangService.Instance.GetValue("DbNameLength");
    public static string DuplicateName => LangService.Instance.GetValue("DbDuplicateName");
    public static string InvalidTimeout => LangService.Instance.GetValue("DbInvalidTimeout");
    public static string InvalidString => LangService.Instance.GetValue("DbInvalidString");

}

/// <summary>必填规则由 Required 声明，这里只处理字段自身的格式和唯一性。</summary>
public static class DatabaseValidationRules
{
    public static ValidationResult? ConnectionString(string? value, ValidationContext context)
    {
        if (string.IsNullOrWhiteSpace(value)) return ValidationResult.Success;
        try { _ = new DbConnectionStringBuilder { ConnectionString = value }; return ValidationResult.Success; }
        catch (ArgumentException) { return new(DatabaseValidationMessages.InvalidString); }
    }

    public static ValidationResult? Timeout(string? value, ValidationContext context) =>
        string.IsNullOrWhiteSpace(value) || int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? ValidationResult.Success : new(DatabaseValidationMessages.InvalidTimeout);

    public static ValidationResult? UniqueName(string? value, ValidationContext context) =>
        string.IsNullOrWhiteSpace(value) || context.ObjectInstance is not DatabaseConnectionDialogViewModel editor || !editor.NameExists(value.Trim())
            ? ValidationResult.Success : new(DatabaseValidationMessages.DuplicateName);
}

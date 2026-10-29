using System.ComponentModel.DataAnnotations;
using System.Data.Common;
using System.Globalization;
using BarChip.Language;

namespace BarChip.View.ViewModels;

/// <summary>数据注解通过资源属性取提示，界面无需解析异常或暴露连接凭据。</summary>
public static class DatabaseValidationMessages
{
    public static string Required => Text("DbRequired", "此项为必填项。");
    public static string NameLength => Text("DbNameLength", "连接名称不能超过 80 个字符。");
    public static string DuplicateName => Text("DbDuplicateName", "连接名称已存在。");
    public static string InvalidTimeout => Text("DbInvalidTimeout", "命令超时必须为 1–2147483647 的整数。");
    public static string InvalidString => Text("DbInvalidString", "连接字符串格式无效，请在高级参数中修正。");

    private static string Text(string key, string fallback) =>
        System.Windows.Application.Current is not null && LangService.Instance.GetValue(key) is { Length: > 0 } text ? text : fallback;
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

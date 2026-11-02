using System.ComponentModel.DataAnnotations;
using System.Data.Common;
using System.Globalization;

namespace BarChip.View.Validation;

/// <summary>数据库字段的通用格式校验；名称查重由持有名称集合的对话框负责。</summary>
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

}

using System.ComponentModel.DataAnnotations;
using BarChip.View.Models.Database;
using BarChip.View.Validation;

namespace BarChip.View.ViewModels.Database;

/// <summary>必填字段把 Required 直接声明在绑定属性上，星号与验证来自同一个字段类型。</summary>
public sealed class RequiredDatabaseParameterViewModel : DatabaseParameterViewModel
{
    public RequiredDatabaseParameterViewModel(string key, string labelKey, string value, bool wide, bool secret,
        IReadOnlyList<DatabaseParameterOption>? options, Action<DatabaseParameterViewModel> changed)
        : base(key, labelKey, value, wide, secret, options, changed) { }

    public override bool IsRequired => true;
    [Required(ErrorMessageResourceType = typeof(DatabaseValidationMessages), ErrorMessageResourceName = nameof(DatabaseValidationMessages.Required))]
    public override string Value { get => base.Value; set => base.Value = value; }
}

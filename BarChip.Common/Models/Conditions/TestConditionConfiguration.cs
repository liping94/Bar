namespace BarChip.Common.Models.Conditions;

/// <summary>支持自定义页签名称的测试条件。</summary>
public abstract class TestConditionConfiguration : ObservableConfiguration
{
    /// <summary>自定义显示名称。为空时由界面按条件顺序生成默认名称。</summary>
    public string? Name { get; set => SetProperty(ref field, value); }
}

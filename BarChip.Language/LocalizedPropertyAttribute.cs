namespace BarChip.Language;

/// <summary>标记随语言刷新、但不修改业务数据的只读显示属性。</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class LocalizedPropertyAttribute : Attribute;

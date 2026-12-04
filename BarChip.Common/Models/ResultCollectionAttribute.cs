namespace BarChip.Common.Models;

/// <summary>声明一个测量结果集合；默认使用集合 ID 查找工位点来源。</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ResultCollectionAttribute(string id, string displayName) : Attribute
{
    public string Id { get; } = id;
    public string DisplayName { get; } = displayName;
    public string? Source { get; set; }
}

/// <summary>允许目录扫描结果对象的内部字段。</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ResultGroupAttribute : Attribute { }

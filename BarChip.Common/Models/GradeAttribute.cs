namespace BarChip.Common.Models;

/// <summary>数值属性表示可分档叶子；集合或对象属性表示可展开的分组。</summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class GradeAttribute(string displayName) : Attribute
{
    public string DisplayName { get; } = displayName;
}

/// <summary>配置点与结果点共享的持久化身份，不依赖数组位置。</summary>
public interface IGradePoint
{
    Guid PointId { get; }
}

public sealed record GradeMetricTarget(string MemberPath, string? CollectionPath = null, Guid? PointId = null);

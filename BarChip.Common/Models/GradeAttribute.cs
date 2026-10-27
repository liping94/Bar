namespace BarChip.Common.Models;

/// <summary>
/// 数值属性表示可分档叶子；集合或对象属性表示可展开的分组。
/// </summary>
/// <param name="displayName">显示名称。</param>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class GradeAttribute(string displayName) : Attribute
{
    /// <summary>
    /// 显示名称。
    /// </summary>
    public string DisplayName { get; } = displayName;
}

/// <summary>
/// 配置点与结果点共享的持久化身份，不依赖数组位置。
/// </summary>
public interface IGradePoint
{
    /// <summary>
    /// 测量点的稳定标识。
    /// </summary>
    Guid PointId { get; }
}

/// <summary>
/// 通过成员路径和稳定测量点标识定位的判定指标。
/// </summary>
/// <param name="MemberPath">结果数值属性路径。</param>
/// <param name="CollectionPath">数据集合路径。</param>
/// <param name="PointId">测量点的稳定标识。</param>
public sealed record GradeMetricTarget(string MemberPath, string? CollectionPath = null, Guid? PointId = null);

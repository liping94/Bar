using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;

namespace BarChip.Common.Models;

/// <summary>
/// 可参与判定的结果属性元数据。
/// </summary>
/// <param name="MemberPath">结果数值属性路径。</param>
/// <param name="DisplayName">显示名称。</param>
/// <param name="CollectionPath">数据集合路径。</param>
/// <param name="CollectionDisplayName">结果集合的显示名称。</param>
/// <param name="MemberAccess">访问结果数值的属性链。</param>
/// <param name="CollectionAccess">访问结果集合的属性链。</param>
public sealed record GradeMember(string MemberPath, string DisplayName, string? CollectionPath,
    string? CollectionDisplayName, IReadOnlyList<PropertyInfo> MemberAccess, IReadOnlyList<PropertyInfo> CollectionAccess);

/// <summary>
/// 只缓存类型结构；配置点数由界面层的集合来源提供。
/// </summary>
public static class GradeMetadata
{
    private static readonly ConcurrentDictionary<Type, IReadOnlyList<GradeMember>> Cache = new();
    /// <summary>
    /// 读取已登记来源的可选属性说明。
    /// </summary>
    /// <param name="type">类型。</param>
    /// <returns>可参与判定的结果属性元数据集合。</returns>
    public static IReadOnlyList<GradeMember> Describe(Type type) => Cache.GetOrAdd(type, Discover);
    /// <summary>
    /// 生成用于稳定匹配的键。
    /// </summary>
    /// <param name="target">规则作用的目标。</param>
    /// <returns>用于稳定匹配的键。</returns>
    public static string Key(GradeMetricTarget target) => target.CollectionPath is null
        ? target.MemberPath : $"{target.CollectionPath}/{target.PointId:D}/{target.MemberPath}";

    /// <summary>
    /// 扫描类型元数据并收集可用定义。
    /// </summary>
    /// <param name="root">遍历或存储使用的根对象。</param>
    /// <returns>可参与判定的结果属性元数据集合。</returns>
    private static IReadOnlyList<GradeMember> Discover(Type root)
    {
        var result = new List<GradeMember>();
        void Walk(Type type, List<PropertyInfo> path, string? collection, string? title,
            List<PropertyInfo> collectionAccess, HashSet<Type> ancestors)
        {
            if (ancestors.Count >= 12 || !ancestors.Add(type))
                throw new InvalidOperationException($"Grade 类型 {type.Name} 包含循环引用或嵌套过深。");
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var grade = property.GetCustomAttribute<GradeAttribute>();
                if (grade is null) continue;
                if (property.GetMethod?.IsPublic != true || property.GetIndexParameters().Length != 0)
                    throw new InvalidOperationException($"Grade 属性 {property.Name} 必须是公共可读的非索引属性。");
                if (string.IsNullOrWhiteSpace(grade.DisplayName))
                    throw new InvalidOperationException($"Grade 属性 {property.Name} 缺少展示名。");
                var next = path.Append(property).ToList();
                var valueType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                if (IsNumber(valueType))
                    result.Add(new(string.Join(".", next.Select(p => p.Name)), grade.DisplayName,
                        collection, title, next.ToArray(), collectionAccess.ToArray()));
                else if (valueType != typeof(string) && typeof(IEnumerable).IsAssignableFrom(valueType))
                {
                    var element = valueType.IsArray ? valueType.GetElementType() : valueType.GetInterfaces()
                        .Append(valueType).FirstOrDefault(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IEnumerable<>))?.GetGenericArguments()[0];
                    if (collection is not null || element is null || !typeof(IGradePoint).IsAssignableFrom(element))
                        throw new InvalidOperationException($"集合 {property.Name} 的元素须实现 IGradePoint，且当前不支持集合内嵌套集合。");
                    Walk(element, [], string.Join(".", next.Select(p => p.Name)), grade.DisplayName, next, new(ancestors));
                }
                else if (valueType.IsClass && valueType != typeof(string))
                    Walk(valueType, next, collection, title, collectionAccess, new(ancestors));
                else throw new InvalidOperationException($"Grade 属性 {property.Name} 的类型 {valueType.Name} 不能用于范围分档。");
            }
        }
        Walk(root, [], null, null, [], []);
        return result.AsReadOnly();
    }

    /// <summary>
    /// 判断属性类型是否为支持的数值类型。
    /// </summary>
    /// <param name="type">类型。</param>
    /// <returns>属性类型是否为支持的数值类型的判断结果。</returns>
    private static bool IsNumber(Type type) => !type.IsEnum && Type.GetTypeCode(type) is TypeCode.Byte or TypeCode.SByte
        or TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64
        or TypeCode.UInt64 or TypeCode.Single or TypeCode.Double or TypeCode.Decimal;
    /// <summary>
    /// 读取指定来源的数据。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <param name="path">属性访问路径。</param>
    /// <returns>指定结果属性的原始值。</returns>
    private static object? Read(object? value, IReadOnlyList<PropertyInfo> path)
    {
        foreach (var member in path) value = value is null ? null : member.GetValue(value);
        return value;
    }

    /// <summary>
    /// 不存在、重复、空值或非有限数值均返回失败，不回退到 0 或数组位置。
    /// </summary>
    /// <param name="result">操作结果。</param>
    /// <param name="target">规则作用的目标。</param>
    /// <param name="value">待处理的值。</param>
    /// <param name="error">错误信息。</param>
    /// <returns>不存在、重复、空值或非有限数值均返回失败，不回退到 0 或数组位置是否成功。</returns>
    public static bool TryRead(ResultItem result, GradeMetricTarget target, out double value, out string error)
    {
        value = 0; error = "";
        var descriptor = Describe(typeof(ResultItem)).SingleOrDefault(p => p.CollectionPath == target.CollectionPath && p.MemberPath == target.MemberPath);
        if (descriptor is null) { error = "分档属性已不存在。"; return false; }
        object? owner = result;
        if (target.CollectionPath is not null)
        {
            if (target.PointId is null || target.PointId == Guid.Empty) { error = "光谱点身份无效。"; return false; }
            var items = (Read(result, descriptor.CollectionAccess) as IEnumerable)?.Cast<object?>()
                .Where(item => item is IGradePoint point && point.PointId == target.PointId).Take(2).ToArray() ?? [];
            if (items.Length != 1) { error = items.Length == 0 ? "测试结果缺少对应点位。" : "测试结果包含重复点位。"; return false; }
            owner = items[0];
        }
        else if (target.PointId is not null) { error = "标量分档目标不应携带点位身份。"; return false; }
        var raw = Read(owner, descriptor.MemberAccess);
        if (raw is null) { error = "测试结果尚无有效数值。"; return false; }
        value = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
        if (!double.IsFinite(value)) { error = "测试结果不是有限数值。"; return false; }
        return true;
    }
}

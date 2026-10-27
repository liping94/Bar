using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Linq.Expressions;
using System.Reflection;

namespace BarChip.Common.Utils;

/// <summary>
/// DataTable到实体类型之间的转换 支持使用ColumnAttribute特性定义转换key
/// </summary>
public static class DataRowMapper
{
   /// <summary>
   /// DataTable 扩展方法：转换为实体集合 (流式)
   /// </summary>
   /// <param name="dt">待映射的数据表。</param>
   /// <returns>读取或遍历得到的目标对象集合。</returns>
    public static IEnumerable<T> ToEnumerable<T>(this DataTable? dt) where T : new()
    {
        if (dt == null) yield break;
        var mapper = GetMapper<T>(dt);
        foreach (DataRow row in dt.Rows)
            yield return mapper(row);
    }

    /// <summary>
    /// DataRow 扩展方法：转换为实体
    /// </summary>
    /// <param name="row">当前行。</param>
    /// <returns>匹配的目标对象；不存在时为 null。</returns>
    public static T? ToModel<T>(this DataRow? row) where T : new()
    {
        if (row == null) return default;
        return GetMapper<T>(row.Table)(row);
    }

    /// <summary>
    /// 获取或缓存指定实体类型的数据行映射函数。
    /// </summary>
    /// <param name="dt">待映射的数据表。</param>
    /// <returns>已缓存或新编译的数据行映射委托。</returns>
    private static Func<DataRow, T> GetMapper<T>(DataTable dt) where T : new()
    {
        // 微软推荐做法：缓存存储在实例相关的属性中，避免复杂的全局 Hash 计算
        var cacheKey = $"__Mapper_{typeof(T).FullName}";
        
        if (dt.ExtendedProperties.Contains(cacheKey))
            return (Func<DataRow, T>)dt.ExtendedProperties[cacheKey];

        // 没命中则编译
        var mapper = CompileMapper<T>(dt);
        
        // 锁定确保多线程安全 (DataTable.ExtendedProperties 不是线程安全的写)
        lock (dt.ExtendedProperties)
        {
            if (!dt.ExtendedProperties.Contains(cacheKey))
                dt.ExtendedProperties[cacheKey] = mapper;
        }

        return mapper;
    }

    /// <summary>
    /// 编译数据行到目标对象的属性赋值函数。
    /// </summary>
    /// <param name="dt">待映射的数据表。</param>
    /// <returns>将数据行转换为目标类型的编译委托。</returns>
    private static Func<DataRow, T> CompileMapper<T>(DataTable dt) where T : new()
    {
        var rowParam = Expression.Parameter(typeof(DataRow), "row");
        var targetType = typeof(T);
        var bindings = new List<MemberBinding>();

        // 预获取 DataRow 索引器和 IsNull 方法
        var itemGetter = typeof(DataRow).GetMethod("get_Item", [typeof(string)]);
        var isNullMethod = typeof(DataRow).GetMethod("IsNull", [typeof(string)]);

        foreach (var prop in targetType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!prop.CanWrite) continue;

            // 支持自定义特性 [Column("name")]
            var attr = prop.GetCustomAttribute<ColumnAttribute>();
            var colName = attr?.Name ?? prop.Name;

            if (!dt.Columns.Contains(colName)) continue;

            var colNameExp = Expression.Constant(colName);
            
            // 构造：UniversalConverter.ConvertValue<TProp>(row["col"])
            var convertMethod = typeof(UniversalConverter)
                .GetMethod(nameof(UniversalConverter.ConvertValue), BindingFlags.Static | BindingFlags.Public)
                ?.MakeGenericMethod(prop.PropertyType);

            var rowValue = Expression.Call(rowParam, itemGetter, colNameExp);
            var converted = Expression.Call(convertMethod, rowValue);

            // 构造：row.IsNull("col") ? default : converted
            var condition = Expression.Condition(
                Expression.Call(rowParam, isNullMethod, colNameExp),
                Expression.Default(prop.PropertyType),
                converted
            );

            bindings.Add(Expression.Bind(prop, condition));
        }

        var body = Expression.MemberInit(Expression.New(targetType), bindings);
        return Expression.Lambda<Func<DataRow, T>>(body, rowParam).Compile();
    }
}

/// <summary>
/// 全量转换器：处理 Nullable, Guid, Enum, Bool(0/1, Y/N), TimeSpan 等
/// </summary>
public static class UniversalConverter
{
    /// <summary>
    /// 将读取到的字段值转换为目标属性类型。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <returns>匹配的目标对象；不存在时为 null。</returns>
    public static T? ConvertValue<T>(object? value)
    {
        if (value == null || value == DBNull.Value) return default;

        var targetType = typeof(T);
        var underlyingType = Nullable.GetUnderlyingType(targetType) ?? targetType;

        try
        {
            // 1. Guid (处理 string/bytes/guid)
            if (underlyingType == typeof(Guid))
            {
                if (value is Guid g) return (T)(object)g;
                if (value is byte[] b) return (T)(object)new Guid(b);
                return (T)(object)new Guid(value.ToString() ?? "");
            }

            // 2. Boolean (处理 0/1, Y/N, True/False)
            if (underlyingType == typeof(bool))
            {
                var s = value.ToString()?.Trim().ToLower();
                return (T)(object)(s is "1" or "true" or "y" or "t");
            }

            // 3. Enum (处理 字符串名称 和 数字)
            if (underlyingType.IsEnum)
            {
                if (value is string str) return (T)Enum.Parse(underlyingType, str, true);
                return (T)Enum.ToObject(underlyingType, value);
            }

            // 4. TimeSpan / DateTimeOffset
            if (underlyingType == typeof(TimeSpan))
                return value is TimeSpan ts ? (T)(object)ts : (T)(object)TimeSpan.Parse(value.ToString() ?? "");

            if (underlyingType == typeof(DateTimeOffset))
                return value is DateTimeOffset dto ? (T)(object)dto : (T)(object)DateTimeOffset.Parse(value.ToString() ?? "");

            // 5. 基础类型（int, long, decimal, double...）
            return (T)Convert.ChangeType(value, underlyingType);
        }
        catch { return default; }
    }
}
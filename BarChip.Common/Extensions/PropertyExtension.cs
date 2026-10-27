using BarChip.Common.Attributes; // 假设你的 LocalAttribute 在这里
using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;

namespace BarChip.Common.Extensions;

public static class PropertyExtension
{
    // 缓存带有 LocalAttribute 的属性，避免每次反射遍历
    private static readonly ConcurrentDictionary<Type, Dictionary<string, PropertyInfo>> _localPropsCache = new();

    /// <summary>
    /// 按本地映射特性将当前对象的属性复制到目标对象。
    /// </summary>
    /// <param name="source">数据来源。</param>
    /// <param name="target">接收属性值的目标对象。</param>
    public static void CopyByLocalAttributeTo<TSource, TTarget>(this TSource? source, TTarget? target)
        where TSource : class
        where TTarget : class
    {
        if (source == null || target == null) return;

        var sourceProps = GetLocalProperties(source.GetType());
        var targetProps = GetLocalProperties(target.GetType());

        if (sourceProps.Count == 0 || targetProps.Count == 0) return;

        // 获取 ValueSetByExpression 方法信息，用于后续动态泛型调用
        var mapMethod = typeof(ObjectMapper).GetMethod(nameof(ObjectMapper.ValueSetByExpression), 
            BindingFlags.Public | BindingFlags.Static);

        foreach (var targetKvp in targetProps)
        {
            if (sourceProps.TryGetValue(targetKvp.Key, out var sourceProp))
            {
                var sourceValue = sourceProp.GetValue(source);
                var targetProp = targetKvp.Value;

                // 1. 源值为 null，直接给目标赋 null 并跳过
                if (sourceValue == null)
                {
                    if (targetProp.CanWrite) targetProp.SetValue(target, null);
                    continue;
                }

                var sourceType = sourceValue.GetType();
                var targetType = targetProp.PropertyType;

                // 2. 判断是否为简单类型 (值类型、string、或没有可写属性的类型)
                // 如果是简单类型，ValueSetByExpression 注定找不到可写属性会跳过，所以直接 SetValue
                bool isSimpleType = sourceType.IsValueType || 
                                    sourceType == typeof(string) || 
                                    !HasWritableProperties(sourceType);

                if (isSimpleType)
                {
                    if (targetProp.CanWrite && targetType.IsAssignableFrom(sourceType))
                    {
                        targetProp.SetValue(target, sourceValue);
                    }
                }
                else
                {
                    // 3. 复杂类型：使用 ValueSetByExpression 进行深度映射
                    
                    // 【关键修复】：确保 targetValue 不为 null，否则 ValueSetByExpression 会直接 return
                    object? targetValue = targetProp.GetValue(target);
                    if (targetValue == null)
                    {
                        // 自动实例化目标对象，让表达式树有东西可以赋值
                        targetValue = Activator.CreateInstance(targetType);
                        targetProp.SetValue(target, targetValue);
                    }

                    // 【关键修复】：动态调用泛型方法，传入真实的运行时类型，而不是 object
                    if (mapMethod != null)
                    {
                        var genericMethod = mapMethod.MakeGenericMethod(sourceType, targetType);
                        // 相当于执行: ObjectMapper.ValueSetByExpression<真实源类型, 真实目标类型>(sourceValue, targetValue)
                        try
                        {
                            genericMethod.Invoke(null, [sourceValue, targetValue]);
                        }
                        catch (Exception e)
                        {
                            
                        }
                       
                    }
                }
            }
        }
    }

    // 辅助：获取带有 LocalAttribute 的属性字典 (Name -> PropertyInfo)
    /// <summary>
    /// 获取声明了本地映射特性的属性。
    /// </summary>
    /// <param name="type">类型。</param>
    /// <returns>本地映射名称与可写属性的对应关系。</returns>
    private static Dictionary<string, PropertyInfo> GetLocalProperties(Type type)
    {
        return _localPropsCache.GetOrAdd(type, t =>
        {
            return t.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(p => p.GetCustomAttribute<LocalAttribute>() != null)
                .ToDictionary(
                    p => p.GetCustomAttribute<LocalAttribute>()!.Name, 
                    p => p
                );
        });
    }

    // 辅助：判断类型是否有可写的公共属性
    /// <summary>
    /// 判断目标类型是否具有可写属性。
    /// </summary>
    /// <param name="type">类型。</param>
    /// <returns>目标类型是否具有可写属性的判断结果。</returns>
    private static bool HasWritableProperties(Type type)
    {
        return type.GetProperties(BindingFlags.Instance | BindingFlags.Public).Any(p => p.CanWrite);
    }
}


public static class ObjectMapper
{
    // 使用静态泛型类作为缓存，性能极佳
    private static class MapCache<TSource, TTarget>
    {
        public static readonly Action<TSource, TTarget> MapAction = CreateMapAction();

        /// <summary>
        /// 编译带本地映射特性的属性复制委托。
        /// </summary>
        /// <returns>按特性对应关系复制属性的编译委托。</returns>
        private static Action<TSource, TTarget> CreateMapAction()
        {
            var sourceType = typeof(TSource);
            var targetType = typeof(TTarget);

            var sourceParam = Expression.Parameter(sourceType, "source");
            var targetParam = Expression.Parameter(targetType, "target");
            var assignments = new List<Expression>();

            var sourceProps = sourceType.GetProperties(BindingFlags.Instance | BindingFlags.Public);
            var targetProps = targetType.GetProperties(BindingFlags.Instance | BindingFlags.Public);

            foreach (var sProp in sourceProps)
            {
                // --- 核心修复：跳过带参数的属性（即索引器） ---
                if (sProp.GetIndexParameters().Length > 0)
                    continue;
                var tProp = targetProps.FirstOrDefault(p =>
                    p.Name == sProp.Name &&
                    p.CanWrite &&
                    p.PropertyType.IsAssignableFrom(sProp.PropertyType));

                if (tProp != null && sProp.CanRead)
                {
                    var sourceAccess = Expression.Property(sourceParam, sProp);
                    var targetAccess = Expression.Property(targetParam, tProp);
                    var assign = Expression.Assign(targetAccess, sourceAccess);
                    assignments.Add(assign);
                }
            }

            // 如果没有匹配的可写属性（例如 string, int），返回空操作
            if (assignments.Count == 0)
            {
                return (s, t) => { };
            }

            var block = Expression.Block(assignments);
            return Expression.Lambda<Action<TSource, TTarget>>(block, sourceParam, targetParam).Compile();
        }
    }

    /// <summary>
    /// 使用编译表达式为目标属性赋值。
    /// </summary>
    /// <param name="source">数据来源。</param>
    /// <param name="target">接收属性值的目标对象。</param>
    /// <returns>完成属性映射的目标对象。</returns>
    public static TTarget? ValueSetByExpression<TSource, TTarget>(this TSource? source, TTarget? target)
        where TSource : class
        where TTarget : class
    {
        if (source == null || target == null) return target;

        // 直接调用编译好的静态委托
        MapCache<TSource, TTarget>.MapAction(source, target);
        return target;
    }
}
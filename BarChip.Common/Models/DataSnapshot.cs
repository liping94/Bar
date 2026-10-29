using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
namespace BarChip.Common.Models;

[AttributeUsage(AttributeTargets.Property)]
public sealed class SnapshotIgnoreAttribute : Attribute { }

/// <summary>复制完整可写数据属性，新增集合无需再增加快照分支。</summary>
public static class DataSnapshot
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> Properties = new();
    public static T Copy<T>(T value) => (T)CopyValue(value, new(ReferenceEqualityComparer.Instance))!;

    private static object? CopyValue(object? value, Dictionary<object, object> copies)
    {
        if (value is null) return null;
        var type = value.GetType();
        if (type.IsPrimitive || type.IsEnum || value is string or decimal or Guid or DateTime or DateTimeOffset or TimeSpan) return value;
        if (copies.TryGetValue(value, out var existing)) return existing;
        if (value is Array array)
        {
            if (array.Rank != 1) throw new InvalidOperationException("快照仅支持一维数组。");
            var target = Array.CreateInstance(type.GetElementType()!, array.Length);
            copies.Add(value, target);
            for (var i = 0; i < array.Length; i++) target.SetValue(CopyValue(array.GetValue(i), copies), i);
            return target;
        }
        if (value is IList list)
        {
            var target = (IList)Create(type); copies.Add(value, target);
            foreach (var item in list) target.Add(CopyValue(item, copies));
            return target;
        }
        if (value is IDictionary dictionary)
        {
            var target = (IDictionary)Create(type); copies.Add(value, target);
            foreach (DictionaryEntry entry in dictionary) target.Add(CopyValue(entry.Key, copies)!, CopyValue(entry.Value, copies));
            return target;
        }
        if (!type.IsClass || value is Delegate || typeof(IEnumerable).IsAssignableFrom(type))
            throw new InvalidOperationException($"快照不支持 {type.FullName}。");
        var result = Create(type); copies.Add(value, result);
        foreach (var property in Properties.GetOrAdd(type, t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetMethod?.IsPublic == true && p.SetMethod?.IsPublic == true && p.GetIndexParameters().Length == 0
                && !p.IsDefined(typeof(SnapshotIgnoreAttribute))).ToArray()))
            property.SetValue(result, CopyValue(property.GetValue(value), copies));
        return result;
    }

    private static object Create(Type type) => Activator.CreateInstance(type)
        ?? throw new InvalidOperationException($"数据类型 {type.FullName} 需要公共无参构造函数。");
}

using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using System.Text.RegularExpressions;
using BarChip.Data.Abstractions;
using Newtonsoft.Json;

namespace BarChip.Data;

internal sealed class EntityMetadata
{
    private static readonly ConcurrentDictionary<Type, EntityMetadata> Cache = new();
    public static EntityMetadata For(Type type) => Cache.GetOrAdd(type, t => new(t));
    public Type Type { get; }
    public string Table { get; }
    public PropertyInfo Key { get; }
    public IReadOnlyList<PropertyInfo> Properties { get; }
    public static readonly JsonSerializerSettings JsonSettings = new() { TypeNameHandling = TypeNameHandling.None };

    private EntityMetadata(Type type)
    {
        Type = type;
        var table = type.GetCustomAttribute<TableAttribute>();
        if (!string.IsNullOrEmpty(table?.Schema)) throw new DatabaseConfigurationException("公共实体不支持 Table.Schema，请使用连接所属的默认 schema。");
        Table = table?.Name ?? type.Name;
        ValidateName(Table);
        Properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetCustomAttribute<NotMappedAttribute>() is null).ToArray();
        var keys = Properties.Where(p => p.GetCustomAttribute<KeyAttribute>() is not null).ToArray();
        if (keys.Length != 1) throw new DatabaseConfigurationException($"{type.Name} 必须有且只有一个 [Key] 属性。");
        Key = keys[0];
        if (!new[] { typeof(Guid), typeof(string), typeof(int), typeof(long) }.Contains(Key.PropertyType))
            throw new DatabaseConfigurationException($"{type.Name} 的主键必须为 Guid、string、int 或 long。");
        foreach (var p in Properties)
        {
            if (p.GetMethod?.IsPublic != true || p.SetMethod?.IsPublic != true || p.GetIndexParameters().Length != 0)
                throw new DatabaseConfigurationException($"{type.Name}.{p.Name} 必须公开可读写，计算属性请使用 [NotMapped]。");
            ValidateName(Column(p));
            if (p != Key && Column(p).Equals("_id", StringComparison.OrdinalIgnoreCase))
                throw new DatabaseConfigurationException("_id 保留给 LiteDB 主键，不能映射到其它属性。");
            if (!string.IsNullOrEmpty(p.GetCustomAttribute<ColumnAttribute>()?.TypeName)
                || p.GetCustomAttribute<DatabaseGeneratedAttribute>() is { DatabaseGeneratedOption: not DatabaseGeneratedOption.None })
                throw new DatabaseConfigurationException($"{type.Name}.{p.Name} 不支持数据库专有类型或自动生成值，请由调用方赋值。");
            var scalar = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
            if (!IsJson(p) && !IsScalar(scalar))
                throw new DatabaseConfigurationException($"{type.Name}.{p.Name} 是复杂类型，必须标记 [JsonColumn]。");
            if (IsJson(p) && (p == Key || p.GetCustomAttribute<DatabaseIndexAttribute>() is not null))
                throw new DatabaseConfigurationException("JSON 属性不能作为主键或通用索引。");
            if (p.GetCustomAttribute<MaxLengthAttribute>() is { Length: <= 0 })
                throw new DatabaseConfigurationException("MaxLength 必须为正数。");
        }
        if (Properties.Select(Column).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Properties.Count)
            throw new DatabaseConfigurationException($"{type.Name} 存在重复字段名。");
    }

    public static string Column(PropertyInfo p) => p.GetCustomAttribute<ColumnAttribute>()?.Name ?? p.Name;
    public static bool IsJson(PropertyInfo p) => p.GetCustomAttribute<JsonColumnAttribute>() is not null;
    public static bool IsScalar(Type t) => t.IsEnum || t == typeof(string) || t == typeof(Guid) || t == typeof(byte[])
        || t == typeof(DateTime) || t == typeof(DateTimeOffset) || t == typeof(bool)
        || t == typeof(byte) || t == typeof(short) || t == typeof(int) || t == typeof(long)
        || t == typeof(float) || t == typeof(double) || t == typeof(decimal);
    private static void ValidateName(string name)
    {
        if (!Regex.IsMatch(name, @"^[A-Za-z_][A-Za-z0-9_]{0,127}$"))
            throw new DatabaseConfigurationException($"数据库对象名称无效：{name}。");
    }
    public void ValidateKeyType(Type keyType)
    {
        if (Key.PropertyType != keyType) throw new DatabaseConfigurationException($"{Type.Name} 的主键类型是 {Key.PropertyType.Name}。");
    }
    public void Validate(object entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        Validator.ValidateObject(entity, new ValidationContext(entity), true);
        var key = Key.GetValue(entity);
        if (key is null || key is string s && string.IsNullOrWhiteSpace(s) || key is Guid g && g == Guid.Empty)
            throw new ValidationException("写入前必须提供有效主键。");
        foreach (var p in Properties)
            ValidateValue(p, p.GetValue(entity));
    }

    internal void ValidateValue(PropertyInfo p, object? value)
    {
        if (value is string text && !IsJson(p) && text.Length > (p.GetCustomAttribute<MaxLengthAttribute>()?.Length ?? (p == Key ? 128 : 2000)))
            throw new ValidationException($"{p.Name} 超出字段长度，请显式声明合适的 MaxLength。");
        if (value is double d && !double.IsFinite(d) || value is float f && !float.IsFinite(f))
            throw new ValidationException($"{p.Name} 必须为有限数值，缺测请使用 null。");
        if (value is DateTime date && date.Kind == DateTimeKind.Unspecified)
            throw new ValidationException($"{p.Name} 必须明确指定 UTC 或本地时间。");
    }
}

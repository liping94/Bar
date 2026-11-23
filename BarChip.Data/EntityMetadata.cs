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
    /// <summary>
    /// 获取指定对象对应的配置。
    /// </summary>
    /// <param name="type">类型。</param>
    /// <returns>实体的表名、主键、属性和 JSON 列元数据。</returns>
    public static EntityMetadata For(Type type) => Cache.GetOrAdd(type, t => new(t));
    /// <summary>
    /// 类型。
    /// </summary>
    public Type Type { get; }
    /// <summary>
    /// 数据表名称。
    /// </summary>
    public string Table { get; }
    /// <summary>
    /// 实体主键属性的元数据。
    /// </summary>
    public PropertyInfo Key { get; }
    /// <summary>
    /// 属性集合。
    /// </summary>
    public IReadOnlyList<PropertyInfo> Properties { get; }
    public static readonly JsonSerializerSettings JsonSettings = new() { TypeNameHandling = TypeNameHandling.None };

    /// <summary>
    /// 初始化 EntityMetadata 实例。
    /// </summary>
    /// <param name="type">类型。</param>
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
            if (IsText(p) && (p.PropertyType != typeof(string) || IsJson(p) || p == Key || p.GetCustomAttribute<DatabaseIndexAttribute>() is not null))
                throw new DatabaseConfigurationException("长文本必须为字符串，不能同时声明 JSON、主键或索引。");
            if (p.GetCustomAttribute<MaxLengthAttribute>() is { Length: <= 0 })
                throw new DatabaseConfigurationException("MaxLength 必须为正数。");
        }
        if (Properties.Select(Column).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Properties.Count)
            throw new DatabaseConfigurationException($"{type.Name} 存在重复字段名。");
    }

    /// <summary>
    /// 获取实体属性对应的数据库列名。
    /// </summary>
    /// <param name="p">待映射的属性元数据。</param>
    /// <returns>实体属性对应的数据库列名。</returns>
    public static string Column(PropertyInfo p) => p.GetCustomAttribute<ColumnAttribute>()?.Name ?? p.Name;
    /// <summary>
    /// 判断属性是否使用 JSON 列存储。
    /// </summary>
    /// <param name="p">待映射的属性元数据。</param>
    /// <returns>属性是否使用 JSON 列存储的判断结果。</returns>
    public static bool IsJson(PropertyInfo p) => p.GetCustomAttribute<JsonColumnAttribute>() is not null;
    public static bool IsText(PropertyInfo p) => p.GetCustomAttribute<TextColumnAttribute>() is not null;
    /// <summary>
    /// 判断类型是否可直接作为数据库标量保存。
    /// </summary>
    /// <param name="t">目标数据类型。</param>
    /// <returns>类型是否可直接作为数据库标量保存的判断结果。</returns>
    public static bool IsScalar(Type t) => t.IsEnum || t == typeof(string) || t == typeof(Guid) || t == typeof(byte[])
        || t == typeof(DateTime) || t == typeof(DateTimeOffset) || t == typeof(bool)
        || t == typeof(byte) || t == typeof(short) || t == typeof(int) || t == typeof(long)
        || t == typeof(float) || t == typeof(double) || t == typeof(decimal);
    /// <summary>
    /// 检查表名或字段名是否符合映射要求。
    /// </summary>
    /// <param name="name">名称。</param>
    private static void ValidateName(string name)
    {
        if (!Regex.IsMatch(name, @"^[A-Za-z_][A-Za-z0-9_]{0,127}$"))
            throw new DatabaseConfigurationException($"数据库对象名称无效：{name}。");
    }
    /// <summary>
    /// 检查实体主键类型是否受支持。
    /// </summary>
    /// <param name="keyType">主键的数据类型。</param>
    public void ValidateKeyType(Type keyType)
    {
        if (Key.PropertyType != keyType) throw new DatabaseConfigurationException($"{Type.Name} 的主键类型是 {Key.PropertyType.Name}。");
    }
    /// <summary>
    /// 检查配置的内容和引用是否有效。
    /// </summary>
    /// <param name="entity">数据实体。</param>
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

    /// <summary>
    /// 检查待写入值是否符合实体映射要求。
    /// </summary>
    /// <param name="p">待映射的属性元数据。</param>
    /// <param name="value">待处理的值。</param>
    internal void ValidateValue(PropertyInfo p, object? value)
    {
        if (value is string text && !IsJson(p) && !IsText(p) && text.Length > (p.GetCustomAttribute<MaxLengthAttribute>()?.Length ?? (p == Key ? 128 : 2000)))
            throw new ValidationException($"{p.Name} 超出字段长度，请显式声明合适的 MaxLength。");
        if (value is double d && !double.IsFinite(d) || value is float f && !float.IsFinite(f))
            throw new ValidationException($"{p.Name} 必须为有限数值，缺测请使用 null。");
        if (value is DateTime date && date.Kind == DateTimeKind.Unspecified)
            throw new ValidationException($"{p.Name} 必须明确指定 UTC 或本地时间。");
    }
}

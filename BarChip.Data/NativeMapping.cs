using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using System.Linq.Expressions;
using BarChip.Data.Abstractions;
using LiteDB;
using Newtonsoft.Json;
using SqlSugar;

namespace BarChip.Data;

internal static class NativeMapping
{
    /// <summary>
    /// 配置实体到 LiteDB 文档的字段映射。
    /// </summary>
    /// <param name="mapper">对象与文档的映射器。</param>
    public static void ConfigureBsonEntity<T>(BsonMapper mapper) where T : class, new()
    {
        // LiteDB's built-in Id-name convention runs in addition to ResolveMember.
        // Apply our explicit key after that convention so an ordinary property named Id stays ordinary.
        var metadata = EntityMetadata.For(typeof(T));
        var builder = mapper.Entity<T>();
        Expression<Func<T, object>> Access(PropertyInfo property)
        {
            var parameter = Expression.Parameter(typeof(T), "entity");
            return Expression.Lambda<Func<T, object>>(Expression.Convert(Expression.Property(parameter, property), typeof(object)), parameter);
        }
        foreach (var property in metadata.Properties) builder.Field(Access(property), EntityMetadata.Column(property));
        builder.Id(Access(metadata.Key), false);
    }

    /// <summary>
    /// 创建实体到关系数据库的映射信息。
    /// </summary>
    /// <param name="provider">数据库类型。</param>
    /// <returns>SqlSugar 所需的实体和 JSON 列映射服务。</returns>
    public static ConfigureExternalServices CreateSqlMapping(DatabaseProvider provider) => new()
    {
        SerializeService = new JsonColumnSerializer(),
        EntityNameService = (type, entity) =>
        {
            if (type.GetProperties().Any(p => p.IsDefined(typeof(KeyAttribute))))
                entity.DbTableName = EntityMetadata.For(type).Table;
        },
        EntityService = (property, column) =>
        {
            column.IsIgnore = property.IsDefined(typeof(NotMappedAttribute));
            if (column.IsIgnore) return;
            column.DbColumnName = EntityMetadata.Column(property);
            column.IsPrimarykey = property.IsDefined(typeof(KeyAttribute));
            column.IsIdentity = false;
            column.IsNullable = !column.IsPrimarykey && !property.IsDefined(typeof(RequiredAttribute))
                && (!property.PropertyType.IsValueType || Nullable.GetUnderlyingType(property.PropertyType) is not null);
            column.Length = property.GetCustomAttribute<MaxLengthAttribute>()?.Length
                ?? (property.PropertyType == typeof(string) ? (column.IsPrimarykey ? 128 : 2000) : 0);
            if (EntityMetadata.IsJson(property) || EntityMetadata.IsText(property))
            {
                column.IsJson = EntityMetadata.IsJson(property);
                column.DataType = provider switch { DatabaseProvider.Oracle => "NCLOB", DatabaseProvider.SqlServer => "nvarchar(max)", _ => "TEXT" };
                column.Length = 0;
            }
            else if ((Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType) is var scalar
                     && (scalar == typeof(DateTime) || scalar == typeof(DateTimeOffset)))
            {
                column.SqlParameterDbType = typeof(UtcTicksConverter);
                column.DataType = provider switch { DatabaseProvider.Oracle => "NUMBER(19)", DatabaseProvider.SqlServer => "bigint", _ => "INTEGER" };
            }
        }
    };

    /// <summary>
    /// 创建用于实体序列化的 LiteDB 映射器。
    /// </summary>
    /// <returns>已配置实体规则的 LiteDB 文档映射器。</returns>
    public static BsonMapper CreateBsonMapper()
    {
        var mapper = new BsonMapper { EmptyStringToNull = false, TrimWhitespace = false };
        mapper.ResolveMember = (type, member, mapped) =>
        {
            if (member is not PropertyInfo property) return;
            if (property.IsDefined(typeof(NotMappedAttribute))) { mapped.IsIgnore = true; mapped.FieldName = null!; return; }
            // Select the key in ConfigureBsonEntity after LiteDB finishes its Id-name convention.
            mapped.FieldName = EntityMetadata.Column(property);
            mapped.AutoId = false;
            if (EntityMetadata.IsJson(property))
            {
                mapped.Serialize = (value, _) => value is null ? BsonValue.Null
                    : new BsonValue(JsonConvert.SerializeObject(value, EntityMetadata.JsonSettings));
                mapped.Deserialize = (value, _) => value.IsNull ? null!
                    : JsonConvert.DeserializeObject(value.AsString, property.PropertyType, EntityMetadata.JsonSettings)!;
            }
        };
        mapper.RegisterType<DateTime>(value => new BsonValue(value.ToUniversalTime().Ticks),
            value => new DateTime(value.AsInt64, DateTimeKind.Utc));
        mapper.RegisterType<DateTimeOffset>(value => new BsonValue(value.UtcDateTime.Ticks),
            value => new DateTimeOffset(value.AsInt64, TimeSpan.Zero));
        return mapper;
    }

    private sealed class JsonColumnSerializer : ISerializeService
    {
        /// <summary>
        /// 将对象序列化为存储文本。
        /// </summary>
        /// <param name="value">待处理的值。</param>
        /// <returns>对象的 JSON 存储文本。</returns>
        public string SerializeObject(object value) => JsonConvert.SerializeObject(value, EntityMetadata.JsonSettings);
        /// <summary>
        /// 将对象序列化为 SqlSugar JSON 列文本。
        /// </summary>
        /// <param name="value">待处理的值。</param>
        /// <returns>用于 JSON 列的序列化文本。</returns>
        public string SugarSerializeObject(object value) => SerializeObject(value);
        /// <summary>
        /// 将存储文本还原为指定类型的对象。
        /// </summary>
        /// <param name="value">待处理的值。</param>
        /// <returns>转换或读取到的指定类型对象。</returns>
        public T DeserializeObject<T>(string value) => JsonConvert.DeserializeObject<T>(value, EntityMetadata.JsonSettings)!;
    }
}
